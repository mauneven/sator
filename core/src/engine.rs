use crate::disk::free_disk_space_bytes;
use crate::models::{
    AddTorrentRequest, CategoryDto, CreateTorrentRequest, CreateTorrentResponseDto,
    EngineSnapshotDto, LogEntryDto, MetadataStoreData, PeerDto, PreviewFileDto, PreviewTorrentDto,
    RssFeedDto, RssRuleDto, SatorSettings, SessionStatsDto, SpeedSampleDto, TorrentDetailDto,
    TorrentFileDto, TorrentItemDto, TorrentLimitsRequest, TorrentMetaExtra, TrackerDto,
};
use crate::rss::{parse_rss_xml, rule_matches};
use crate::settings::{
    load_metadata, load_settings, normalize_settings, save_metadata, save_settings,
    session_persistence_dir,
};
use anyhow::{anyhow, Context, Result};
use librqbit::api::TorrentIdOrHash;
use librqbit::limits::LimitsConfig;
use librqbit::spawn_utils::BlockingSpawner;
use librqbit::{
    create_torrent, AddTorrent, AddTorrentOptions, AddTorrentResponse, Api, ConnectionOptions,
    CreateTorrentOptions, DhtSessionConfig, ListenerMode, ListenerOptions, Magnet, Session,
    SessionOptions, SessionPersistenceConfig, TorrentStatsState,
};
use parking_lot::RwLock;
use std::collections::{HashMap, HashSet, VecDeque};
use std::fs;
use std::net::{Ipv4Addr, Ipv6Addr, SocketAddr};
use std::num::NonZeroU32;
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicBool, AtomicUsize, Ordering};
use std::sync::{Arc, OnceLock};
use std::time::{Duration, SystemTime, UNIX_EPOCH};
use tokio::runtime::Runtime;
use url::Url;

const MAX_SPEED_SAMPLES: usize = 180;
const MAX_LOG_ENTRIES: usize = 400;
const PIECE_MAP_BUCKETS: usize = 160;
const PENDING_ID_BASE: usize = 1_000_000;

struct PendingMagnet {
    id: usize,
    info_hash: String,
    name: String,
    magnet_uri: String,
    save_path: String,
    category: String,
    tags: Vec<String>,
    trackers: Vec<String>,
    added_unix_ms: u64,
    queue_position: u32,
    down_limit_kib: u32,
    up_limit_kib: u32,
    error: Option<String>,
    cancelled: Arc<AtomicBool>,
}

/// Tracks torrent completion transitions within the current session so restored
/// already-completed torrents (including ones that briefly hash-check in `Initializing`
/// on startup) NEVER re-trigger completion notifications.
#[derive(Debug, Default)]
pub(crate) struct CompletionTracker {
    known_finished: HashSet<String>,
    seen_incomplete: HashSet<String>,
}

impl CompletionTracker {
    pub(crate) fn seed_known_finished(&mut self, info_hash: impl Into<String>) {
        let ih = info_hash.into();
        self.seen_incomplete.remove(&ih);
        self.known_finished.insert(ih);
    }

    pub(crate) fn forget(&mut self, info_hash: &str) {
        self.known_finished.remove(info_hash);
        self.seen_incomplete.remove(info_hash);
    }

    pub(crate) fn observe(
        &mut self,
        info_hash: &str,
        is_initializing: bool,
        is_finished: bool,
        already_has_completed_timestamp: bool,
        downloaded_in_session_bytes: u64,
    ) -> bool {
        if already_has_completed_timestamp {
            self.seen_incomplete.remove(info_hash);
            self.known_finished.insert(info_hash.to_string());
            return false;
        }

        if is_finished {
            if self.known_finished.contains(info_hash) {
                return false;
            }
            let was_incomplete = self.seen_incomplete.remove(info_hash);
            self.known_finished.insert(info_hash.to_string());
            return was_incomplete || downloaded_in_session_bytes > 0;
        }

        if !is_initializing && !self.known_finished.contains(info_hash) {
            self.seen_incomplete.insert(info_hash.to_string());
        }
        false
    }
}

pub struct SatorEngine {
    rt: Runtime,
    session: RwLock<Option<Arc<Session>>>,
    settings: RwLock<SatorSettings>,
    meta: RwLock<MetadataStoreData>,
    pending_magnets: Arc<RwLock<HashMap<usize, PendingMagnet>>>,
    next_pending_id: AtomicUsize,
    speed_history: RwLock<VecDeque<SpeedSampleDto>>,
    logs: RwLock<VecDeque<LogEntryDto>>,
    completion_tracker: RwLock<CompletionTracker>,
    pending_completed: RwLock<Vec<String>>,
    seen_watch_files: RwLock<HashSet<PathBuf>>,
    last_rss_refresh_ms: RwLock<u64>,
    last_applied_limits: RwLock<Option<(u32, u32)>>,
    cached_free_disk: RwLock<(u64, String, u64)>,
    running: Arc<AtomicBool>,
    http: OnceLock<reqwest::Client>,
}

impl SatorEngine {
    pub fn new() -> Result<Arc<Self>> {
        let rt = tokio::runtime::Builder::new_multi_thread()
            .worker_threads(2)
            .max_blocking_threads(4)
            .thread_keep_alive(Duration::from_secs(10))
            .thread_name("sator-rt")
            .enable_all()
            .build()
            .context("failed creating tokio runtime")?;

        let settings = load_settings();
        let meta = load_metadata();
        let mut tracker = CompletionTracker::default();
        for (ih, extra) in &meta.torrents {
            if extra.completed_unix_ms.is_some() {
                tracker.seed_known_finished(ih.clone());
            }
        }

        let engine = Arc::new(Self {
            rt,
            session: RwLock::new(None),
            settings: RwLock::new(settings),
            meta: RwLock::new(meta),
            pending_magnets: Arc::new(RwLock::new(HashMap::new())),
            next_pending_id: AtomicUsize::new(PENDING_ID_BASE),
            speed_history: RwLock::new(VecDeque::with_capacity(MAX_SPEED_SAMPLES + 4)),
            logs: RwLock::new(VecDeque::with_capacity(MAX_LOG_ENTRIES + 4)),
            completion_tracker: RwLock::new(tracker),
            pending_completed: RwLock::new(Vec::new()),
            seen_watch_files: RwLock::new(HashSet::new()),
            last_rss_refresh_ms: RwLock::new(0),
            last_applied_limits: RwLock::new(None),
            cached_free_disk: RwLock::new((0, String::new(), 0)),
            running: Arc::new(AtomicBool::new(true)),
            http: OnceLock::new(),
        });

        engine.push_log("info", "Sator Rust BitTorrent core initialized (librqbit 9.1)");
        engine.start_session()?;
        engine.start_background_loop();
        Ok(engine)
    }

    fn http_client(&self) -> &reqwest::Client {
        self.http.get_or_init(|| {
            reqwest::Client::builder()
                .timeout(Duration::from_secs(20))
                .tcp_nodelay(true)
                .pool_max_idle_per_host(2)
                .pool_idle_timeout(Duration::from_secs(30))
                .user_agent("Sator/1.0.3")
                .build()
                .unwrap_or_else(|_| reqwest::Client::new())
        })
    }

    fn start_session(&self) -> Result<()> {
        let cfg = self.settings.read().clone();
        let save_dir = PathBuf::from(&cfg.default_save_path);
        let _ = fs::create_dir_all(&save_dir);
        let sess_dir = session_persistence_dir();
        let _ = fs::create_dir_all(&sess_dir);

        let opts = build_session_options(&cfg, sess_dir, true);
        let session = self
            .rt
            .block_on(Session::new_with_opts(save_dir.clone(), opts))
            .or_else(|err| {
                self.push_log(
                    "warn",
                    &format!(
                        "Primary listen port {} failed ({err:#}); falling back to ephemeral port",
                        cfg.listen_port
                    ),
                );
                let mut fallback_cfg = cfg.clone();
                fallback_cfg.listen_port = 0;
                let fallback_opts =
                    build_session_options(&fallback_cfg, session_persistence_dir(), false);
                self.rt
                    .block_on(Session::new_with_opts(save_dir, fallback_opts))
            })
            .context("failed starting BitTorrent session")?;

        {
            let completed_hashes: Vec<String> = session.with_torrents(|iter| {
                iter.filter_map(|(_id, handle)| {
                    if handle.stats().finished {
                        Some(handle.info_hash().as_string())
                    } else {
                        None
                    }
                })
                .collect()
            });
            let mut tracker = self.completion_tracker.write();
            for h in completed_hashes {
                tracker.seed_known_finished(h);
            }
        }

        self.apply_global_limits_to_session(&session, &cfg);
        *self.session.write() = Some(session);
        self.push_log(
            "info",
            &format!(
                "BitTorrent session ready (DHT={}, uTP={}, UPnP={}, Port={})",
                cfg.enable_dht, cfg.enable_utp, cfg.enable_upnp, cfg.listen_port
            ),
        );
        Ok(())
    }

    fn start_background_loop(self: &Arc<Self>) {
        let weak = Arc::downgrade(self);
        let running = self.running.clone();
        self.rt.spawn(async move {
            let mut interval = tokio::time::interval(Duration::from_secs(1));
            let mut tick_count: u64 = 0;
            loop {
                interval.tick().await;
                if !running.load(Ordering::Relaxed) {
                    break;
                }
                let Some(engine) = weak.upgrade() else {
                    break;
                };
                tick_count = tick_count.wrapping_add(1);
                engine.on_background_tick(tick_count).await;
            }
        });
    }

    async fn on_background_tick(&self, tick_count: u64) {
        let Some(session) = self.session.read().clone() else {
            return;
        };

        // Read scalar config fields under a short shared lock (zero SatorSettings clone per tick)
        let (
            max_ratio,
            max_seeding_minutes,
            ratio_action_remove,
            watch_folder_to_scan,
            rss_auto_download,
            rss_refresh_minutes,
        ) = {
            let cfg = self.settings.read();
            self.apply_global_limits_to_session(&session, &cfg);
            let watch = if cfg.watch_folder_enabled
                && tick_count % 5 == 0
                && !cfg.watch_folder.trim().is_empty()
            {
                Some(cfg.watch_folder.clone())
            } else {
                None
            };
            (
                cfg.max_ratio,
                cfg.max_seeding_minutes,
                cfg.ratio_action_remove,
                watch,
                cfg.rss_auto_download,
                cfg.rss_refresh_minutes,
            )
        };

        // 1. Sample global speed history
        let s_stats = session.stats_snapshot();
        let down_bps = s_stats.download_speed.as_bytes();
        let up_bps = s_stats.upload_speed.as_bytes();
        {
            let mut hist = self.speed_history.write();
            hist.push_back(SpeedSampleDto {
                timestamp_unix_ms: now_unix_ms(),
                down_bps,
                up_bps,
            });
            while hist.len() > MAX_SPEED_SAMPLES {
                hist.pop_front();
            }
        }

        // 2. Track completions, seeding time, and share ratio / seeding time enforcement
        // Fast-path: skip allocations and write locks completely when session has 0 torrents.
        let snapshot_items: Vec<(usize, String, String, bool, bool, bool, u64, u64, u64)> =
            session.with_torrents(|iter| {
                iter.map(|(id, handle)| {
                    let st = handle.stats();
                    let is_live = matches!(st.state, TorrentStatsState::Live);
                    let is_initializing = matches!(st.state, TorrentStatsState::Initializing { .. });
                    let downloaded_in_session = st
                        .live
                        .as_ref()
                        .map(|l| l.snapshot.downloaded_and_checked_bytes)
                        .unwrap_or(0);
                    (
                        id,
                        handle.info_hash().as_string(),
                        handle
                            .name()
                            .unwrap_or_else(|| handle.info_hash().as_string()),
                        st.finished,
                        is_live,
                        is_initializing,
                        st.progress_bytes,
                        st.uploaded_bytes,
                        downloaded_in_session,
                    )
                })
                .collect()
            });

        if !snapshot_items.is_empty() {
            let mut to_pause: Vec<usize> = Vec::new();
            let mut to_remove: Vec<usize> = Vec::new();
            let mut meta_dirty = false;
            let mut seeding_dirty = false;

            {
                let mut meta = self.meta.write();
                let mut tracker = self.completion_tracker.write();
                let mut pending = self.pending_completed.write();

                for (
                    id,
                    ih,
                    name,
                    finished,
                    is_live,
                    is_initializing,
                    prog_bytes,
                    up_bytes,
                    downloaded_in_session,
                ) in snapshot_items
                {
                    if !meta.torrents.contains_key(&ih) {
                        let pos = meta.next_queue_pos;
                        meta.next_queue_pos = meta.next_queue_pos.saturating_add(1);
                        meta.torrents.insert(
                            ih.clone(),
                            TorrentMetaExtra {
                                added_unix_ms: now_unix_ms(),
                                queue_position: pos,
                                ..Default::default()
                            },
                        );
                        meta_dirty = true;
                    }
                    let entry = meta.torrents.get_mut(&ih).expect("just inserted");
                    let already_completed = entry.completed_unix_ms.is_some();

                    let should_notify = tracker.observe(
                        &ih,
                        is_initializing,
                        finished,
                        already_completed,
                        downloaded_in_session,
                    );

                    if finished {
                        if entry.completed_unix_ms.is_none() {
                            entry.completed_unix_ms = Some(now_unix_ms());
                            meta_dirty = true;
                        }
                        if should_notify {
                            pending.push(name.clone());
                            self.push_log("info", &format!("Torrent completed: {name}"));
                        }
                        if is_live {
                            entry.seeding_seconds = entry.seeding_seconds.saturating_add(1);
                            seeding_dirty = true;
                            let ratio = if prog_bytes > 0 {
                                up_bytes as f64 / prog_bytes as f64
                            } else {
                                0.0
                            };
                            let limit_ratio = entry.max_ratio_override.unwrap_or(max_ratio);
                            let hit_ratio = limit_ratio > 0.0 && ratio >= limit_ratio;
                            let hit_time = max_seeding_minutes > 0
                                && entry.seeding_seconds >= (max_seeding_minutes as u64) * 60;
                            if (hit_ratio || hit_time) && !entry.force_started {
                                if ratio_action_remove {
                                    to_remove.push(id);
                                } else {
                                    to_pause.push(id);
                                }
                                self.push_log(
                                    "info",
                                    &format!("Seeding limit reached for {name} (ratio {ratio:.2})"),
                                );
                            }
                        }
                    }
                }
                if meta_dirty || (seeding_dirty && tick_count % 30 == 0) {
                    save_metadata(&meta);
                }
            }

            for id in to_pause {
                if let Some(h) = session.get(TorrentIdOrHash::Id(id)) {
                    let _ = session.pause(&h).await;
                }
            }
            for id in to_remove {
                let _ = session.delete(TorrentIdOrHash::Id(id), false).await;
            }
        }

        // 3. Watch folder polling every 5 seconds
        if let Some(folder) = watch_folder_to_scan {
            self.scan_watch_folder(&folder).await;
        }

        // 4. RSS auto-refresh check every 30 seconds
        if rss_auto_download && tick_count % 30 == 0 {
            let interval_ms = (rss_refresh_minutes as u64).saturating_mul(60_000);
            let now = now_unix_ms();
            let last = *self.last_rss_refresh_ms.read();
            if now.saturating_sub(last) >= interval_ms {
                *self.last_rss_refresh_ms.write() = now;
                let _ = self.refresh_all_rss_feeds_async().await;
            }
        }
    }

    async fn scan_watch_folder(&self, folder: &str) {
        let Ok(entries) = fs::read_dir(folder) else {
            return;
        };
        let mut to_add = Vec::new();
        {
            let mut seen = self.seen_watch_files.write();
            for entry in entries.flatten() {
                let path = entry.path();
                if path
                    .extension()
                    .and_then(|e| e.to_str())
                    .map(|s| s.eq_ignore_ascii_case("torrent"))
                    .unwrap_or(false)
                    && seen.insert(path.clone())
                {
                    to_add.push(path);
                }
            }
        }
        for path in to_add {
            let req = AddTorrentRequest {
                source: path.to_string_lossy().into_owned(),
                is_file_path: true,
                save_path: None,
                category: String::new(),
                tags: vec!["watch".to_string()],
                paused: self.settings.read().start_paused,
                only_files: None,
                trackers: Vec::new(),
                down_limit_kib: 0,
                up_limit_kib: 0,
            };
            match self.add_torrent_sync_or_async(req).await {
                Ok(t) => self.push_log("info", &format!("Watch folder imported: {}", t.name)),
                Err(e) => self.push_log(
                    "warn",
                    &format!("Watch folder failed {}: {e:#}", path.display()),
                ),
            }
        }
    }

    fn effective_limits_kib(&self, cfg: &SatorSettings) -> (bool, u32, u32) {
        let alt = cfg.alt_speed_enabled || is_within_alt_schedule(cfg);
        if alt {
            (true, cfg.alt_down_limit_kib, cfg.alt_up_limit_kib)
        } else {
            (false, cfg.global_down_limit_kib, cfg.global_up_limit_kib)
        }
    }

    fn apply_global_limits_to_session(&self, session: &Session, cfg: &SatorSettings) {
        let (_alt, down_kib, up_kib) = self.effective_limits_kib(cfg);
        let pair = (down_kib, up_kib);
        {
            let mut last = self.last_applied_limits.write();
            if *last == Some(pair) {
                return;
            }
            *last = Some(pair);
        }
        session
            .ratelimits
            .set_download_bps(kib_to_nonzero_bps(down_kib));
        session
            .ratelimits
            .set_upload_bps(kib_to_nonzero_bps(up_kib));
    }

    fn get_cached_free_disk_bytes(&self, save_path: &str) -> u64 {
        let now = now_unix_ms();
        {
            let cached = self.cached_free_disk.read();
            if cached.0 > 0
                && now.saturating_sub(cached.0) < 15_000
                && cached.1.eq_ignore_ascii_case(save_path)
            {
                return cached.2;
            }
        }
        let bytes = free_disk_space_bytes(Path::new(save_path));
        *self.cached_free_disk.write() = (now, save_path.to_string(), bytes);
        bytes
    }

    pub fn push_log(&self, level: &str, msg: &str) {
        let mut logs = self.logs.write();
        logs.push_back(LogEntryDto {
            timestamp_unix_ms: now_unix_ms(),
            level: level.to_string(),
            message: msg.to_string(),
        });
        while logs.len() > MAX_LOG_ENTRIES {
            logs.pop_front();
        }
    }

    pub fn get_logs(&self) -> Vec<LogEntryDto> {
        self.logs.read().iter().cloned().collect()
    }

    pub fn clear_logs(&self) {
        self.logs.write().clear();
    }

    pub fn get_settings(&self) -> SatorSettings {
        self.settings.read().clone()
    }

    pub fn update_settings(&self, mut next: SatorSettings) -> SatorSettings {
        normalize_settings(&mut next);
        save_settings(&next);
        if let Some(session) = self.session.read().clone() {
            self.apply_global_limits_to_session(&session, &next);
        }
        *self.settings.write() = next.clone();
        self.push_log("info", "Settings saved");
        next
    }

    pub fn toggle_alt_speed(&self) -> SatorSettings {
        let mut cfg = self.settings.read().clone();
        cfg.alt_speed_enabled = !cfg.alt_speed_enabled;
        let updated = self.update_settings(cfg);
        self.push_log(
            "info",
            if updated.alt_speed_enabled {
                "Alternative speed limits enabled"
            } else {
                "Alternative speed limits disabled"
            },
        );
        updated
    }

    pub fn get_snapshot(&self) -> Result<EngineSnapshotDto> {
        let session = self
            .session
            .read()
            .clone()
            .ok_or_else(|| anyhow!("BitTorrent session not initialized"))?;

        // Extract scalar settings under a short borrow (zero full SatorSettings clone)
        let (enable_dht, listen_port_cfg, alt_active, eff_down, eff_up, default_save_path) = {
            let cfg = self.settings.read();
            let (alt_active, eff_down, eff_up) = self.effective_limits_kib(&cfg);
            (
                cfg.enable_dht,
                cfg.listen_port,
                alt_active,
                eff_down,
                eff_up,
                cfg.default_save_path.clone(),
            )
        };

        let s_stats = session.stats_snapshot();
        let dht_nodes = session
            .get_dht()
            .map(|d| d.with_routing_tables(|v4, v6| v4.len() + v6.len()))
            .unwrap_or(0);

        // Borrow metadata directly without cloning rss_feeds / rss_rules / downloaded_rss_ids / entire torrent map
        let (mut torrents, categories, tags) = {
            let meta = self.meta.read();
            let list: Vec<TorrentItemDto> = session.with_torrents(|iter| {
                iter.map(|(id, handle)| {
                    let st = handle.stats();
                    let ih = handle.info_hash().as_string();
                    let extra_opt = meta.torrents.get(&ih);
                    let total_pieces = handle
                        .metadata
                        .load()
                        .as_ref()
                        .map(|m| m.info.lengths().total_pieces())
                        .unwrap_or(0);
                    let name = match extra_opt {
                        Some(ex) if !ex.custom_name.trim().is_empty() => ex.custom_name.clone(),
                        _ => handle.name().unwrap_or_else(|| ih.clone()),
                    };
                    let save_path = handle.output_folder().to_string_lossy().into_owned();
                    let removed = extra_opt.map(|e| e.removed_trackers.as_slice()).unwrap_or(&[]);
                    let mut trackers: Vec<String> = handle
                        .shared()
                        .trackers
                        .iter()
                        .map(|u| u.to_string())
                        .filter(|u| !removed.contains(u))
                        .collect();
                    if let Some(ex) = extra_opt {
                        for ct in &ex.custom_trackers {
                            if !removed.contains(ct) && !trackers.contains(ct) {
                                trackers.push(ct.clone());
                            }
                        }
                    }
                    trackers.sort();

                    let (down_bps, up_bps, eta_secs, peers_connected, peers_seen, peers_connecting) =
                        if let Some(live) = &st.live {
                            let ps = &live.snapshot.peer_stats;
                            let connected = ps.live;
                            let down = live.download_speed.as_bytes();
                            let remaining = st.total_bytes.saturating_sub(st.progress_bytes);
                            let eta = if !st.finished && down > 0 {
                                Some(remaining / down)
                            } else {
                                None
                            };
                            (
                                down,
                                live.upload_speed.as_bytes(),
                                eta,
                                connected as usize,
                                ps.seen as usize,
                                ps.connecting as usize,
                            )
                        } else {
                            (0, 0, None, 0, 0, 0)
                        };

                    let paused = matches!(st.state, TorrentStatsState::Paused)
                        || matches!(st.state, TorrentStatsState::Initializing { paused: true });
                    let state = match st.state {
                        TorrentStatsState::Error => "error",
                        TorrentStatsState::Paused => {
                            if st.finished {
                                "paused_up"
                            } else {
                                "paused_dl"
                            }
                        }
                        TorrentStatsState::Initializing { paused: true } => "paused_dl",
                        TorrentStatsState::Initializing { paused: false } => "checking",
                        TorrentStatsState::Live => {
                            if st.finished {
                                if up_bps > 0 {
                                    "seeding"
                                } else {
                                    "stalled_up"
                                }
                            } else if st.total_bytes == 0 {
                                "metadata"
                            } else if down_bps > 0 {
                                "downloading"
                            } else {
                                "stalled_dl"
                            }
                        }
                    }
                    .to_string();

                    let progress_pct = if st.total_bytes > 0 {
                        (st.progress_bytes as f64 / st.total_bytes as f64 * 100.0).clamp(0.0, 100.0)
                    } else if st.finished {
                        100.0
                    } else {
                        0.0
                    };
                    let ratio = if st.progress_bytes > 0 {
                        st.uploaded_bytes as f64 / st.progress_bytes as f64
                    } else {
                        0.0
                    };
                    let magnet_uri = match extra_opt {
                        Some(ex) if !ex.magnet_uri.is_empty() => ex.magnet_uri.clone(),
                        _ => build_magnet_uri(&ih, &name, &trackers),
                    };

                    TorrentItemDto {
                        id,
                        info_hash: ih,
                        name,
                        state,
                        error: st.error,
                        total_bytes: st.total_bytes,
                        progress_bytes: st.progress_bytes,
                        uploaded_bytes: st.uploaded_bytes,
                        progress_pct,
                        down_speed_bps: down_bps,
                        up_speed_bps: up_bps,
                        eta_secs,
                        ratio,
                        peers_connected,
                        peers_seen,
                        peers_connecting,
                        finished: st.finished,
                        paused,
                        total_pieces,
                        save_path,
                        category: extra_opt.map(|e| e.category.clone()).unwrap_or_default(),
                        tags: extra_opt.map(|e| e.tags.clone()).unwrap_or_default(),
                        added_unix_ms: extra_opt.map(|e| e.added_unix_ms).unwrap_or(0),
                        completed_unix_ms: extra_opt.and_then(|e| e.completed_unix_ms),
                        seeding_seconds: extra_opt.map(|e| e.seeding_seconds).unwrap_or(0),
                        queue_position: extra_opt.map(|e| e.queue_position).unwrap_or(0),
                        force_started: extra_opt.map(|e| e.force_started).unwrap_or(false),
                        down_limit_kib: extra_opt.map(|e| e.down_limit_kib).unwrap_or(0),
                        up_limit_kib: extra_opt.map(|e| e.up_limit_kib).unwrap_or(0),
                        trackers,
                        magnet_uri,
                    }
                })
                .collect()
            });
            (list, meta.categories.clone(), meta.tags.clone())
        };

        // Include any in-flight magnet links that are actively resolving BEP-9 metadata
        {
            let pending = self.pending_magnets.read();
            if !pending.is_empty() {
                for pm in pending.values() {
                    if torrents.iter().any(|t| t.info_hash == pm.info_hash) {
                        continue;
                    }
                    torrents.push(TorrentItemDto {
                        id: pm.id,
                        info_hash: pm.info_hash.clone(),
                        name: pm.name.clone(),
                        state: if pm.error.is_some() {
                            "error".to_string()
                        } else {
                            "metadata".to_string()
                        },
                        error: pm.error.clone(),
                        total_bytes: 0,
                        progress_bytes: 0,
                        uploaded_bytes: 0,
                        progress_pct: 0.0,
                        down_speed_bps: 0,
                        up_speed_bps: 0,
                        eta_secs: None,
                        ratio: 0.0,
                        peers_connected: 0,
                        peers_seen: 0,
                        peers_connecting: if pm.error.is_none() { 1 } else { 0 },
                        finished: false,
                        paused: false,
                        total_pieces: 0,
                        save_path: pm.save_path.clone(),
                        category: pm.category.clone(),
                        tags: pm.tags.clone(),
                        added_unix_ms: pm.added_unix_ms,
                        completed_unix_ms: None,
                        seeding_seconds: 0,
                        queue_position: pm.queue_position,
                        force_started: false,
                        down_limit_kib: pm.down_limit_kib,
                        up_limit_kib: pm.up_limit_kib,
                        trackers: pm.trackers.clone(),
                        magnet_uri: pm.magnet_uri.clone(),
                    });
                }
            }
        }

        if torrents.len() > 1 {
            torrents.sort_by_key(|t| (t.queue_position, t.id));
        }
        let active_torrents = torrents
            .iter()
            .filter(|t| t.down_speed_bps > 0 || t.up_speed_bps > 0 || t.state == "metadata")
            .count();
        let total_torrents = torrents.len();
        let free_disk = self.get_cached_free_disk_bytes(&default_save_path);
        let newly_completed = {
            let mut pc = self.pending_completed.write();
            if pc.is_empty() {
                Vec::new()
            } else {
                std::mem::take(&mut *pc)
            }
        };
        let speed_history = {
            let hist = self.speed_history.read();
            let mut out = Vec::with_capacity(hist.len());
            out.extend(hist.iter().cloned());
            out
        };

        Ok(EngineSnapshotDto {
            timestamp_unix_ms: now_unix_ms(),
            session: SessionStatsDto {
                down_speed_bps: s_stats.download_speed.as_bytes(),
                up_speed_bps: s_stats.upload_speed.as_bytes(),
                total_downloaded_bytes: s_stats.counters.fetched_bytes,
                total_uploaded_bytes: s_stats.counters.uploaded_bytes,
                dht_nodes,
                dht_enabled: enable_dht,
                listen_port: session.announce_port().unwrap_or(listen_port_cfg),
                peers_live_tcp: s_stats.peers.live_tcp as usize,
                peers_live_utp: s_stats.peers.live_utp as usize,
                peers_connecting: s_stats.peers.connecting as usize,
                uptime_secs: s_stats.uptime_seconds,
                free_disk_bytes: free_disk,
                alt_speed_active: alt_active,
                effective_down_limit_kib: eff_down,
                effective_up_limit_kib: eff_up,
                active_torrents,
                total_torrents,
            },
            torrents,
            categories,
            tags,
            speed_history,
            newly_completed,
        })
    }

    pub fn get_torrent_detail(&self, id: usize) -> Result<TorrentDetailDto> {
        // Handle pending magnets cleanly
        if id >= PENDING_ID_BASE {
            let pending = self.pending_magnets.read();
            if let Some(pm) = pending.get(&id) {
                return Ok(TorrentDetailDto {
                    id: pm.id,
                    info_hash: pm.info_hash.clone(),
                    name: pm.name.clone(),
                    save_path: pm.save_path.clone(),
                    total_pieces: 0,
                    have_pieces: 0,
                    piece_buckets: Vec::new(),
                    files: Vec::new(),
                    peers: Vec::new(),
                    trackers: pm
                        .trackers
                        .iter()
                        .enumerate()
                        .map(|(i, u)| TrackerDto {
                            url: u.clone(),
                            status: "working".to_string(),
                            tier: i,
                        })
                        .collect(),
                    magnet_uri: pm.magnet_uri.clone(),
                    comment: pm.error.clone().unwrap_or_default(),
                    wasted_bytes: 0,
                    avg_piece_ms: None,
                });
            }
        }

        let session = self
            .session
            .read()
            .clone()
            .ok_or_else(|| anyhow!("session not initialized"))?;
        let api = Api::new(session.clone(), None);
        let handle = session
            .get(TorrentIdOrHash::Id(id))
            .ok_or_else(|| anyhow!("torrent {id} not found"))?;
        let st = handle.stats();
        let ih = handle.info_hash().as_string();
        let extra = self
            .meta
            .read()
            .torrents
            .get(&ih)
            .cloned()
            .unwrap_or_default();

        // Files
        let only_files = handle.only_files();
        let files: Vec<TorrentFileDto> = handle
            .metadata
            .load()
            .as_ref()
            .map(|m| {
                m.info
                    .iter_file_details()
                    .enumerate()
                    .map(|(idx, fd)| {
                        let prog = st.file_progress.get(idx).copied().unwrap_or(0);
                        let pct = if fd.len > 0 {
                            (prog as f64 / fd.len as f64 * 100.0).clamp(0.0, 100.0)
                        } else {
                            100.0
                        };
                        let included = only_files
                            .as_ref()
                            .map(|o| o.contains(&idx))
                            .unwrap_or(true);
                        TorrentFileDto {
                            index: idx,
                            name: fd.filename.to_string(),
                            length: fd.len,
                            progress_bytes: prog,
                            progress_pct: pct,
                            included,
                        }
                    })
                    .collect()
            })
            .unwrap_or_default();

        // Peers
        let mut peers = Vec::new();
        if let Ok(psnap) = api.api_peer_stats(TorrentIdOrHash::Id(id), Default::default()) {
            for (addr, p) in psnap.peers {
                if p.state == "live"
                    || p.state == "connecting"
                    || p.counters.fetched_bytes > 0
                    || p.counters.uploaded_bytes > 0
                {
                    peers.push(PeerDto {
                        address: addr,
                        client: p.client_name.unwrap_or_else(|| "BitTorrent".to_string()),
                        protocol: p
                            .conn_kind
                            .map(|k| k.to_string())
                            .unwrap_or_else(|| "tcp".to_string()),
                        state: p.state.to_string(),
                        downloaded_bytes: p.counters.fetched_bytes,
                        uploaded_bytes: p.counters.uploaded_bytes,
                        fetched_pieces: p.counters.downloaded_and_checked_pieces,
                        connection_attempts: p.counters.connection_attempts,
                        errors: p.counters.errors,
                    });
                }
            }
            peers.sort_by(|a, b| {
                let a_live = a.state == "live";
                let b_live = b.state == "live";
                b_live
                    .cmp(&a_live)
                    .then_with(|| b.downloaded_bytes.cmp(&a.downloaded_bytes))
                    .then_with(|| a.address.cmp(&b.address))
            });
            peers.truncate(200);
        }

        // Piece availability / completion buckets
        let (total_pieces, have_pieces, piece_buckets) =
            if let Ok((bf, total)) = api.api_dump_haves(TorrentIdOrHash::Id(id)) {
                let total_u = total as usize;
                let mut have_cnt = 0u32;
                let bucket_count = PIECE_MAP_BUCKETS.min(total_u.max(1));
                let mut buckets = vec![0u8; bucket_count];
                if total_u > 0 {
                    for b in 0..bucket_count {
                        let start = b * total_u / bucket_count;
                        let end = ((b + 1) * total_u / bucket_count)
                            .max(start + 1)
                            .min(total_u);
                        let mut ones = 0usize;
                        for idx in start..end {
                            if bf.get(idx).map(|bit| *bit).unwrap_or(false) {
                                ones += 1;
                                have_cnt += 1;
                            }
                        }
                        let span = (end - start).max(1);
                        buckets[b] = ((ones * 255) / span) as u8;
                    }
                }
                (total, have_cnt, buckets)
            } else {
                let total = handle
                    .metadata
                    .load()
                    .as_ref()
                    .map(|m| m.info.lengths().total_pieces())
                    .unwrap_or(0);
                let fill = if st.finished { 255u8 } else { 0u8 };
                let have = if st.finished { total } else { 0 };
                let buckets = vec![fill; PIECE_MAP_BUCKETS.min(total.max(1) as usize)];
                (total, have, buckets)
            };

        // Trackers
        let mut trackers: Vec<TrackerDto> = handle
            .shared()
            .trackers
            .iter()
            .map(|u| u.to_string())
            .filter(|u| !extra.removed_trackers.contains(u))
            .enumerate()
            .map(|(i, u)| TrackerDto {
                url: u,
                status: if matches!(st.state, TorrentStatsState::Live) {
                    "working".to_string()
                } else {
                    "idle".to_string()
                },
                tier: i,
            })
            .collect();
        for ct in &extra.custom_trackers {
            if !extra.removed_trackers.contains(ct) && !trackers.iter().any(|t| t.url == *ct) {
                trackers.push(TrackerDto {
                    url: ct.clone(),
                    status: "custom".to_string(),
                    tier: trackers.len(),
                });
            }
        }

        let name = if !extra.custom_name.trim().is_empty() {
            extra.custom_name.clone()
        } else {
            handle.name().unwrap_or_else(|| ih.clone())
        };
        let tracker_urls: Vec<String> = trackers.iter().map(|t| t.url.clone()).collect();
        let magnet_uri = if !extra.magnet_uri.is_empty() {
            extra.magnet_uri
        } else {
            build_magnet_uri(&ih, &name, &tracker_urls)
        };

        let (wasted_bytes, avg_piece_ms) = if let Some(live) = &st.live {
            let wasted = live
                .snapshot
                .fetched_bytes
                .saturating_sub(live.snapshot.downloaded_and_checked_bytes);
            let avg_ms = live
                .average_piece_download_time
                .map(|d| d.as_millis() as u64);
            (wasted, avg_ms)
        } else {
            (0, None)
        };

        Ok(TorrentDetailDto {
            id,
            info_hash: ih,
            name,
            save_path: handle.output_folder().to_string_lossy().into_owned(),
            total_pieces,
            have_pieces,
            piece_buckets,
            files,
            peers,
            trackers,
            magnet_uri,
            comment: extra.comment,
            wasted_bytes,
            avg_piece_ms,
        })
    }

    pub fn preview_torrent(&self, source: &str, is_file_path: bool) -> Result<PreviewTorrentDto> {
        self.rt
            .block_on(self.preview_torrent_async(source, is_file_path))
    }

    async fn preview_torrent_async(
        &self,
        source: &str,
        is_file_path: bool,
    ) -> Result<PreviewTorrentDto> {
        let session = self
            .session
            .read()
            .clone()
            .ok_or_else(|| anyhow!("session not initialized"))?;
        let cleaned = normalize_torrent_source(source, is_file_path);
        let add = if is_file_path {
            AddTorrent::from_local_filename(&cleaned)?
        } else {
            AddTorrent::from_url(cleaned)
        };
        let opts = AddTorrentOptions {
            list_only: true,
            ..Default::default()
        };
        let resp = tokio::time::timeout(Duration::from_secs(18), session.add_torrent(add, Some(opts)))
            .await
            .map_err(|_| anyhow!("Timed out fetching magnet metadata (try clicking Add directly to fetch in background)"))??;
        let default_save = self.settings.read().default_save_path.clone();
        match resp {
            AddTorrentResponse::ListOnly(lo) => {
                let mut total_bytes = 0u64;
                let files: Vec<PreviewFileDto> = lo
                    .info
                    .iter_file_details()
                    .enumerate()
                    .map(|(idx, fd)| {
                        total_bytes = total_bytes.saturating_add(fd.len);
                        PreviewFileDto {
                            index: idx,
                            name: fd.filename.to_string(),
                            length: fd.len,
                            included: true,
                        }
                    })
                    .collect();
                let name = lo
                    .info
                    .name()
                    .map(|n| n.into_owned())
                    .unwrap_or_else(|| lo.info_hash.as_string());
                Ok(PreviewTorrentDto {
                    info_hash: lo.info_hash.as_string(),
                    name,
                    total_bytes,
                    total_pieces: lo.info.lengths().total_pieces(),
                    files,
                    default_save_path: default_save,
                })
            }
            AddTorrentResponse::AlreadyManaged(_, handle)
            | AddTorrentResponse::Added(_, handle) => {
                let st = handle.stats();
                Ok(PreviewTorrentDto {
                    info_hash: handle.info_hash().as_string(),
                    name: handle
                        .name()
                        .unwrap_or_else(|| handle.info_hash().as_string()),
                    total_bytes: st.total_bytes,
                    total_pieces: 0,
                    files: Vec::new(),
                    default_save_path: default_save,
                })
            }
        }
    }

    pub fn add_torrent(self: &Arc<Self>, req: AddTorrentRequest) -> Result<TorrentItemDto> {
        let cleaned = normalize_torrent_source(&req.source, req.is_file_path);
        let is_magnet = !req.is_file_path
            && (cleaned.starts_with("magnet:")
                || (cleaned.len() == 40 && cleaned.bytes().all(|b| b.is_ascii_hexdigit())));

        if is_magnet {
            return self.add_magnet_instant(req, cleaned);
        }

        let mut req_clean = req;
        req_clean.source = cleaned;
        self.rt.block_on(self.add_torrent_sync_or_async(req_clean))
    }

    /// Adds a magnet link immediately (returns in <5ms with status = "metadata"),
    /// while resolving BEP-9 metadata asynchronously in Tokio so the UI never hangs!
    fn add_magnet_instant(
        self: &Arc<Self>,
        req: AddTorrentRequest,
        cleaned_magnet: String,
    ) -> Result<TorrentItemDto> {
        let session = self
            .session
            .read()
            .clone()
            .ok_or_else(|| anyhow!("session not initialized"))?;
        let cfg = self.settings.read().clone();

        let parsed = Magnet::parse(&cleaned_magnet)
            .map_err(|e| anyhow!("Invalid magnet link: {e:#}"))?;
        let info_hash_id20 = parsed
            .as_id20()
            .ok_or_else(|| anyhow!("Magnet link does not contain a valid BTv1 info hash"))?;
        let ih = info_hash_id20.as_string();

        // Already managed in librqbit?
        if let Some(existing) = session.get(TorrentIdOrHash::Hash(info_hash_id20)) {
            let snap = self.get_snapshot()?;
            if let Some(t) = snap.torrents.into_iter().find(|t| t.id == existing.id()) {
                return Ok(t);
            }
        }

        // Already resolving in pending_magnets?
        if let Some(pm_id) = self
            .pending_magnets
            .read()
            .values()
            .find(|p| p.info_hash == ih)
            .map(|p| p.id)
        {
            let snap = self.get_snapshot()?;
            if let Some(t) = snap.torrents.into_iter().find(|t| t.id == pm_id) {
                return Ok(t);
            }
        }

        let display_name = parsed
            .name
            .clone()
            .filter(|s| !s.trim().is_empty())
            .unwrap_or_else(|| ih.clone());

        let effective_save = resolve_effective_save_path(&req, &cfg, &self.meta.read());
        let custom_output_folder = if paths_equal(&effective_save, &cfg.default_save_path) {
            None
        } else {
            let _ = fs::create_dir_all(&effective_save);
            Some(effective_save.clone())
        };

        let mut trackers = parsed.trackers.clone();
        for t in &cfg.default_trackers {
            if !trackers.contains(t) {
                trackers.push(t.clone());
            }
        }
        for t in &req.trackers {
            let trimmed = t.trim().to_string();
            if !trimmed.is_empty() && !trackers.contains(&trimmed) {
                trackers.push(trimmed);
            }
        }

        let added_ms = now_unix_ms();
        let queue_pos = {
            let mut meta = self.meta.write();
            let pos = meta.next_queue_pos;
            meta.next_queue_pos = meta.next_queue_pos.saturating_add(1);
            let mut new_tags = Vec::new();
            for tag in &req.tags {
                let t = tag.trim().to_string();
                if !t.is_empty() {
                    if !meta.tags.contains(&t) {
                        meta.tags.push(t.clone());
                    }
                    new_tags.push(t);
                }
            }
            let entry = meta.torrents.entry(ih.clone()).or_default();
            if entry.added_unix_ms == 0 {
                entry.added_unix_ms = added_ms;
                entry.queue_position = pos;
            }
            if !req.category.trim().is_empty() {
                entry.category = req.category.trim().to_string();
            }
            for t in &new_tags {
                if !entry.tags.contains(t) {
                    entry.tags.push(t.clone());
                }
            }
            entry.down_limit_kib = req.down_limit_kib;
            entry.up_limit_kib = req.up_limit_kib;
            entry.magnet_uri = cleaned_magnet.clone();
            let qpos = entry.queue_position;
            save_metadata(&meta);
            qpos
        };

        let pending_id = self.next_pending_id.fetch_add(1, Ordering::Relaxed);
        let cancelled = Arc::new(AtomicBool::new(false));
        let clean_tags: Vec<String> = req
            .tags
            .iter()
            .map(|t| t.trim().to_string())
            .filter(|t| !t.is_empty())
            .collect();

        {
            self.pending_magnets.write().insert(
                pending_id,
                PendingMagnet {
                    id: pending_id,
                    info_hash: ih.clone(),
                    name: display_name.clone(),
                    magnet_uri: cleaned_magnet.clone(),
                    save_path: effective_save.clone(),
                    category: req.category.trim().to_string(),
                    tags: clean_tags.clone(),
                    trackers: trackers.clone(),
                    added_unix_ms: added_ms,
                    queue_position: queue_pos,
                    down_limit_kib: req.down_limit_kib,
                    up_limit_kib: req.up_limit_kib,
                    error: None,
                    cancelled: cancelled.clone(),
                },
            );
        }

        self.push_log("info", &format!("Fetching magnet metadata: {display_name}"));

        // Spawn async resolution in Tokio runtime
        let engine_arc = self.clone();
        let opts = AddTorrentOptions {
            paused: req.paused,
            only_files: req.only_files.clone(),
            overwrite: true,
            output_folder: custom_output_folder,
            ratelimits: LimitsConfig {
                download_bps: kib_to_nonzero_bps(req.down_limit_kib),
                upload_bps: kib_to_nonzero_bps(req.up_limit_kib),
            },
            trackers: if trackers.is_empty() {
                None
            } else {
                Some(trackers.clone())
            },
            peer_limit: Some(cfg.max_peers_per_torrent as usize),
            ..Default::default()
        };

        let task_name = display_name.clone();
        self.rt.spawn(async move {
            let res = session
                .add_torrent(AddTorrent::from_url(cleaned_magnet), Some(opts))
                .await;

            if cancelled.load(Ordering::Relaxed) {
                if let Ok(AddTorrentResponse::Added(real_id, _)) = res {
                    let _ = session.delete(TorrentIdOrHash::Id(real_id), false).await;
                }
                engine_arc.pending_magnets.write().remove(&pending_id);
                return;
            }

            match res {
                Ok(AddTorrentResponse::Added(_, handle))
                | Ok(AddTorrentResponse::AlreadyManaged(_, handle)) => {
                    let resolved_name = handle.name().unwrap_or_else(|| task_name.clone());
                    engine_arc.pending_magnets.write().remove(&pending_id);
                    engine_arc.push_log("info", &format!("Started magnet download: {resolved_name}"));
                }
                Ok(AddTorrentResponse::ListOnly(_)) => {
                    engine_arc.pending_magnets.write().remove(&pending_id);
                }
                Err(err) => {
                    let msg = format!("{err:#}");
                    engine_arc.push_log("warn", &format!("Magnet failed ({task_name}): {msg}"));
                    if let Some(pm) = engine_arc.pending_magnets.write().get_mut(&pending_id) {
                        pm.error = Some(msg);
                    }
                }
            }
        });

        Ok(TorrentItemDto {
            id: pending_id,
            info_hash: ih,
            name: display_name,
            state: "metadata".to_string(),
            error: None,
            total_bytes: 0,
            progress_bytes: 0,
            uploaded_bytes: 0,
            progress_pct: 0.0,
            down_speed_bps: 0,
            up_speed_bps: 0,
            eta_secs: None,
            ratio: 0.0,
            peers_connected: 0,
            peers_seen: 0,
            peers_connecting: 1,
            finished: false,
            paused: false,
            total_pieces: 0,
            save_path: effective_save,
            category: req.category.trim().to_string(),
            tags: clean_tags,
            added_unix_ms: added_ms,
            completed_unix_ms: None,
            seeding_seconds: 0,
            queue_position: queue_pos,
            force_started: false,
            down_limit_kib: req.down_limit_kib,
            up_limit_kib: req.up_limit_kib,
            trackers,
            magnet_uri: req.source,
        })
    }

    async fn add_torrent_sync_or_async(&self, req: AddTorrentRequest) -> Result<TorrentItemDto> {
        let session = self
            .session
            .read()
            .clone()
            .ok_or_else(|| anyhow!("session not initialized"))?;
        let cfg = self.settings.read().clone();

        let effective_save = resolve_effective_save_path(&req, &cfg, &self.meta.read());
        let custom_output_folder = if paths_equal(&effective_save, &cfg.default_save_path) {
            None
        } else {
            let _ = fs::create_dir_all(&effective_save);
            Some(effective_save)
        };

        let mut merged_trackers = cfg.default_trackers.clone();
        for t in &req.trackers {
            let trimmed = t.trim();
            if !trimmed.is_empty() && !merged_trackers.iter().any(|x| x == trimmed) {
                merged_trackers.push(trimmed.to_string());
            }
        }

        let add = if req.is_file_path {
            AddTorrent::from_local_filename(&req.source)?
        } else {
            AddTorrent::from_url(&req.source)
        };

        let opts = AddTorrentOptions {
            paused: req.paused,
            only_files: req.only_files.clone(),
            overwrite: true,
            output_folder: custom_output_folder,
            ratelimits: LimitsConfig {
                download_bps: kib_to_nonzero_bps(req.down_limit_kib),
                upload_bps: kib_to_nonzero_bps(req.up_limit_kib),
            },
            trackers: if merged_trackers.is_empty() {
                None
            } else {
                Some(merged_trackers.clone())
            },
            peer_limit: Some(cfg.max_peers_per_torrent as usize),
            ..Default::default()
        };

        let resp = session.add_torrent(add, Some(opts)).await?;
        let (id, handle) = match resp {
            AddTorrentResponse::Added(id, h) => (id, h),
            AddTorrentResponse::AlreadyManaged(id, h) => (id, h),
            AddTorrentResponse::ListOnly(_) => return Err(anyhow!("unexpected list_only response")),
        };

        let ih = handle.info_hash().as_string();
        let name = handle.name().unwrap_or_else(|| ih.clone());
        {
            let mut meta = self.meta.write();
            let next_pos = meta.next_queue_pos;
            meta.next_queue_pos = meta.next_queue_pos.saturating_add(1);
            let mut new_tags = Vec::new();
            for tag in &req.tags {
                let t = tag.trim().to_string();
                if !t.is_empty() {
                    if !meta.tags.contains(&t) {
                        meta.tags.push(t.clone());
                    }
                    new_tags.push(t);
                }
            }
            let entry = meta.torrents.entry(ih.clone()).or_default();
            if entry.added_unix_ms == 0 {
                entry.added_unix_ms = now_unix_ms();
                entry.queue_position = next_pos;
            }
            if !req.category.trim().is_empty() {
                entry.category = req.category.trim().to_string();
            }
            for t in new_tags {
                if !entry.tags.contains(&t) {
                    entry.tags.push(t);
                }
            }
            entry.down_limit_kib = req.down_limit_kib;
            entry.up_limit_kib = req.up_limit_kib;
            if !req.is_file_path && req.source.starts_with("magnet:") {
                entry.magnet_uri = req.source.clone();
            }
            save_metadata(&meta);
        }

        self.push_log("info", &format!("Added torrent: {name}"));
        let snap = self.get_snapshot()?;
        snap.torrents
            .into_iter()
            .find(|t| t.id == id)
            .ok_or_else(|| anyhow!("added torrent not found in snapshot"))
    }

    pub fn pause_torrent(&self, id: usize) -> Result<()> {
        if id >= PENDING_ID_BASE {
            return Ok(());
        }
        let session = self
            .session
            .read()
            .clone()
            .ok_or_else(|| anyhow!("session not initialized"))?;
        let handle = session
            .get(TorrentIdOrHash::Id(id))
            .ok_or_else(|| anyhow!("torrent not found"))?;
        self.rt.block_on(session.pause(&handle))?;
        self.push_log(
            "info",
            &format!(
                "Paused: {}",
                handle.name().unwrap_or_else(|| id.to_string())
            ),
        );
        Ok(())
    }

    pub fn resume_torrent(&self, id: usize, force: bool) -> Result<()> {
        if id >= PENDING_ID_BASE {
            return Ok(());
        }
        let session = self
            .session
            .read()
            .clone()
            .ok_or_else(|| anyhow!("session not initialized"))?;
        let handle = session
            .get(TorrentIdOrHash::Id(id))
            .ok_or_else(|| anyhow!("torrent not found"))?;
        if force {
            let ih = handle.info_hash().as_string();
            let mut meta = self.meta.write();
            meta.torrents.entry(ih).or_default().force_started = true;
            save_metadata(&meta);
        }
        self.rt.block_on(session.unpause(&handle))?;
        self.push_log(
            "info",
            &format!(
                "{}: {}",
                if force { "Force started" } else { "Resumed" },
                handle.name().unwrap_or_else(|| id.to_string())
            ),
        );
        Ok(())
    }

    pub fn pause_all(&self) -> Result<()> {
        let session = self
            .session
            .read()
            .clone()
            .ok_or_else(|| anyhow!("session not initialized"))?;
        let handles: Vec<_> = session.with_torrents(|iter| iter.map(|(_, h)| h.clone()).collect());
        self.rt.block_on(async {
            for h in handles {
                let _ = session.pause(&h).await;
            }
        });
        self.push_log("info", "Paused all torrents");
        Ok(())
    }

    pub fn resume_all(&self) -> Result<()> {
        let session = self
            .session
            .read()
            .clone()
            .ok_or_else(|| anyhow!("session not initialized"))?;
        let handles: Vec<_> = session.with_torrents(|iter| iter.map(|(_, h)| h.clone()).collect());
        self.rt.block_on(async {
            for h in handles {
                let _ = session.unpause(&h).await;
            }
        });
        self.push_log("info", "Resumed all torrents");
        Ok(())
    }

    pub fn delete_torrent(&self, id: usize, delete_files: bool) -> Result<()> {
        if id >= PENDING_ID_BASE {
            if let Some(pm) = self.pending_magnets.write().remove(&id) {
                pm.cancelled.store(true, Ordering::Relaxed);
                let mut meta = self.meta.write();
                meta.torrents.remove(&pm.info_hash);
                save_metadata(&meta);
                self.push_log("info", &format!("Cancelled pending magnet: {}", pm.name));
            }
            return Ok(());
        }

        let session = self
            .session
            .read()
            .clone()
            .ok_or_else(|| anyhow!("session not initialized"))?;
        let (ih, name) = session
            .get(TorrentIdOrHash::Id(id))
            .map(|h| {
                (
                    h.info_hash().as_string(),
                    h.name().unwrap_or_else(|| id.to_string()),
                )
            })
            .ok_or_else(|| anyhow!("torrent not found"))?;
        self.rt
            .block_on(session.delete(TorrentIdOrHash::Id(id), delete_files))?;
        {
            let mut meta = self.meta.write();
            meta.torrents.remove(&ih);
            save_metadata(&meta);
            self.completion_tracker.write().forget(&ih);
        }
        self.push_log(
            "info",
            &format!(
                "Removed{} torrent: {name}",
                if delete_files { " (with files)" } else { "" }
            ),
        );
        Ok(())
    }

    pub fn update_only_files(&self, id: usize, file_indices: Vec<usize>) -> Result<()> {
        if id >= PENDING_ID_BASE {
            return Ok(());
        }
        let session = self
            .session
            .read()
            .clone()
            .ok_or_else(|| anyhow!("session not initialized"))?;
        let handle = session
            .get(TorrentIdOrHash::Id(id))
            .ok_or_else(|| anyhow!("torrent not found"))?;
        let set: HashSet<usize> = file_indices.into_iter().collect();
        self.rt
            .block_on(session.update_only_files(&handle, &set))?;
        self.push_log(
            "info",
            &format!("Updated file selection for torrent #{id}"),
        );
        Ok(())
    }

    pub fn set_torrent_limits(&self, req: TorrentLimitsRequest) -> Result<()> {
        if req.id >= PENDING_ID_BASE {
            if let Some(pm) = self.pending_magnets.write().get_mut(&req.id) {
                pm.down_limit_kib = req.down_limit_kib;
                pm.up_limit_kib = req.up_limit_kib;
            }
            return Ok(());
        }
        let session = self
            .session
            .read()
            .clone()
            .ok_or_else(|| anyhow!("session not initialized"))?;
        let handle = session
            .get(TorrentIdOrHash::Id(req.id))
            .ok_or_else(|| anyhow!("torrent not found"))?;
        let ih = handle.info_hash().as_string();
        let mut meta = self.meta.write();
        let entry = meta.torrents.entry(ih).or_default();
        entry.down_limit_kib = req.down_limit_kib;
        entry.up_limit_kib = req.up_limit_kib;
        entry.max_ratio_override = req.max_ratio_override;
        save_metadata(&meta);
        Ok(())
    }

    pub fn set_torrent_category(&self, id: usize, category: &str) -> Result<()> {
        let ih = if id >= PENDING_ID_BASE {
            let mut pending = self.pending_magnets.write();
            let pm = pending
                .get_mut(&id)
                .ok_or_else(|| anyhow!("torrent not found"))?;
            pm.category = category.trim().to_string();
            pm.info_hash.clone()
        } else {
            let session = self
                .session
                .read()
                .clone()
                .ok_or_else(|| anyhow!("session not initialized"))?;
            let handle = session
                .get(TorrentIdOrHash::Id(id))
                .ok_or_else(|| anyhow!("torrent not found"))?;
            handle.info_hash().as_string()
        };
        let mut meta = self.meta.write();
        meta.torrents.entry(ih).or_default().category = category.trim().to_string();
        save_metadata(&meta);
        Ok(())
    }

    pub fn set_torrent_tags(&self, id: usize, tags: Vec<String>) -> Result<()> {
        let clean: Vec<String> = tags
            .into_iter()
            .map(|t| t.trim().to_string())
            .filter(|t| !t.is_empty())
            .collect();
        let ih = if id >= PENDING_ID_BASE {
            let mut pending = self.pending_magnets.write();
            let pm = pending
                .get_mut(&id)
                .ok_or_else(|| anyhow!("torrent not found"))?;
            pm.tags = clean.clone();
            pm.info_hash.clone()
        } else {
            let session = self
                .session
                .read()
                .clone()
                .ok_or_else(|| anyhow!("session not initialized"))?;
            let handle = session
                .get(TorrentIdOrHash::Id(id))
                .ok_or_else(|| anyhow!("torrent not found"))?;
            handle.info_hash().as_string()
        };
        let mut meta = self.meta.write();
        for t in &clean {
            if !meta.tags.contains(t) {
                meta.tags.push(t.clone());
            }
        }
        meta.torrents.entry(ih).or_default().tags = clean;
        save_metadata(&meta);
        Ok(())
    }

    pub fn upsert_category(&self, cat: CategoryDto) -> Vec<CategoryDto> {
        let mut meta = self.meta.write();
        let name = cat.name.trim().to_string();
        if !name.is_empty() {
            if let Some(existing) = meta.categories.iter_mut().find(|c| c.name == name) {
                existing.save_path = cat.save_path;
            } else {
                meta.categories.push(CategoryDto {
                    name,
                    save_path: cat.save_path,
                });
            }
            meta.categories.sort_by(|a, b| a.name.cmp(&b.name));
            save_metadata(&meta);
        }
        meta.categories.clone()
    }

    pub fn remove_category(&self, name: &str) -> Vec<CategoryDto> {
        let mut meta = self.meta.write();
        meta.categories.retain(|c| c.name != name);
        for extra in meta.torrents.values_mut() {
            if extra.category == name {
                extra.category.clear();
            }
        }
        save_metadata(&meta);
        meta.categories.clone()
    }

    pub fn add_tag(&self, tag: &str) -> Vec<String> {
        let mut meta = self.meta.write();
        let clean = tag.trim().to_string();
        if !clean.is_empty() && !meta.tags.contains(&clean) {
            meta.tags.push(clean);
            meta.tags.sort();
            save_metadata(&meta);
        }
        meta.tags.clone()
    }

    pub fn remove_tag(&self, tag: &str) -> Vec<String> {
        let mut meta = self.meta.write();
        meta.tags.retain(|t| t != tag);
        for extra in meta.torrents.values_mut() {
            extra.tags.retain(|t| t != tag);
        }
        save_metadata(&meta);
        meta.tags.clone()
    }

    pub fn move_queue(&self, id: usize, direction: &str) -> Result<()> {
        if id >= PENDING_ID_BASE {
            return Ok(());
        }
        let session = self
            .session
            .read()
            .clone()
            .ok_or_else(|| anyhow!("session not initialized"))?;
        let handle = session
            .get(TorrentIdOrHash::Id(id))
            .ok_or_else(|| anyhow!("torrent not found"))?;
        let target_ih = handle.info_hash().as_string();

        let mut ordered: Vec<(String, u32)> = {
            let meta = self.meta.read();
            session.with_torrents(|iter| {
                iter.map(|(tid, h)| {
                    let ih = h.info_hash().as_string();
                    let pos = meta
                        .torrents
                        .get(&ih)
                        .map(|m| m.queue_position)
                        .unwrap_or(tid as u32);
                    (ih, pos)
                })
                .collect()
            })
        };
        ordered.sort_by_key(|x| x.1);
        let Some(idx) = ordered.iter().position(|(ih, _)| *ih == target_ih) else {
            return Ok(());
        };
        match direction {
            "top" => {
                let item = ordered.remove(idx);
                ordered.insert(0, item);
            }
            "bottom" => {
                let item = ordered.remove(idx);
                ordered.push(item);
            }
            "up" if idx > 0 => ordered.swap(idx, idx - 1),
            "down" if idx + 1 < ordered.len() => ordered.swap(idx, idx + 1),
            _ => {}
        }

        let mut meta = self.meta.write();
        for (new_pos, (ih, _)) in ordered.into_iter().enumerate() {
            meta.torrents.entry(ih).or_default().queue_position = new_pos as u32;
        }
        save_metadata(&meta);
        Ok(())
    }

    pub fn add_tracker(&self, id: usize, tracker_url: &str) -> Result<()> {
        let url = Url::parse(tracker_url.trim()).context("invalid tracker URL")?;
        let u = url.to_string();
        if id >= PENDING_ID_BASE {
            if let Some(pm) = self.pending_magnets.write().get_mut(&id) {
                if !pm.trackers.contains(&u) {
                    pm.trackers.push(u.clone());
                }
            }
            return Ok(());
        }
        let session = self
            .session
            .read()
            .clone()
            .ok_or_else(|| anyhow!("session not initialized"))?;
        let handle = session
            .get(TorrentIdOrHash::Id(id))
            .ok_or_else(|| anyhow!("torrent not found"))?;
        let ih = handle.info_hash().as_string();
        let mut meta = self.meta.write();
        let entry = meta.torrents.entry(ih).or_default();
        entry.removed_trackers.retain(|x| x != &u);
        if !entry.custom_trackers.contains(&u) {
            entry.custom_trackers.push(u.clone());
        }
        save_metadata(&meta);
        self.push_log("info", &format!("Added tracker {u} to torrent #{id}"));
        Ok(())
    }

    pub fn edit_tracker(&self, id: usize, old_url: &str, new_url: &str) -> Result<()> {
        let parsed = Url::parse(new_url.trim()).context("invalid tracker URL")?;
        let next = parsed.to_string();
        let old = old_url.trim().to_string();
        if id >= PENDING_ID_BASE {
            if let Some(pm) = self.pending_magnets.write().get_mut(&id) {
                pm.trackers.retain(|x| x != &old);
                if !pm.trackers.contains(&next) {
                    pm.trackers.push(next.clone());
                }
            }
            return Ok(());
        }
        let session = self
            .session
            .read()
            .clone()
            .ok_or_else(|| anyhow!("session not initialized"))?;
        let handle = session
            .get(TorrentIdOrHash::Id(id))
            .ok_or_else(|| anyhow!("torrent not found"))?;
        let ih = handle.info_hash().as_string();
        let mut meta = self.meta.write();
        let entry = meta.torrents.entry(ih).or_default();
        entry.custom_trackers.retain(|x| x != &old);
        if !entry.removed_trackers.contains(&old) {
            entry.removed_trackers.push(old);
        }
        entry.removed_trackers.retain(|x| x != &next);
        if !entry.custom_trackers.contains(&next) {
            entry.custom_trackers.push(next.clone());
        }
        save_metadata(&meta);
        self.push_log("info", &format!("Updated tracker to {next} on torrent #{id}"));
        Ok(())
    }

    pub fn remove_tracker(&self, id: usize, tracker_url: &str) -> Result<()> {
        let target = tracker_url.trim().to_string();
        if id >= PENDING_ID_BASE {
            if let Some(pm) = self.pending_magnets.write().get_mut(&id) {
                pm.trackers.retain(|x| x != &target);
            }
            return Ok(());
        }
        let session = self
            .session
            .read()
            .clone()
            .ok_or_else(|| anyhow!("session not initialized"))?;
        let handle = session
            .get(TorrentIdOrHash::Id(id))
            .ok_or_else(|| anyhow!("torrent not found"))?;
        let ih = handle.info_hash().as_string();
        let mut meta = self.meta.write();
        let entry = meta.torrents.entry(ih).or_default();
        entry.custom_trackers.retain(|x| x != &target);
        if !entry.removed_trackers.contains(&target) {
            entry.removed_trackers.push(target.clone());
        }
        save_metadata(&meta);
        self.push_log("info", &format!("Removed tracker {target} from torrent #{id}"));
        Ok(())
    }

    pub fn apply_default_trackers_to_all(&self) -> Result<usize> {
        let defaults = self.settings.read().default_trackers.clone();
        let valid: Vec<String> = defaults
            .into_iter()
            .filter_map(|t| Url::parse(t.trim()).ok().map(|u| u.to_string()))
            .collect();
        let session = self
            .session
            .read()
            .clone()
            .ok_or_else(|| anyhow!("session not initialized"))?;
        let hashes: Vec<String> =
            session.with_torrents(|iter| iter.map(|(_, h)| h.info_hash().as_string()).collect());
        let mut meta = self.meta.write();
        let count = hashes.len();
        for ih in hashes {
            let entry = meta.torrents.entry(ih).or_default();
            for tr in &valid {
                entry.removed_trackers.retain(|x| x != tr);
                if !entry.custom_trackers.contains(tr) {
                    entry.custom_trackers.push(tr.clone());
                }
            }
        }
        save_metadata(&meta);
        self.push_log(
            "info",
            &format!("Applied {} default trackers to {} torrents", valid.len(), count),
        );
        Ok(count)
    }

    pub fn rename_torrent(&self, id: usize, new_name: &str) -> Result<()> {
        let clean = new_name.trim().to_string();
        if clean.is_empty() {
            return Err(anyhow!("Torrent name cannot be empty"));
        }
        let ih = if id >= PENDING_ID_BASE {
            let mut pending = self.pending_magnets.write();
            let pm = pending
                .get_mut(&id)
                .ok_or_else(|| anyhow!("torrent not found"))?;
            pm.name = clean.clone();
            pm.info_hash.clone()
        } else {
            let session = self
                .session
                .read()
                .clone()
                .ok_or_else(|| anyhow!("session not initialized"))?;
            let handle = session
                .get(TorrentIdOrHash::Id(id))
                .ok_or_else(|| anyhow!("torrent not found"))?;
            handle.info_hash().as_string()
        };
        let mut meta = self.meta.write();
        meta.torrents.entry(ih).or_default().custom_name = clean.clone();
        save_metadata(&meta);
        self.push_log("info", &format!("Renamed torrent #{id} to {clean}"));
        Ok(())
    }

    pub fn create_torrent_file(&self, req: CreateTorrentRequest) -> Result<CreateTorrentResponseDto> {
        self.rt.block_on(self.create_torrent_file_async(req))
    }

    async fn create_torrent_file_async(
        &self,
        req: CreateTorrentRequest,
    ) -> Result<CreateTorrentResponseDto> {
        let src = PathBuf::from(&req.source_path);
        if !src.exists() {
            return Err(anyhow!("Source path does not exist: {}", req.source_path));
        }
        let trackers: Vec<String> = req
            .trackers
            .into_iter()
            .map(|t| t.trim().to_string())
            .filter(|t| !t.is_empty())
            .collect();

        let spawner = BlockingSpawner::new(2);
        let opts = CreateTorrentOptions {
            name: req.name.as_deref().filter(|s| !s.trim().is_empty()),
            trackers,
            piece_length: req.piece_length.filter(|&p| p >= 16_384),
        };
        let created = create_torrent(&src, opts, &spawner).await?;
        let bytes = created.as_bytes()?;
        let out_path = PathBuf::from(&req.output_torrent_path);
        if let Some(parent) = out_path.parent() {
            fs::create_dir_all(parent)?;
        }
        fs::write(&out_path, &bytes)?;

        let info_hash = created.info_hash().as_string();
        let magnet_uri = created.as_magnet().to_string();
        let piece_length = created.as_info().info.data.piece_length;
        let total_bytes = created
            .as_info()
            .info
            .data
            .length
            .unwrap_or_else(|| {
                created
                    .as_info()
                    .info
                    .data
                    .files
                    .as_ref()
                    .map(|fs| fs.iter().map(|f| f.length).sum())
                    .unwrap_or(0)
            });

        if req.start_seeding {
            self.completion_tracker
                .write()
                .seed_known_finished(info_hash.clone());
            {
                let mut meta = self.meta.write();
                let entry = meta.torrents.entry(info_hash.clone()).or_default();
                if entry.completed_unix_ms.is_none() {
                    entry.completed_unix_ms = Some(now_unix_ms());
                }
                save_metadata(&meta);
            }
            if let Some(session) = self.session.read().clone() {
                let seed_opts = AddTorrentOptions {
                    overwrite: true,
                    output_folder: Some(created.output_folder.to_string_lossy().into_owned()),
                    ..Default::default()
                };
                let _ = session
                    .add_torrent(AddTorrent::from_bytes(bytes), Some(seed_opts))
                    .await;
            }
        }

        self.push_log(
            "info",
            &format!("Created torrent {} ({info_hash})", out_path.display()),
        );

        Ok(CreateTorrentResponseDto {
            info_hash,
            output_torrent_path: req.output_torrent_path,
            magnet_uri,
            total_bytes,
            piece_length,
        })
    }

    // ---- RSS Reader & Auto-Downloader ----

    pub fn get_rss_state(&self) -> (Vec<RssFeedDto>, Vec<RssRuleDto>) {
        let meta = self.meta.read();
        (meta.rss_feeds.clone(), meta.rss_rules.clone())
    }

    pub fn add_rss_feed(&self, url: &str) -> Result<RssFeedDto> {
        let trimmed = url.trim().to_string();
        let _ = Url::parse(&trimmed).context("invalid RSS feed URL")?;
        let id = format!("feed_{}", now_unix_ms());
        let feed = RssFeedDto {
            id: id.clone(),
            title: trimmed.clone(),
            url: trimmed,
            last_updated_unix_ms: 0,
            last_error: None,
            items: Vec::new(),
        };
        {
            let mut meta = self.meta.write();
            meta.rss_feeds.push(feed);
            save_metadata(&meta);
        }
        self.refresh_rss_feed(&id)
    }

    pub fn remove_rss_feed(&self, feed_id: &str) {
        let mut meta = self.meta.write();
        meta.rss_feeds.retain(|f| f.id != feed_id);
        save_metadata(&meta);
    }

    pub fn refresh_rss_feed(&self, feed_id: &str) -> Result<RssFeedDto> {
        self.rt.block_on(self.refresh_rss_feed_async(feed_id))
    }

    async fn refresh_rss_feed_async(&self, feed_id: &str) -> Result<RssFeedDto> {
        let url = {
            let meta = self.meta.read();
            meta.rss_feeds
                .iter()
                .find(|f| f.id == feed_id)
                .map(|f| f.url.clone())
                .ok_or_else(|| anyhow!("RSS feed not found"))?
        };

        let fetch_res = self.http_client().get(&url).send().await;
        let now = now_unix_ms();
        let mut auto_downloads: Vec<(String, RssRuleDto)> = Vec::new();
        let updated_feed: RssFeedDto;

        match fetch_res {
            Ok(resp) if resp.status().is_success() => {
                let xml = resp.text().await.unwrap_or_default();
                let (title, mut items) = parse_rss_xml(&xml);
                let mut meta = self.meta.write();
                let rules = meta.rss_rules.clone();
                let auto_enabled = self.settings.read().rss_auto_download;

                for item in &mut items {
                    let already = meta.downloaded_rss_ids.contains(&item.id);
                    item.downloaded = already;
                    if auto_enabled && !already {
                        if let Some(rule) =
                            rules.iter().find(|r| rule_matches(r, feed_id, &item.title))
                        {
                            auto_downloads.push((item.torrent_url.clone(), rule.clone()));
                            item.downloaded = true;
                            meta.downloaded_rss_ids.push(item.id.clone());
                        }
                    }
                }
                if meta.downloaded_rss_ids.len() > 2000 {
                    let drop_n = meta.downloaded_rss_ids.len() - 1500;
                    meta.downloaded_rss_ids.drain(0..drop_n);
                }

                let feed = meta
                    .rss_feeds
                    .iter_mut()
                    .find(|f| f.id == feed_id)
                    .ok_or_else(|| anyhow!("RSS feed removed during refresh"))?;
                feed.title = title;
                feed.last_updated_unix_ms = now;
                feed.last_error = None;
                feed.items = items;
                updated_feed = feed.clone();
                save_metadata(&meta);
            }
            Ok(resp) => {
                let err_msg = format!("HTTP {}", resp.status());
                let mut meta = self.meta.write();
                let feed = meta
                    .rss_feeds
                    .iter_mut()
                    .find(|f| f.id == feed_id)
                    .ok_or_else(|| anyhow!("RSS feed not found"))?;
                feed.last_updated_unix_ms = now;
                feed.last_error = Some(err_msg);
                updated_feed = feed.clone();
                save_metadata(&meta);
            }
            Err(err) => {
                let mut meta = self.meta.write();
                let feed = meta
                    .rss_feeds
                    .iter_mut()
                    .find(|f| f.id == feed_id)
                    .ok_or_else(|| anyhow!("RSS feed not found"))?;
                feed.last_updated_unix_ms = now;
                feed.last_error = Some(err.to_string());
                updated_feed = feed.clone();
                save_metadata(&meta);
            }
        }

        for (torrent_url, rule) in auto_downloads {
            let req = AddTorrentRequest {
                source: torrent_url,
                is_file_path: false,
                save_path: if rule.save_path.trim().is_empty() {
                    None
                } else {
                    Some(rule.save_path.clone())
                },
                category: rule.category.clone(),
                tags: vec!["rss".to_string()],
                paused: rule.start_paused,
                only_files: None,
                trackers: Vec::new(),
                down_limit_kib: 0,
                up_limit_kib: 0,
            };
            if let Ok(t) = self.add_torrent_sync_or_async(req).await {
                self.push_log(
                    "info",
                    &format!("RSS rule '{}' added: {}", rule.name, t.name),
                );
            }
        }

        Ok(updated_feed)
    }

    pub fn refresh_all_rss_feeds(&self) -> Vec<RssFeedDto> {
        self.rt.block_on(self.refresh_all_rss_feeds_async())
    }

    async fn refresh_all_rss_feeds_async(&self) -> Vec<RssFeedDto> {
        let ids: Vec<String> = self
            .meta
            .read()
            .rss_feeds
            .iter()
            .map(|f| f.id.clone())
            .collect();
        for id in ids {
            let _ = self.refresh_rss_feed_async(&id).await;
        }
        self.meta.read().rss_feeds.clone()
    }

    pub fn upsert_rss_rule(&self, mut rule: RssRuleDto) -> Vec<RssRuleDto> {
        let mut meta = self.meta.write();
        if rule.id.trim().is_empty() {
            rule.id = format!("rule_{}", now_unix_ms());
        }
        if let Some(existing) = meta.rss_rules.iter_mut().find(|r| r.id == rule.id) {
            *existing = rule;
        } else {
            meta.rss_rules.push(rule);
        }
        save_metadata(&meta);
        meta.rss_rules.clone()
    }

    pub fn remove_rss_rule(&self, rule_id: &str) -> Vec<RssRuleDto> {
        let mut meta = self.meta.write();
        meta.rss_rules.retain(|r| r.id != rule_id);
        save_metadata(&meta);
        meta.rss_rules.clone()
    }

    pub fn shutdown(&self) {
        self.running.store(false, Ordering::Relaxed);
        for pm in self.pending_magnets.write().values() {
            pm.cancelled.store(true, Ordering::Relaxed);
        }
        save_metadata(&self.meta.read());
        save_settings(&self.settings.read());
        if let Some(session) = self.session.write().take() {
            self.rt.block_on(session.stop());
        }
    }
}

pub fn normalize_torrent_source(raw: &str, is_file_path: bool) -> String {
    let trimmed = raw.trim().trim_matches('"').trim();
    if is_file_path {
        return trimmed.to_string();
    }
    if trimmed.starts_with("magnet:") || trimmed.starts_with("MAGNET:") {
        return trimmed.replace("&amp;", "&");
    }
    trimmed.to_string()
}

fn resolve_effective_save_path(
    req: &AddTorrentRequest,
    cfg: &SatorSettings,
    meta: &MetadataStoreData,
) -> String {
    if let Some(sp) = req.save_path.as_deref().map(str::trim).filter(|s| !s.is_empty()) {
        return sp.to_string();
    }
    if !req.category.trim().is_empty() {
        if let Some(cat) = meta.categories.iter().find(|c| c.name == req.category) {
            if !cat.save_path.trim().is_empty() {
                return cat.save_path.clone();
            }
        }
    }
    cfg.default_save_path.clone()
}

fn paths_equal(a: &str, b: &str) -> bool {
    a.trim()
        .trim_end_matches(['\\', '/'])
        .eq_ignore_ascii_case(b.trim().trim_end_matches(['\\', '/']))
}

fn build_session_options(
    cfg: &SatorSettings,
    persist_dir: PathBuf,
    persist_dht: bool,
) -> SessionOptions {
    let listen_addr: SocketAddr = if cfg.ipv4_only {
        (Ipv4Addr::UNSPECIFIED, cfg.listen_port).into()
    } else {
        (Ipv6Addr::UNSPECIFIED, cfg.listen_port).into()
    };

    let dht = if cfg.enable_dht {
        let mut d = DhtSessionConfig {
            port: if cfg.listen_port > 0 {
                Some(cfg.listen_port)
            } else {
                None
            },
            ..Default::default()
        };
        if !persist_dht {
            d.persistence = None;
        }
        Some(d)
    } else {
        None
    };

    let mut trackers = HashSet::new();
    for t in &cfg.default_trackers {
        if let Ok(u) = Url::parse(t.trim()) {
            trackers.insert(u);
        }
    }

    let connect = ConnectionOptions {
        enable_tcp: true,
        proxy_url: if cfg.socks_proxy_url.trim().is_empty() {
            None
        } else {
            Some(cfg.socks_proxy_url.trim().to_string())
        },
        peer_opts: None,
    };

    SessionOptions {
        dht,
        fastresume: true,
        persistence: Some(SessionPersistenceConfig::Json {
            folder: Some(persist_dir),
        }),
        listen: Some(ListenerOptions {
            mode: if cfg.enable_utp {
                ListenerMode::TcpAndUtp
            } else {
                ListenerMode::TcpOnly
            },
            listen_addr,
            enable_upnp_port_forwarding: cfg.enable_upnp,
            ipv4_only: cfg.ipv4_only,
            ..Default::default()
        }),
        connect: Some(connect),
        ratelimits: LimitsConfig {
            download_bps: kib_to_nonzero_bps(if cfg.alt_speed_enabled {
                cfg.alt_down_limit_kib
            } else {
                cfg.global_down_limit_kib
            }),
            upload_bps: kib_to_nonzero_bps(if cfg.alt_speed_enabled {
                cfg.alt_up_limit_kib
            } else {
                cfg.global_up_limit_kib
            }),
        },
        blocklist_url: if cfg.blocklist_url.trim().is_empty() {
            None
        } else {
            Some(cfg.blocklist_url.trim().to_string())
        },
        trackers,
        peer_limit: Some(cfg.max_peers_per_torrent as usize),
        concurrent_init_limit: Some(2),
        runtime_worker_threads: Some(2),
        disable_local_service_discovery: !cfg.enable_lsd,
        ipv4_only: cfg.ipv4_only,
        client_name_and_version: Some("Sator 1.0.3".to_string()),
        ..Default::default()
    }
}

pub fn kib_to_nonzero_bps(kib: u32) -> Option<NonZeroU32> {
    if kib == 0 {
        None
    } else {
        NonZeroU32::new(kib.saturating_mul(1024))
    }
}

pub fn build_magnet_uri(info_hash: &str, name: &str, trackers: &[String]) -> String {
    let mut uri = format!("magnet:?xt=urn:btih:{info_hash}");
    if !name.is_empty() {
        let encoded: String = url::form_urlencoded::byte_serialize(name.as_bytes()).collect();
        uri.push_str("&dn=");
        uri.push_str(&encoded);
    }
    for tr in trackers.iter().take(10) {
        let encoded: String = url::form_urlencoded::byte_serialize(tr.as_bytes()).collect();
        uri.push_str("&tr=");
        uri.push_str(&encoded);
    }
    uri
}

fn is_within_alt_schedule(cfg: &SatorSettings) -> bool {
    if !cfg.alt_schedule_enabled {
        return false;
    }
    let secs = SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .unwrap_or_default()
        .as_secs();
    let hour = ((secs / 3600) % 24) as u8;
    let from = cfg.alt_schedule_from_hour;
    let to = cfg.alt_schedule_to_hour;
    if from <= to {
        hour >= from && hour < to
    } else {
        hour >= from || hour < to
    }
}

pub fn now_unix_ms() -> u64 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .unwrap_or_default()
        .as_millis() as u64
}

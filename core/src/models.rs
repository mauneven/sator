use serde::{Deserialize, Deserializer, Serialize};
use std::collections::HashMap;

fn de_null_default<'de, D, T>(deserializer: D) -> Result<T, D::Error>
where
    T: Default + Deserialize<'de>,
    D: Deserializer<'de>,
{
    Ok(Option::<T>::deserialize(deserializer)?.unwrap_or_default())
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct SatorSettings {
    #[serde(default = "default_lang")]
    pub language: String,
    #[serde(default = "default_save_path")]
    pub default_save_path: String,
    #[serde(default)]
    pub watch_folder: String,
    #[serde(default)]
    pub watch_folder_enabled: bool,
    #[serde(default)]
    pub start_paused: bool,
    #[serde(default = "default_true")]
    pub confirm_on_delete: bool,
    #[serde(default = "default_true")]
    pub close_to_tray: bool,
    #[serde(default)]
    pub start_minimized: bool,
    #[serde(default = "default_listen_port")]
    pub listen_port: u16,
    #[serde(default = "default_true")]
    pub enable_upnp: bool,
    #[serde(default = "default_true")]
    pub enable_dht: bool,
    #[serde(default = "default_true")]
    pub enable_lsd: bool,
    #[serde(default = "default_true")]
    pub enable_utp: bool,
    #[serde(default)]
    pub ipv4_only: bool,
    #[serde(default = "default_peer_limit")]
    pub max_peers_per_torrent: u32,
    #[serde(default)]
    pub global_down_limit_kib: u32,
    #[serde(default)]
    pub global_up_limit_kib: u32,
    #[serde(default = "default_alt_down")]
    pub alt_down_limit_kib: u32,
    #[serde(default = "default_alt_up")]
    pub alt_up_limit_kib: u32,
    #[serde(default)]
    pub alt_speed_enabled: bool,
    #[serde(default)]
    pub alt_schedule_enabled: bool,
    #[serde(default = "default_sched_from")]
    pub alt_schedule_from_hour: u8,
    #[serde(default = "default_sched_to")]
    pub alt_schedule_to_hour: u8,
    #[serde(default)]
    pub max_active_downloads: u32,
    #[serde(default)]
    pub max_active_uploads: u32,
    #[serde(default)]
    pub max_ratio: f64,
    #[serde(default)]
    pub max_seeding_minutes: u32,
    #[serde(default)]
    pub ratio_action_remove: bool,
    #[serde(default, deserialize_with = "de_null_default")]
    pub socks_proxy_url: String,
    #[serde(default, deserialize_with = "de_null_default")]
    pub blocklist_url: String,
    #[serde(default, deserialize_with = "de_null_default")]
    pub default_trackers: Vec<String>,
    #[serde(default = "default_rss_interval")]
    pub rss_refresh_minutes: u32,
    #[serde(default)]
    pub rss_auto_download: bool,
    #[serde(default = "default_true")]
    pub notify_on_complete: bool,
    #[serde(default = "default_true")]
    pub show_inspector: bool,
}

fn default_lang() -> String {
    "en".to_string()
}

pub fn default_save_path() -> String {
    if let Some(dirs) = directories::UserDirs::new() {
        if let Some(dl) = dirs.download_dir() {
            return dl.to_string_lossy().into_owned();
        }
        return dirs.home_dir().join("Downloads").to_string_lossy().into_owned();
    }
    "C:\\Downloads".to_string()
}

fn default_true() -> bool {
    true
}
fn default_listen_port() -> u16 {
    6881
}
fn default_peer_limit() -> u32 {
    128
}
fn default_alt_down() -> u32 {
    1024
}
fn default_alt_up() -> u32 {
    256
}
fn default_sched_from() -> u8 {
    8
}
fn default_sched_to() -> u8 {
    20
}
fn default_rss_interval() -> u32 {
    15
}

impl Default for SatorSettings {
    fn default() -> Self {
        Self {
            language: default_lang(),
            default_save_path: default_save_path(),
            watch_folder: String::new(),
            watch_folder_enabled: false,
            start_paused: false,
            confirm_on_delete: true,
            close_to_tray: true,
            start_minimized: false,
            listen_port: default_listen_port(),
            enable_upnp: true,
            enable_dht: true,
            enable_lsd: true,
            enable_utp: true,
            ipv4_only: false,
            max_peers_per_torrent: default_peer_limit(),
            global_down_limit_kib: 0,
            global_up_limit_kib: 0,
            alt_down_limit_kib: default_alt_down(),
            alt_up_limit_kib: default_alt_up(),
            alt_speed_enabled: false,
            alt_schedule_enabled: false,
            alt_schedule_from_hour: default_sched_from(),
            alt_schedule_to_hour: default_sched_to(),
            max_active_downloads: 0,
            max_active_uploads: 0,
            max_ratio: 0.0,
            max_seeding_minutes: 0,
            ratio_action_remove: false,
            socks_proxy_url: String::new(),
            blocklist_url: String::new(),
            default_trackers: Vec::new(),
            rss_refresh_minutes: default_rss_interval(),
            rss_auto_download: false,
            notify_on_complete: true,
            show_inspector: true,
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct CategoryDto {
    pub name: String,
    pub save_path: String,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
pub struct TorrentMetaExtra {
    pub category: String,
    pub tags: Vec<String>,
    pub added_unix_ms: u64,
    pub completed_unix_ms: Option<u64>,
    pub seeding_seconds: u64,
    pub queue_position: u32,
    pub force_started: bool,
    pub down_limit_kib: u32,
    pub up_limit_kib: u32,
    pub max_ratio_override: Option<f64>,
    pub custom_trackers: Vec<String>,
    #[serde(default)]
    pub removed_trackers: Vec<String>,
    #[serde(default)]
    pub custom_name: String,
    pub magnet_uri: String,
    pub comment: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct RssFeedDto {
    pub id: String,
    pub title: String,
    pub url: String,
    pub last_updated_unix_ms: u64,
    pub last_error: Option<String>,
    pub items: Vec<RssItemDto>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct RssItemDto {
    pub id: String,
    pub title: String,
    pub link: String,
    pub torrent_url: String,
    pub published: String,
    pub size_bytes: Option<u64>,
    pub downloaded: bool,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct RssRuleDto {
    pub id: String,
    pub name: String,
    pub enabled: bool,
    pub must_contain: String,
    pub must_not_contain: String,
    pub use_regex: bool,
    pub category: String,
    pub save_path: String,
    pub start_paused: bool,
    pub feed_ids: Vec<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
pub struct MetadataStoreData {
    pub categories: Vec<CategoryDto>,
    pub tags: Vec<String>,
    pub torrents: HashMap<String, TorrentMetaExtra>,
    pub rss_feeds: Vec<RssFeedDto>,
    pub rss_rules: Vec<RssRuleDto>,
    pub downloaded_rss_ids: Vec<String>,
    pub next_queue_pos: u32,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct TorrentItemDto {
    pub id: usize,
    pub info_hash: String,
    pub name: String,
    pub state: String,
    pub error: Option<String>,
    pub total_bytes: u64,
    pub progress_bytes: u64,
    pub uploaded_bytes: u64,
    pub progress_pct: f64,
    pub down_speed_bps: u64,
    pub up_speed_bps: u64,
    pub eta_secs: Option<u64>,
    pub ratio: f64,
    pub peers_connected: usize,
    pub peers_seen: usize,
    pub peers_connecting: usize,
    pub finished: bool,
    pub paused: bool,
    pub total_pieces: u32,
    pub save_path: String,
    pub category: String,
    pub tags: Vec<String>,
    pub added_unix_ms: u64,
    pub completed_unix_ms: Option<u64>,
    pub seeding_seconds: u64,
    pub queue_position: u32,
    pub force_started: bool,
    pub down_limit_kib: u32,
    pub up_limit_kib: u32,
    pub trackers: Vec<String>,
    pub magnet_uri: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct TorrentFileDto {
    pub index: usize,
    pub name: String,
    pub length: u64,
    pub progress_bytes: u64,
    pub progress_pct: f64,
    pub included: bool,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct PeerDto {
    pub address: String,
    pub client: String,
    pub protocol: String,
    pub state: String,
    pub downloaded_bytes: u64,
    pub uploaded_bytes: u64,
    pub fetched_pieces: u32,
    pub connection_attempts: u32,
    pub errors: u32,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct TrackerDto {
    pub url: String,
    pub status: String,
    pub tier: usize,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct TorrentDetailDto {
    pub id: usize,
    pub info_hash: String,
    pub name: String,
    pub save_path: String,
    pub total_pieces: u32,
    pub have_pieces: u32,
    pub piece_buckets: Vec<u8>,
    pub files: Vec<TorrentFileDto>,
    pub peers: Vec<PeerDto>,
    pub trackers: Vec<TrackerDto>,
    pub magnet_uri: String,
    pub comment: String,
    pub wasted_bytes: u64,
    pub avg_piece_ms: Option<u64>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct SpeedSampleDto {
    pub timestamp_unix_ms: u64,
    pub down_bps: u64,
    pub up_bps: u64,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct SessionStatsDto {
    pub down_speed_bps: u64,
    pub up_speed_bps: u64,
    pub total_downloaded_bytes: u64,
    pub total_uploaded_bytes: u64,
    pub dht_nodes: usize,
    pub dht_enabled: bool,
    pub listen_port: u16,
    pub peers_live_tcp: usize,
    pub peers_live_utp: usize,
    pub peers_connecting: usize,
    pub uptime_secs: u64,
    pub free_disk_bytes: u64,
    pub alt_speed_active: bool,
    pub effective_down_limit_kib: u32,
    pub effective_up_limit_kib: u32,
    pub active_torrents: usize,
    pub total_torrents: usize,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct LogEntryDto {
    pub timestamp_unix_ms: u64,
    pub level: String,
    pub message: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct EngineSnapshotDto {
    pub timestamp_unix_ms: u64,
    pub session: SessionStatsDto,
    pub torrents: Vec<TorrentItemDto>,
    pub categories: Vec<CategoryDto>,
    pub tags: Vec<String>,
    pub speed_history: Vec<SpeedSampleDto>,
    pub newly_completed: Vec<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct AddTorrentRequest {
    pub source: String,
    #[serde(default)]
    pub is_file_path: bool,
    #[serde(default)]
    pub save_path: Option<String>,
    #[serde(default, deserialize_with = "de_null_default")]
    pub category: String,
    #[serde(default, deserialize_with = "de_null_default")]
    pub tags: Vec<String>,
    #[serde(default)]
    pub paused: bool,
    #[serde(default)]
    pub only_files: Option<Vec<usize>>,
    #[serde(default, deserialize_with = "de_null_default")]
    pub trackers: Vec<String>,
    #[serde(default)]
    pub down_limit_kib: u32,
    #[serde(default)]
    pub up_limit_kib: u32,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct PreviewFileDto {
    pub index: usize,
    pub name: String,
    pub length: u64,
    pub included: bool,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct PreviewTorrentDto {
    pub info_hash: String,
    pub name: String,
    pub total_bytes: u64,
    pub total_pieces: u32,
    pub files: Vec<PreviewFileDto>,
    pub default_save_path: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct CreateTorrentRequest {
    pub source_path: String,
    pub output_torrent_path: String,
    #[serde(default)]
    pub name: Option<String>,
    #[serde(default, deserialize_with = "de_null_default")]
    pub trackers: Vec<String>,
    #[serde(default)]
    pub piece_length: Option<u32>,
    #[serde(default)]
    pub start_seeding: bool,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct CreateTorrentResponseDto {
    pub info_hash: String,
    pub output_torrent_path: String,
    pub magnet_uri: String,
    pub total_bytes: u64,
    pub piece_length: u32,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct TorrentLimitsRequest {
    pub id: usize,
    pub down_limit_kib: u32,
    pub up_limit_kib: u32,
    pub max_ratio_override: Option<f64>,
}

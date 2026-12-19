mod disk;
mod engine;
pub mod models;
pub mod rss;
pub mod settings;

use engine::SatorEngine;
use models::{
    AddTorrentRequest, CategoryDto, CreateTorrentRequest, RssFeedDto, RssRuleDto, SatorSettings,
    TorrentLimitsRequest,
};
use parking_lot::Mutex;
use serde::Serialize;
use std::ffi::{CStr, CString};
use std::os::raw::c_char;
use std::sync::{Arc, OnceLock};

static ENGINE: OnceLock<Mutex<Option<Arc<SatorEngine>>>> = OnceLock::new();

#[derive(Serialize)]
struct FfiEnvelope<T: Serialize> {
    ok: bool,
    data: Option<T>,
    error: Option<String>,
}

fn ok_json<T: Serialize>(data: T) -> *mut c_char {
    let env = FfiEnvelope {
        ok: true,
        data: Some(data),
        error: None,
    };
    serialize_envelope(&env)
}

fn err_json(msg: impl Into<String>) -> *mut c_char {
    let env: FfiEnvelope<()> = FfiEnvelope {
        ok: false,
        data: None,
        error: Some(msg.into()),
    };
    serialize_envelope(&env)
}

fn serialize_envelope<T: Serialize>(env: &FfiEnvelope<T>) -> *mut c_char {
    // Serialize directly into a single UTF-8 buffer with trailing NUL to avoid an extra String->CString copy.
    let mut buf = Vec::with_capacity(512);
    if serde_json::to_writer(&mut buf, env).is_ok() {
        buf.push(0);
        if let Ok(cs) = CString::from_vec_with_nul(buf) {
            return cs.into_raw();
        }
    }
    CString::new("{\"ok\":false,\"error\":\"serialize\"}")
        .expect("static valid")
        .into_raw()
}

fn read_c_str(ptr: *const c_char) -> Result<String, String> {
    if ptr.is_null() {
        return Err("null string pointer".to_string());
    }
    unsafe { CStr::from_ptr(ptr) }
        .to_str()
        .map(|s| s.to_owned())
        .map_err(|e| format!("invalid utf-8: {e}"))
}

fn get_or_init_engine() -> Result<Arc<SatorEngine>, String> {
    let slot = ENGINE.get_or_init(|| Mutex::new(None));
    let mut guard = slot.lock();
    if let Some(eng) = guard.as_ref() {
        return Ok(eng.clone());
    }
    let eng = SatorEngine::new().map_err(|e| format!("{e:#}"))?;
    *guard = Some(eng.clone());
    Ok(eng)
}

#[no_mangle]
pub extern "C" fn sator_free_string(ptr: *mut c_char) {
    if !ptr.is_null() {
        unsafe {
            let _ = CString::from_raw(ptr);
        }
    }
}

#[no_mangle]
pub extern "C" fn sator_init() -> *mut c_char {
    match get_or_init_engine() {
        Ok(_) => ok_json(true),
        Err(e) => err_json(e),
    }
}

#[no_mangle]
pub extern "C" fn sator_shutdown() {
    if let Some(slot) = ENGINE.get() {
        if let Some(eng) = slot.lock().take() {
            eng.shutdown();
        }
    }
}

#[no_mangle]
pub extern "C" fn sator_get_snapshot() -> *mut c_char {
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.get_snapshot() {
        Ok(snap) => ok_json(snap),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_get_torrent_detail(id: usize) -> *mut c_char {
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.get_torrent_detail(id) {
        Ok(detail) => ok_json(detail),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_preview_torrent(source: *const c_char, is_file_path: bool) -> *mut c_char {
    let src = match read_c_str(source) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.preview_torrent(&src, is_file_path) {
        Ok(p) => ok_json(p),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_add_torrent(json_ptr: *const c_char) -> *mut c_char {
    let json = match read_c_str(json_ptr) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let req: AddTorrentRequest = match serde_json::from_str(&json) {
        Ok(r) => r,
        Err(e) => return err_json(format!("invalid request: {e}")),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.add_torrent(req) {
        Ok(item) => ok_json(item),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_pause_torrent(id: usize) -> *mut c_char {
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.pause_torrent(id) {
        Ok(()) => ok_json(true),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_resume_torrent(id: usize, force: bool) -> *mut c_char {
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.resume_torrent(id, force) {
        Ok(()) => ok_json(true),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_pause_all() -> *mut c_char {
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.pause_all() {
        Ok(()) => ok_json(true),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_resume_all() -> *mut c_char {
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.resume_all() {
        Ok(()) => ok_json(true),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_delete_torrent(id: usize, delete_files: bool) -> *mut c_char {
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.delete_torrent(id, delete_files) {
        Ok(()) => ok_json(true),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_update_only_files(id: usize, indices_json: *const c_char) -> *mut c_char {
    let json = match read_c_str(indices_json) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let indices: Vec<usize> = match serde_json::from_str(&json) {
        Ok(v) => v,
        Err(e) => return err_json(format!("invalid file indices: {e}")),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.update_only_files(id, indices) {
        Ok(()) => ok_json(true),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_set_torrent_limits(json_ptr: *const c_char) -> *mut c_char {
    let json = match read_c_str(json_ptr) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let req: TorrentLimitsRequest = match serde_json::from_str(&json) {
        Ok(r) => r,
        Err(e) => return err_json(format!("invalid limits request: {e}")),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.set_torrent_limits(req) {
        Ok(()) => ok_json(true),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_set_torrent_category(id: usize, cat_ptr: *const c_char) -> *mut c_char {
    let cat = match read_c_str(cat_ptr) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.set_torrent_category(id, &cat) {
        Ok(()) => ok_json(true),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_set_torrent_tags(id: usize, tags_json: *const c_char) -> *mut c_char {
    let json = match read_c_str(tags_json) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let tags: Vec<String> = match serde_json::from_str(&json) {
        Ok(v) => v,
        Err(e) => return err_json(format!("invalid tags json: {e}")),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.set_torrent_tags(id, tags) {
        Ok(()) => ok_json(true),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_upsert_category(json_ptr: *const c_char) -> *mut c_char {
    let json = match read_c_str(json_ptr) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let cat: CategoryDto = match serde_json::from_str(&json) {
        Ok(c) => c,
        Err(e) => return err_json(format!("invalid category: {e}")),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    ok_json(eng.upsert_category(cat))
}

#[no_mangle]
pub extern "C" fn sator_remove_category(name_ptr: *const c_char) -> *mut c_char {
    let name = match read_c_str(name_ptr) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    ok_json(eng.remove_category(&name))
}

#[no_mangle]
pub extern "C" fn sator_add_tag(tag_ptr: *const c_char) -> *mut c_char {
    let tag = match read_c_str(tag_ptr) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    ok_json(eng.add_tag(&tag))
}

#[no_mangle]
pub extern "C" fn sator_remove_tag(tag_ptr: *const c_char) -> *mut c_char {
    let tag = match read_c_str(tag_ptr) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    ok_json(eng.remove_tag(&tag))
}

#[no_mangle]
pub extern "C" fn sator_move_queue(id: usize, dir_ptr: *const c_char) -> *mut c_char {
    let dir = match read_c_str(dir_ptr) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.move_queue(id, &dir) {
        Ok(()) => ok_json(true),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_add_tracker(id: usize, url_ptr: *const c_char) -> *mut c_char {
    let url = match read_c_str(url_ptr) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.add_tracker(id, &url) {
        Ok(()) => ok_json(true),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_edit_tracker(
    id: usize,
    old_url_ptr: *const c_char,
    new_url_ptr: *const c_char,
) -> *mut c_char {
    let old_url = match read_c_str(old_url_ptr) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let new_url = match read_c_str(new_url_ptr) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.edit_tracker(id, &old_url, &new_url) {
        Ok(()) => ok_json(true),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_remove_tracker(id: usize, url_ptr: *const c_char) -> *mut c_char {
    let url = match read_c_str(url_ptr) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.remove_tracker(id, &url) {
        Ok(()) => ok_json(true),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_apply_default_trackers() -> *mut c_char {
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.apply_default_trackers_to_all() {
        Ok(n) => ok_json(n),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_rename_torrent(id: usize, name_ptr: *const c_char) -> *mut c_char {
    let name = match read_c_str(name_ptr) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.rename_torrent(id, &name) {
        Ok(()) => ok_json(true),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_create_torrent(json_ptr: *const c_char) -> *mut c_char {
    let json = match read_c_str(json_ptr) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let req: CreateTorrentRequest = match serde_json::from_str(&json) {
        Ok(r) => r,
        Err(e) => return err_json(format!("invalid create torrent request: {e}")),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.create_torrent_file(req) {
        Ok(resp) => ok_json(resp),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_get_settings() -> *mut c_char {
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    ok_json(eng.get_settings())
}

#[no_mangle]
pub extern "C" fn sator_set_settings(json_ptr: *const c_char) -> *mut c_char {
    let json = match read_c_str(json_ptr) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let cfg: SatorSettings = match serde_json::from_str(&json) {
        Ok(c) => c,
        Err(e) => return err_json(format!("invalid settings json: {e}")),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    ok_json(eng.update_settings(cfg))
}

#[no_mangle]
pub extern "C" fn sator_toggle_alt_speed() -> *mut c_char {
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    ok_json(eng.toggle_alt_speed())
}

#[derive(Serialize)]
struct RssStatePayload {
    feeds: Vec<RssFeedDto>,
    rules: Vec<RssRuleDto>,
}

#[no_mangle]
pub extern "C" fn sator_get_rss_state() -> *mut c_char {
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    let (feeds, rules) = eng.get_rss_state();
    ok_json(RssStatePayload { feeds, rules })
}

#[no_mangle]
pub extern "C" fn sator_add_rss_feed(url_ptr: *const c_char) -> *mut c_char {
    let url = match read_c_str(url_ptr) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    match eng.add_rss_feed(&url) {
        Ok(f) => ok_json(f),
        Err(e) => err_json(format!("{e:#}")),
    }
}

#[no_mangle]
pub extern "C" fn sator_remove_rss_feed(id_ptr: *const c_char) -> *mut c_char {
    let id = match read_c_str(id_ptr) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    eng.remove_rss_feed(&id);
    ok_json(true)
}

#[no_mangle]
pub extern "C" fn sator_refresh_all_rss() -> *mut c_char {
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    ok_json(eng.refresh_all_rss_feeds())
}

#[no_mangle]
pub extern "C" fn sator_upsert_rss_rule(json_ptr: *const c_char) -> *mut c_char {
    let json = match read_c_str(json_ptr) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let rule: RssRuleDto = match serde_json::from_str(&json) {
        Ok(r) => r,
        Err(e) => return err_json(format!("invalid rss rule: {e}")),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    ok_json(eng.upsert_rss_rule(rule))
}

#[no_mangle]
pub extern "C" fn sator_remove_rss_rule(id_ptr: *const c_char) -> *mut c_char {
    let id = match read_c_str(id_ptr) {
        Ok(s) => s,
        Err(e) => return err_json(e),
    };
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    ok_json(eng.remove_rss_rule(&id))
}

#[no_mangle]
pub extern "C" fn sator_get_logs() -> *mut c_char {
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    ok_json(eng.get_logs())
}

#[no_mangle]
pub extern "C" fn sator_clear_logs() -> *mut c_char {
    let eng = match get_or_init_engine() {
        Ok(e) => e,
        Err(e) => return err_json(e),
    };
    eng.clear_logs();
    ok_json(true)
}

#[cfg(test)]
mod tests {
    use super::engine::{
        build_magnet_uri, kib_to_nonzero_bps, normalize_torrent_source, CompletionTracker,
    };
    use super::models::{AddTorrentRequest, CreateTorrentRequest, RssRuleDto, SatorSettings};
    use super::rss::{parse_rss_xml, rule_matches};
    use super::settings::normalize_settings;

    #[test]
    fn test_null_json_fields_deserialize_cleanly() {
        let json = r#"{
            "source": "magnet:?xt=urn:btih:DD8255ECDC7CA55FB0BBF81323D87062DB1F6D1C&dn=Big+Buck+Bunny",
            "is_file_path": false,
            "save_path": "C:\\Downloads",
            "category": "",
            "tags": null,
            "paused": false,
            "only_files": null,
            "trackers": null,
            "down_limit_kib": 0,
            "up_limit_kib": 0
        }"#;
        let req: AddTorrentRequest = serde_json::from_str(json).expect("must accept null lists");
        assert!(req.tags.is_empty());
        assert!(req.trackers.is_empty());

        let create_json = r#"{
            "source_path": "C:\\foo.bin",
            "output_torrent_path": "C:\\foo.torrent",
            "name": null,
            "trackers": null,
            "piece_length": null,
            "start_seeding": false
        }"#;
        let creq: CreateTorrentRequest =
            serde_json::from_str(create_json).expect("must accept null trackers");
        assert!(creq.trackers.is_empty());
    }

    #[test]
    fn test_tpb_style_magnet_normalization_and_parse() {
        let raw = "  \"magnet:?xt=urn:btih:DD8255ECDC7CA55FB0BBF81323D87062DB1F6D1C&amp;dn=Big+Buck+Bunny&amp;tr=udp%3A%2F%2Ftracker.opentrackr.org%3A1337&amp;tr=wss%3A%2F%2Ftracker.openwebtorrent.com\"  ";
        let norm = normalize_torrent_source(raw, false);
        let parsed = librqbit::Magnet::parse(&norm).expect("TPB magnet must parse");
        assert_eq!(
            parsed.as_id20().expect("v1 infohash").as_string(),
            "dd8255ecdc7ca55fb0bbf81323d87062db1f6d1c"
        );
        assert_eq!(parsed.name.as_deref(), Some("Big Buck Bunny"));
        assert_eq!(parsed.trackers.len(), 2);
    }

    #[test]
    fn test_kib_to_bps_conversion() {
        assert!(kib_to_nonzero_bps(0).is_none());
        assert_eq!(kib_to_nonzero_bps(100).unwrap().get(), 102_400);
    }

    #[test]
    fn test_build_magnet_uri() {
        let uri = build_magnet_uri(
            "0123456789abcdef0123456789abcdef01234567",
            "Ubuntu 24.04 LTS",
            &["udp://tracker.example.org:6969/announce".to_string()],
        );
        assert!(uri.starts_with("magnet:?xt=urn:btih:0123456789abcdef0123456789abcdef01234567"));
        assert!(uri.contains("&dn=Ubuntu+24.04+LTS"));
        assert!(uri.contains("&tr=udp%3A%2F%2Ftracker.example.org%3A6969%2Fannounce"));
    }

    #[test]
    fn test_parse_rss_xml_and_rules() {
        let xml = r#"<?xml version="1.0"?>
        <rss version="2.0"><channel>
          <title>Linux ISOs</title>
          <item>
            <title><![CDATA[Ubuntu 24.04 Desktop amd64]]></title>
            <guid>ubuntu-2404</guid>
            <enclosure url="https://example.org/ubuntu.torrent" length="4294967296" type="application/x-bittorrent" />
            <pubDate>Mon, 01 Jan 2026 00:00:00 GMT</pubDate>
          </item>
          <item>
            <title>Debian 12 Netinst</title>
            <link>magnet:?xt=urn:btih:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa</link>
          </item>
        </channel></rss>"#;

        let (title, items) = parse_rss_xml(xml);
        assert_eq!(title, "Linux ISOs");
        assert_eq!(items.len(), 2);
        assert_eq!(items[0].torrent_url, "https://example.org/ubuntu.torrent");
        assert_eq!(items[0].size_bytes, Some(4_294_967_296));
        assert!(items[1].torrent_url.starts_with("magnet:?xt=urn:btih:"));

        let rule = RssRuleDto {
            id: "r1".into(),
            name: "Ubuntu".into(),
            enabled: true,
            must_contain: "ubuntu amd64".into(),
            must_not_contain: "beta".into(),
            use_regex: false,
            category: "Linux".into(),
            save_path: String::new(),
            start_paused: false,
            feed_ids: vec![],
        };
        assert!(rule_matches(&rule, "f1", &items[0].title));
        assert!(!rule_matches(&rule, "f1", &items[1].title));
    }

    #[test]
    fn test_settings_normalization() {
        let mut s = SatorSettings {
            max_peers_per_torrent: 0,
            rss_refresh_minutes: 0,
            max_ratio: -3.5,
            alt_schedule_from_hour: 99,
            ..Default::default()
        };
        normalize_settings(&mut s);
        assert_eq!(s.max_peers_per_torrent, 128);
        assert_eq!(s.rss_refresh_minutes, 15);
        assert_eq!(s.max_ratio, 0.0);
        assert_eq!(s.alt_schedule_from_hour, 23);
    }

    #[test]
    fn test_completion_tracker_never_renotifies_startup_completed_or_hash_checked_torrents() {
        let mut tracker = CompletionTracker::default();

        // 1. Persisted completed torrent seeded from metadata.json (completed_unix_ms = Some)
        tracker.seed_known_finished("hash_persisted");
        assert!(!tracker.observe("hash_persisted", true, false, true, 0));
        assert!(!tracker.observe("hash_persisted", false, true, true, 0));

        // 2. Previously completed torrent WITHOUT completed_unix_ms that goes Initializing -> Live(finished=true)
        assert!(!tracker.observe("hash_checked_only", true, false, false, 0));
        assert!(!tracker.observe("hash_checked_only", false, true, false, 0));
        // Subsequent ticks also never notify
        assert!(!tracker.observe("hash_checked_only", false, true, true, 0));

        // 3. Previously incomplete torrent that finishes hash check at <100%, then downloads to 100%
        assert!(!tracker.observe("hash_resumed_dl", true, false, false, 0));
        assert!(!tracker.observe("hash_resumed_dl", false, false, false, 1024));
        assert!(tracker.observe("hash_resumed_dl", false, true, false, 65_536));
        // Must NEVER fire a second notification
        assert!(!tracker.observe("hash_resumed_dl", false, true, true, 65_536));

        // 4. Tiny new torrent that finishes downloading faster than 1 tick (downloaded_in_session_bytes > 0)
        assert!(tracker.observe("hash_fast_tiny", false, true, false, 16_384));
        assert!(!tracker.observe("hash_fast_tiny", false, true, true, 16_384));

        // 5. After deletion, re-downloading the same hash notifies once again
        tracker.forget("hash_resumed_dl");
        assert!(!tracker.observe("hash_resumed_dl", false, false, false, 0));
        assert!(tracker.observe("hash_resumed_dl", false, true, false, 4096));
    }
}

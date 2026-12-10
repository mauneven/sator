use crate::models::{MetadataStoreData, SatorSettings};
use std::fs;
use std::path::PathBuf;

pub fn app_data_dir() -> PathBuf {
    if let Ok(local) = std::env::var("LOCALAPPDATA") {
        if !local.trim().is_empty() {
            return PathBuf::from(local).join("Sator");
        }
    }
    if let Some(proj) = directories::ProjectDirs::from("", "", "Sator") {
        return proj.data_local_dir().to_path_buf();
    }
    PathBuf::from(".sator")
}

pub fn session_persistence_dir() -> PathBuf {
    app_data_dir().join("session")
}

pub fn settings_path() -> PathBuf {
    app_data_dir().join("settings.json")
}

pub fn metadata_path() -> PathBuf {
    app_data_dir().join("metadata.json")
}

pub fn load_settings() -> SatorSettings {
    let path = settings_path();
    let Ok(text) = fs::read_to_string(&path) else {
        return SatorSettings::default();
    };
    let mut cfg = serde_json::from_str::<SatorSettings>(&text).unwrap_or_default();
    normalize_settings(&mut cfg);
    cfg
}

pub fn save_settings(cfg: &SatorSettings) {
    let path = settings_path();
    if let Some(parent) = path.parent() {
        let _ = fs::create_dir_all(parent);
    }
    if let Ok(json) = serde_json::to_string_pretty(cfg) {
        let _ = fs::write(path, json);
    }
}

pub fn normalize_settings(cfg: &mut SatorSettings) {
    if cfg.default_save_path.trim().is_empty() {
        cfg.default_save_path = crate::models::default_save_path();
    }
    if cfg.max_peers_per_torrent == 0 {
        cfg.max_peers_per_torrent = 128;
    }
    cfg.max_peers_per_torrent = cfg.max_peers_per_torrent.clamp(8, 2000);
    cfg.alt_schedule_from_hour = cfg.alt_schedule_from_hour.min(23);
    cfg.alt_schedule_to_hour = cfg.alt_schedule_to_hour.min(23);
    if cfg.rss_refresh_minutes == 0 {
        cfg.rss_refresh_minutes = 15;
    }
    cfg.rss_refresh_minutes = cfg.rss_refresh_minutes.clamp(1, 1440);
    if !cfg.max_ratio.is_finite() || cfg.max_ratio < 0.0 {
        cfg.max_ratio = 0.0;
    }
}

pub fn load_metadata() -> MetadataStoreData {
    let path = metadata_path();
    let Ok(text) = fs::read_to_string(&path) else {
        return MetadataStoreData::default();
    };
    serde_json::from_str::<MetadataStoreData>(&text).unwrap_or_default()
}

pub fn save_metadata(data: &MetadataStoreData) {
    let path = metadata_path();
    if let Some(parent) = path.parent() {
        let _ = fs::create_dir_all(parent);
    }
    if let Ok(json) = serde_json::to_string_pretty(data) {
        let _ = fs::write(path, json);
    }
}

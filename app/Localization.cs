using System.Globalization;
using System.Runtime.CompilerServices;

namespace Sator;

public sealed record LanguageOption(string Code, string NativeName, bool IsRtl = false);

public static class L10n
{
    public static IReadOnlyList<LanguageOption> SupportedLanguages { get; } = new[]
    {
        new LanguageOption("en", "English"),
        new LanguageOption("es", "Español"),
        new LanguageOption("pt", "Português"),
        new LanguageOption("zh-CN", "中文 (简体)"),
        new LanguageOption("zh-TW", "中文 (繁體)"),
        new LanguageOption("fr", "Français"),
        new LanguageOption("de", "Deutsch"),
        new LanguageOption("it", "Italiano"),
        new LanguageOption("ja", "日本語"),
        new LanguageOption("ko", "한국어"),
        new LanguageOption("ru", "Русский"),
        new LanguageOption("ar", "العربية", IsRtl: true),
        new LanguageOption("hi", "हिन्दी"),
        new LanguageOption("tr", "Türkçe"),
        new LanguageOption("pl", "Polski"),
        new LanguageOption("nl", "Nederlands"),
        new LanguageOption("id", "Bahasa Indonesia"),
        new LanguageOption("vi", "Tiếng Việt"),
        new LanguageOption("th", "ไทย"),
        new LanguageOption("uk", "Українська"),
    };

    private static string _lang = "en";
    private static Dictionary<string, string>? _enCache;
    private static string? _activeOverridesLang;
    private static Dictionary<string, string>? _activeOverrides;

    public static string Lang
    {
        get => _lang;
        set
        {
            var next = NormalizeLanguage(value);
            if (_lang == next) return;
            _lang = next;
            if (_lang == "en")
            {
                _activeOverridesLang = null;
                _activeOverrides = null;
            }
        }
    }

    public static bool IsRtl(string? code = null)
    {
        var norm = NormalizeLanguage(code ?? _lang);
        for (int i = 0; i < SupportedLanguages.Count; i++)
            if (SupportedLanguages[i].Code == norm)
                return SupportedLanguages[i].IsRtl;
        return false;
    }

    public static string NormalizeLanguage(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return "en";
        var c = code.Trim().Replace('_', '-');
        foreach (var opt in SupportedLanguages)
            if (string.Equals(opt.Code, c, StringComparison.OrdinalIgnoreCase))
                return opt.Code;

        var lower = c.ToLowerInvariant();
        if (lower.StartsWith("zh"))
        {
            if (lower.Contains("hant") || lower.Contains("-tw") || lower.Contains("-hk") || lower.Contains("-mo"))
                return "zh-TW";
            return "zh-CN";
        }
        var dash = lower.IndexOf('-');
        var primary = dash > 0 ? lower[..dash] : lower;
        foreach (var opt in SupportedLanguages)
            if (string.Equals(opt.Code, primary, StringComparison.OrdinalIgnoreCase))
                return opt.Code;
        return "en";
    }

    public static string DetectSystemLanguage() =>
        NormalizeLanguage(CultureInfo.CurrentUICulture.Name);

    public static IReadOnlyCollection<string> AllKeys => GetEnBase().Keys;

    public static bool HasLanguage(string code)
    {
        for (int i = 0; i < SupportedLanguages.Count; i++)
            if (string.Equals(SupportedLanguages[i].Code, code, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    public static IReadOnlyDictionary<string, string> GetTable(string code)
    {
        var norm = NormalizeLanguage(code);
        var en = GetEnBase();
        if (norm == "en")
            return en;
        var overrides = BuildOverridesFor(norm);
        if (overrides is null)
            return en;
        var merged = new Dictionary<string, string>(en, StringComparer.Ordinal);
        foreach (var kv in overrides)
            merged[kv.Key] = kv.Value;
        return merged;
    }

    public static string Get(string key)
    {
        var lang = _lang;
        if (lang != "en")
        {
            var overrides = GetActiveOverrides(lang);
            if (overrides is not null && overrides.TryGetValue(key, out var val))
                return val;
        }
        var en = GetEnBase();
        if (en.TryGetValue(key, out var enVal))
            return enVal;
        return key;
    }

    private static Dictionary<string, string> GetEnBase() => _enCache ??= BuildEn();

    private static Dictionary<string, string>? GetActiveOverrides(string lang)
    {
        if (_activeOverridesLang == lang)
            return _activeOverrides;
        var built = BuildOverridesFor(lang);
        _activeOverridesLang = lang;
        _activeOverrides = built;
        return built;
    }

    private static Dictionary<string, string>? BuildOverridesFor(string lang) => lang switch
    {
        "es" => BuildEs(),
        "pt" => BuildPt(),
        "zh-CN" => BuildZhCn(),
        "zh-TW" => BuildZhTw(),
        "fr" => BuildFr(),
        "de" => BuildDe(),
        "it" => BuildIt(),
        "ja" => BuildJa(),
        "ko" => BuildKo(),
        "ru" => BuildRu(),
        "ar" => BuildAr(),
        "hi" => BuildHi(),
        "tr" => BuildTr(),
        "pl" => BuildPl(),
        "nl" => BuildNl(),
        "id" => BuildId(),
        "vi" => BuildVi(),
        "th" => BuildTh(),
        "uk" => BuildUk(),
        _ => null
    };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildEn() => new(200, StringComparer.Ordinal)
    {
        ["side_status"] = "STATUS",
        ["side_categories"] = "CATEGORIES",
        ["side_tags"] = "TAGS",
        ["side_trackers"] = "TRACKERS",
        ["side_no_categories"] = "No categories",
        ["side_no_tags"] = "No tags",
        ["filter_all"] = "All",
        ["filter_downloading"] = "Downloading",
        ["filter_seeding"] = "Seeding",
        ["filter_completed"] = "Completed",
        ["filter_paused"] = "Paused",
        ["filter_active"] = "Active",
        ["filter_errored"] = "Errored",
        ["nav_rss"] = "RSS Reader",
        ["nav_speed"] = "Speed Graph",
        ["nav_log"] = "Execution Log",
        ["nav_settings"] = "Settings",
        ["btn_add_magnet"] = "Add Magnet",
        ["btn_open_torrent"] = "Open .torrent",
        ["btn_create"] = "Create",
        ["btn_toggle_inspector"] = "Toggle Details Pane (F4)",
        ["btn_add"] = "Add",
        ["btn_cancel"] = "Cancel",
        ["btn_remove"] = "Remove",
        ["btn_apply"] = "Apply",
        ["btn_browse"] = "Browse",
        ["btn_file"] = "File",
        ["btn_folder"] = "Folder",
        ["btn_download"] = "Download",
        ["btn_save"] = "Save Settings",
        ["btn_clear_log"] = "Clear Log",
        ["btn_add_tracker"] = "Add Tracker",
        ["btn_edit"] = "Edit",
        ["btn_copy"] = "Copy",
        ["btn_select_all"] = "Select All",
        ["btn_select_none"] = "Select None",
        ["btn_apply_selection"] = "Apply Selection",
        ["search_placeholder"] = "Filter transfers...",
        ["col_name"] = "Name",
        ["col_size"] = "Size",
        ["col_progress"] = "Progress",
        ["col_status"] = "Status",
        ["col_down"] = "Down",
        ["col_up"] = "Up",
        ["col_eta"] = "ETA",
        ["col_ratio"] = "Ratio",
        ["col_peers"] = "Peers",
        ["st_downloading"] = "Downloading",
        ["st_stalled_dl"] = "Stalled",
        ["st_seeding"] = "Seeding",
        ["st_completed"] = "Completed",
        ["st_paused"] = "Paused",
        ["st_checking"] = "Checking",
        ["st_metadata"] = "Metadata",
        ["st_error"] = "Error",
        ["empty_title"] = "No active transfers",
        ["empty_subtitle"] = "Drop a .torrent file here, paste a magnet link, or open a file to start downloading.",
        ["tab_general"] = "General",
        ["tab_trackers"] = "Trackers",
        ["tab_peers"] = "Peers",
        ["tab_content"] = "Content",
        ["tab_speed"] = "Speed",
        ["insp_empty"] = "Select a torrent to inspect pieces, files, peers, and trackers.",
        ["insp_no_trackers"] = "No trackers (using DHT / PEX).",
        ["insp_no_peers"] = "No connected peers yet.",
        ["gen_pieces"] = "Pieces",
        ["gen_downloaded"] = "Downloaded",
        ["gen_uploaded"] = "Uploaded",
        ["gen_down_speed"] = "Download Speed",
        ["gen_up_speed"] = "Upload Speed",
        ["gen_wasted"] = "Wasted",
        ["gen_save_path"] = "Save Path",
        ["gen_hash"] = "Info Hash",
        ["gen_added"] = "Added On",
        ["gen_seeding_time"] = "Seeding Time",
        ["gen_category"] = "Category",
        ["tr_working"] = "Working",
        ["tr_custom"] = "Custom",
        ["tr_idle"] = "Idle",
        ["ctx_resume"] = "Resume",
        ["ctx_force_start"] = "Force Start",
        ["ctx_pause"] = "Pause",
        ["ctx_queue"] = "Queue Priority",
        ["ctx_q_top"] = "Move to Top",
        ["ctx_q_up"] = "Move Up",
        ["ctx_q_down"] = "Move Down",
        ["ctx_q_bottom"] = "Move to Bottom",
        ["ctx_category"] = "Category",
        ["ctx_new_category"] = "New Category...",
        ["ctx_tags"] = "Tags",
        ["ctx_new_tag"] = "New Tag...",
        ["ctx_rename"] = "Rename...",
        ["ctx_edit_tags"] = "Edit Tags...",
        ["ctx_limits"] = "Speed & Ratio Limits...",
        ["ctx_open_folder"] = "Open Destination Folder",
        ["ctx_copy_magnet"] = "Copy Magnet Link",
        ["ctx_copy_hash"] = "Copy Info Hash",
        ["ctx_remove"] = "Remove",
        ["cat_none"] = "None",
        ["dlg_add_title"] = "Add Torrent",
        ["dlg_torrent_file"] = "Torrent File",
        ["dlg_magnet_or_url"] = "Magnet Link or .torrent URL",
        ["dlg_save_path"] = "Save Path",
        ["dlg_category"] = "Category",
        ["dlg_tags_placeholder"] = "Tags (comma-separated)",
        ["dlg_start_paused"] = "Start in paused state",
        ["dlg_down_limit"] = "Download limit (KiB/s, 0 = ∞)",
        ["dlg_up_limit"] = "Upload limit (KiB/s, 0 = ∞)",
        ["dlg_loading_metadata"] = "Inspecting torrent metadata...",
        ["dlg_files_count"] = "files",
        ["dlg_inspect_files"] = "Inspect Files",
        ["dlg_create_title"] = "Create Torrent",
        ["dlg_source_path"] = "File or Folder",
        ["dlg_source_placeholder"] = "Choose a file or directory to share",
        ["dlg_piece_size"] = "Piece Size",
        ["dlg_trackers_lines"] = "Tracker URLs (one per line)",
        ["dlg_start_seeding"] = "Start seeding immediately",
        ["dlg_create_done_title"] = "Torrent Created",
        ["dlg_magnet_copied"] = "Magnet link copied to clipboard.",
        ["dlg_remove_title"] = "Remove Torrent",
        ["dlg_remove_confirm"] = "Remove transfer",
        ["dlg_delete_files_disk"] = "Also permanently delete files on disk",
        ["dlg_speed_limits_title"] = "Global Speed Limits",
        ["dlg_new_category"] = "New Category",
        ["dlg_category_name"] = "Category name",
        ["dlg_new_tag"] = "New Tag",
        ["dlg_tag_name"] = "Tag name",
        ["dlg_edit_tracker"] = "Edit Tracker",
        ["dlg_error_title"] = "Error",
        ["status_dht"] = "DHT",
        ["status_off"] = "Off",
        ["status_port"] = "Port",
        ["status_free"] = "Free",
        ["status_alt"] = "Alt",
        ["status_alt_on"] = "Alt On",
        ["tray_open"] = "Open Sator",
        ["tray_resume_all"] = "Resume All",
        ["tray_pause_all"] = "Pause All",
        ["tray_alt_speed"] = "Alternative Speed Limits",
        ["tray_exit"] = "Exit Sator",
        ["notif_complete_title"] = "Download Completed",
        ["rss_title"] = "RSS Reader & Auto-Downloader",
        ["rss_subtitle"] = "Subscribe to torrent RSS/Atom feeds and automate downloads with filter rules.",
        ["rss_add_feed"] = "Add Feed",
        ["rss_refresh_all"] = "Refresh All",
        ["rss_add_rule"] = "Add Rule",
        ["rss_feeds"] = "Feeds",
        ["rss_rules"] = "Auto-Download Rules",
        ["rss_no_feeds"] = "No RSS feeds added yet.",
        ["rss_no_rules"] = "No auto-download rules configured.",
        ["rss_no_articles"] = "Select a feed or click Refresh All to view items.",
        ["rss_rule_name"] = "Rule name",
        ["rss_rule_must"] = "Must contain (words or regex)",
        ["rss_rule_must_not"] = "Must not contain",
        ["rss_rule_regex"] = "Use Regular Expression (Regex)",
        ["speed_title"] = "Live Bandwidth & Session Telemetry",
        ["speed_subtitle"] = "Real-time Rust engine throughput, DHT health, and peer transport breakdown.",
        ["speed_session"] = "Session",
        ["speed_peers"] = "Connected Peers",
        ["speed_dht_uptime"] = "DHT & Uptime",
        ["speed_nodes"] = "nodes",
        ["speed_graph_empty"] = "Waiting for live speed samples...",
        ["log_subtitle"] = "Live events from the native Rust BitTorrent session.",
        ["set_subtitle"] = "Configure downloads, BitTorrent protocol, speed limits, Windows integration, and appearance.",
        ["set_downloads_hdr"] = "Downloads & Seeding",
        ["set_save_path"] = "Default Save Path",
        ["set_watch_folder"] = "Watch Folder (.torrent)",
        ["set_watch_enabled"] = "Automatically import from watch folder",
        ["set_start_paused"] = "Add new torrents in paused state",
        ["set_max_ratio"] = "Stop seeding at share ratio (0 = unlimited)",
        ["set_max_seed_mins"] = "Stop seeding after minutes (0 = unlimited)",
        ["set_speed_hdr"] = "Speed Limits & Scheduler",
        ["set_global_down"] = "Global download limit (KiB/s, 0 = ∞)",
        ["set_global_up"] = "Global upload limit (KiB/s, 0 = ∞)",
        ["set_alt_down"] = "Alternative download limit (KiB/s)",
        ["set_alt_up"] = "Alternative upload limit (KiB/s)",
        ["set_alt_sched"] = "Schedule alternative limits automatically (UTC hours)",
        ["set_conn_hdr"] = "Connection & BitTorrent Protocol",
        ["set_port"] = "Listening port (TCP & uTP, restart applies)",
        ["set_max_peers"] = "Max peers per torrent",
        ["set_upnp"] = "UPnP / NAT-PMP automatic port forwarding",
        ["set_dht"] = "Enable DHT (decentralized peer discovery)",
        ["set_utp"] = "Enable uTP (Micro Transport Protocol)",
        ["set_lsd"] = "Enable Local Service Discovery (LSD)",
        ["set_proxy"] = "SOCKS5 Proxy URL",
        ["set_blocklist"] = "IP Blocklist URL",
        ["set_rss_auto"] = "Enable RSS background auto-downloading",
        ["set_trackers_hdr"] = "Trackers",
        ["set_trackers_desc"] = "Default trackers automatically appended to every new torrent or magnet link (one URL per line).",
        ["set_load_public_trackers"] = "Add Recommended Public Trackers",
        ["set_apply_trackers_all"] = "Apply to Existing Torrents",
        ["set_trackers_applied"] = "Trackers applied",
        ["set_behavior_hdr"] = "Windows Integration & Language",
        ["set_language"] = "Language",
        ["set_startup"] = "Launch Sator on Windows sign-in",
        ["set_close_tray"] = "Minimize to System Tray on close",
        ["set_confirm_del"] = "Confirm before removing torrents",
        ["set_notify"] = "Notify when a download completes",
        ["set_assoc_btn"] = "Associate .torrent & magnet: links",
        ["set_assoc_ok"] = "Successfully registered Sator for .torrent files and magnet: links.",
        ["set_assoc_fail"] = "Could not register protocol associations.",
        ["set_saved"] = "Settings saved",
        ["pers_title"] = "Appearance & Personalization",
        ["pers_supporter_badge"] = "Sator Supporter — Visual Personalization",
        ["pers_supporter_desc"] = "Every BitTorrent feature in Sator is 100% free and open-source forever. Optional cosmetic themes, OLED mode, backdrop materials, accent palettes, and progress styles support independent development.",
        ["pers_unlocked_status"] = "Sator Supporter active — thank you for supporting open-source development!",
        ["pers_unlock_btn"] = "Support Sator & Unlock Personalization",
        ["pers_store_notice"] = "Install Sator from the Microsoft Store to unlock Sator Supporter personalization.",
        ["pers_theme_mode"] = "Theme Mode",
        ["pers_theme_default"] = "Windows System",
        ["pers_theme_oled"] = "Pure OLED Black",
        ["pers_backdrop"] = "Window Backdrop",
        ["pers_backdrop_mica"] = "Mica",
        ["pers_backdrop_mica_alt"] = "Mica Alt",
        ["pers_backdrop_acrylic"] = "Acrylic",
        ["pers_backdrop_solid"] = "Solid Surface",
        ["pers_accent"] = "Accent Color",
        ["pers_accent_system"] = "Fluent Sky",
        ["pers_accent_azure"] = "Azure",
        ["pers_accent_emerald"] = "Emerald",
        ["pers_accent_amber"] = "Amber",
        ["pers_accent_coral"] = "Coral",
        ["pers_accent_violet"] = "Violet",
        ["pers_accent_monochrome"] = "Monochrome",
        ["pers_prog_style"] = "Progress Bar Style",
        ["pers_prog_fluent"] = "Fluent Standard",
        ["pers_prog_glow"] = "Gradient Glow",
        ["pers_prog_minimal"] = "Minimal Flat",
        ["pers_prog_segmented"] = "Crisp Block",
        ["pers_chart_palette"] = "Speed Graph Palette",
        ["pers_palette_fluent"] = "Fluent",
        ["pers_palette_thermal"] = "Thermal",
        ["pers_palette_neon"] = "Neon",
        ["pers_palette_mono"] = "Monochrome",
        ["pers_density"] = "Transfer Row Density",
        ["pers_density_compact"] = "Compact",
        ["pers_density_comfortable"] = "Comfortable",
        ["pers_status_badges"] = "Colored status badges",
    };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildEs() => new(StringComparer.Ordinal)
        {
            ["side_status"] = "ESTADO",
            ["side_categories"] = "CATEGORÍAS",
            ["side_tags"] = "ETIQUETAS",
            ["side_trackers"] = "RASTREADORES",
            ["side_no_categories"] = "Sin categorías",
            ["side_no_tags"] = "Sin etiquetas",
            ["filter_all"] = "Todos",
            ["filter_downloading"] = "Descargando",
            ["filter_seeding"] = "Sembrando",
            ["filter_completed"] = "Completados",
            ["filter_paused"] = "Pausados",
            ["filter_active"] = "Activos",
            ["filter_errored"] = "Con error",
            ["nav_rss"] = "Lector RSS",
            ["nav_speed"] = "Gráfico de velocidad",
            ["nav_log"] = "Registro de ejecución",
            ["nav_settings"] = "Configuración",
            ["btn_add_magnet"] = "Añadir Magnet",
            ["btn_open_torrent"] = "Abrir .torrent",
            ["btn_create"] = "Crear",
            ["btn_toggle_inspector"] = "Mostrar/ocultar detalles (F4)",
            ["btn_add"] = "Añadir",
            ["btn_cancel"] = "Cancelar",
            ["btn_remove"] = "Eliminar",
            ["btn_apply"] = "Aplicar",
            ["btn_browse"] = "Examinar",
            ["btn_file"] = "Archivo",
            ["btn_folder"] = "Carpeta",
            ["btn_download"] = "Descargar",
            ["btn_save"] = "Guardar cambios",
            ["btn_clear_log"] = "Limpiar registro",
            ["btn_add_tracker"] = "Añadir tracker",
            ["btn_edit"] = "Editar",
            ["btn_copy"] = "Copiar",
            ["btn_select_all"] = "Seleccionar todo",
            ["btn_select_none"] = "Deseleccionar",
            ["btn_apply_selection"] = "Aplicar selección",
            ["search_placeholder"] = "Filtrar transferencias...",
            ["col_name"] = "Nombre",
            ["col_size"] = "Tamaño",
            ["col_progress"] = "Progreso",
            ["col_status"] = "Estado",
            ["col_down"] = "Bajada",
            ["col_up"] = "Subida",
            ["col_eta"] = "Tiempo",
            ["col_ratio"] = "Ratio",
            ["col_peers"] = "Pares",
            ["st_downloading"] = "Descargando",
            ["st_stalled_dl"] = "En espera",
            ["st_seeding"] = "Sembrando",
            ["st_completed"] = "Completado",
            ["st_paused"] = "Pausado",
            ["st_checking"] = "Verificando",
            ["st_metadata"] = "Metadatos",
            ["st_error"] = "Error",
            ["empty_title"] = "No hay transferencias activas",
            ["empty_subtitle"] = "Arrastra un archivo .torrent aquí, pega un enlace magnet o abre un archivo para empezar.",
            ["tab_general"] = "General",
            ["tab_trackers"] = "Trackers",
            ["tab_peers"] = "Pares",
            ["tab_content"] = "Contenido",
            ["tab_speed"] = "Velocidad",
            ["insp_empty"] = "Selecciona un torrent para inspeccionar piezas, archivos, pares y trackers.",
            ["insp_no_trackers"] = "Sin trackers (usando DHT / PEX).",
            ["insp_no_peers"] = "Aún no hay pares conectados.",
            ["gen_pieces"] = "Piezas",
            ["gen_downloaded"] = "Descargado",
            ["gen_uploaded"] = "Subido",
            ["gen_down_speed"] = "Vel. de bajada",
            ["gen_up_speed"] = "Vel. de subida",
            ["gen_wasted"] = "Descartado",
            ["gen_save_path"] = "Ruta de guardado",
            ["gen_hash"] = "Info Hash",
            ["gen_added"] = "Añadido el",
            ["gen_seeding_time"] = "Tiempo sembrando",
            ["gen_category"] = "Categoría",
            ["tr_working"] = "Activo",
            ["tr_custom"] = "Personalizado",
            ["tr_idle"] = "Inactivo",
            ["ctx_resume"] = "Reanudar",
            ["ctx_force_start"] = "Forzar inicio",
            ["ctx_pause"] = "Pausar",
            ["ctx_queue"] = "Prioridad de cola",
            ["ctx_q_top"] = "Mover al principio",
            ["ctx_q_up"] = "Subir",
            ["ctx_q_down"] = "Bajar",
            ["ctx_q_bottom"] = "Mover al final",
            ["ctx_category"] = "Categoría",
            ["ctx_new_category"] = "Nueva categoría...",
            ["ctx_tags"] = "Etiquetas",
            ["ctx_new_tag"] = "Nueva etiqueta...",
            ["ctx_rename"] = "Renombrar...",
            ["ctx_edit_tags"] = "Editar etiquetas...",
            ["ctx_limits"] = "Límites de velocidad y ratio...",
            ["ctx_open_folder"] = "Abrir carpeta de destino",
            ["ctx_copy_magnet"] = "Copiar enlace Magnet",
            ["ctx_copy_hash"] = "Copiar Info Hash",
            ["ctx_remove"] = "Eliminar",
            ["cat_none"] = "Ninguna",
            ["dlg_add_title"] = "Añadir Torrent",
            ["dlg_torrent_file"] = "Archivo Torrent",
            ["dlg_magnet_or_url"] = "Enlace Magnet o URL .torrent",
            ["dlg_save_path"] = "Carpeta de destino",
            ["dlg_category"] = "Categoría",
            ["dlg_tags_placeholder"] = "Etiquetas (separadas por coma)",
            ["dlg_start_paused"] = "Iniciar pausado",
            ["dlg_down_limit"] = "Límite de bajada (KiB/s, 0 = ∞)",
            ["dlg_up_limit"] = "Límite de subida (KiB/s, 0 = ∞)",
            ["dlg_loading_metadata"] = "Inspeccionando metadatos...",
            ["dlg_files_count"] = "archivos",
            ["dlg_inspect_files"] = "Inspeccionar archivos",
            ["dlg_create_title"] = "Crear Torrent",
            ["dlg_source_path"] = "Archivo o carpeta",
            ["dlg_source_placeholder"] = "Selecciona un archivo o carpeta para compartir",
            ["dlg_piece_size"] = "Tamaño de pieza",
            ["dlg_trackers_lines"] = "URLs de trackers (una por línea)",
            ["dlg_start_seeding"] = "Empezar a sembrar al terminar",
            ["dlg_create_done_title"] = "Torrent creado",
            ["dlg_magnet_copied"] = "Enlace magnet copiado al portapapeles.",
            ["dlg_remove_title"] = "Eliminar Torrent",
            ["dlg_remove_confirm"] = "Eliminar transferencia",
            ["dlg_delete_files_disk"] = "Eliminar también los archivos del disco permanentemente",
            ["dlg_speed_limits_title"] = "Límites globales de velocidad",
            ["dlg_new_category"] = "Nueva categoría",
            ["dlg_category_name"] = "Nombre de la categoría",
            ["dlg_new_tag"] = "Nueva etiqueta",
            ["dlg_tag_name"] = "Nombre de la etiqueta",
            ["dlg_edit_tracker"] = "Editar tracker",
            ["status_off"] = "Desactivado",
            ["status_port"] = "Puerto",
            ["status_free"] = "Libre",
            ["status_alt_on"] = "Alt activo",
            ["tray_open"] = "Abrir Sator",
            ["tray_resume_all"] = "Reanudar todos",
            ["tray_pause_all"] = "Pausar todos",
            ["tray_alt_speed"] = "Límites alternativos",
            ["tray_exit"] = "Salir de Sator",
            ["notif_complete_title"] = "Descarga completada",
            ["rss_title"] = "Lector RSS y Descarga Automática",
            ["rss_subtitle"] = "Suscríbete a canales RSS/Atom de torrents y automatiza descargas con reglas.",
            ["rss_add_feed"] = "Añadir canal",
            ["rss_refresh_all"] = "Actualizar todo",
            ["rss_add_rule"] = "Añadir regla",
            ["rss_feeds"] = "Canales",
            ["rss_rules"] = "Reglas de descarga automática",
            ["rss_no_feeds"] = "Aún no hay canales RSS.",
            ["rss_no_rules"] = "No hay reglas configuradas.",
            ["rss_no_articles"] = "Selecciona un canal o pulsa Actualizar todo.",
            ["rss_rule_name"] = "Nombre de la regla",
            ["rss_rule_must"] = "Debe contener (palabras o regex)",
            ["rss_rule_must_not"] = "No debe contener",
            ["rss_rule_regex"] = "Usar expresión regular (Regex)",
            ["speed_title"] = "Ancho de banda en vivo y sesión",
            ["speed_subtitle"] = "Rendimiento en tiempo real del motor Rust, estado DHT y pares.",
            ["speed_session"] = "Sesión",
            ["speed_peers"] = "Pares conectados",
            ["speed_dht_uptime"] = "DHT y actividad",
            ["speed_nodes"] = "nodos",
            ["speed_graph_empty"] = "Esperando muestras de velocidad...",
            ["log_subtitle"] = "Eventos en tiempo real de la sesión BitTorrent nativa en Rust.",
            ["set_subtitle"] = "Configura descargas, protocolo BitTorrent, límites de velocidad, integración con Windows y diseño.",
            ["set_downloads_hdr"] = "Descargas y siembra",
            ["set_save_path"] = "Ruta de descarga por defecto",
            ["set_watch_folder"] = "Carpeta vigilada (.torrent)",
            ["set_watch_enabled"] = "Importar automáticamente desde carpeta vigilada",
            ["set_start_paused"] = "Añadir nuevos torrents en pausa",
            ["set_max_ratio"] = "Detener siembra al alcanzar ratio (0 = sin límite)",
            ["set_max_seed_mins"] = "Detener siembra tras minutos (0 = sin límite)",
            ["set_speed_hdr"] = "Límites de velocidad y horario",
            ["set_global_down"] = "Límite global de bajada (KiB/s, 0 = ∞)",
            ["set_global_up"] = "Límite global de subida (KiB/s, 0 = ∞)",
            ["set_alt_down"] = "Límite alternativo de bajada (KiB/s)",
            ["set_alt_up"] = "Límite alternativo de subida (KiB/s)",
            ["set_alt_sched"] = "Programar límites alternativos automáticamente (UTC)",
            ["set_conn_hdr"] = "Conexión y protocolo BitTorrent",
            ["set_port"] = "Puerto de escucha (TCP y uTP, requiere reinicio)",
            ["set_max_peers"] = "Máximo de pares por torrent",
            ["set_upnp"] = "Redirección automática de puertos UPnP / NAT-PMP",
            ["set_dht"] = "Habilitar DHT (descubrimiento descentralizado)",
            ["set_utp"] = "Habilitar uTP (Micro Transport Protocol)",
            ["set_lsd"] = "Habilitar descubrimiento local (LSD)",
            ["set_proxy"] = "URL de proxy SOCKS5",
            ["set_blocklist"] = "URL de lista de bloqueo IP",
            ["set_rss_auto"] = "Activar descarga automática RSS en segundo plano",
            ["set_trackers_hdr"] = "Trackers",
            ["set_trackers_desc"] = "Trackers predeterminados que se añaden automáticamente a cada nuevo torrent o magnet (una URL por línea).",
            ["set_load_public_trackers"] = "Añadir trackers públicos recomendados",
            ["set_apply_trackers_all"] = "Aplicar a todos los torrents actuales",
            ["set_trackers_applied"] = "Trackers aplicados",
            ["set_behavior_hdr"] = "Integración con Windows e idioma",
            ["set_language"] = "Idioma",
            ["set_startup"] = "Iniciar Sator al iniciar Windows",
            ["set_close_tray"] = "Minimizar a la bandeja del sistema al cerrar",
            ["set_confirm_del"] = "Confirmar antes de eliminar torrents",
            ["set_notify"] = "Notificar al completar una descarga",
            ["set_assoc_btn"] = "Asociar archivos .torrent y enlaces magnet:",
            ["set_assoc_ok"] = "Sator registrado correctamente para archivos .torrent y enlaces magnet:.",
            ["set_assoc_fail"] = "No se pudieron registrar las asociaciones.",
            ["set_saved"] = "Configuración guardada",
            ["pers_title"] = "Diseño y Personalización",
            ["pers_supporter_badge"] = "Sator Supporter — Personalización Visual",
            ["pers_supporter_desc"] = "Todas las funciones de BitTorrent en Sator son 100% gratis y open-source para siempre. Los temas visuales opcionales, modo OLED, materiales Mica/Acrylic, acentos y estilos de progreso apoyan el desarrollo independiente.",
            ["pers_unlocked_status"] = "Sator Supporter activo — ¡gracias por apoyar el desarrollo independiente!",
            ["pers_unlock_btn"] = "Apoyar a Sator y desbloquear diseño",
            ["pers_store_notice"] = "Instala Sator desde Microsoft Store para desbloquear la personalización Sator Supporter.",
            ["pers_theme_mode"] = "Modo de tema",
            ["pers_theme_default"] = "Sistema Windows",
            ["pers_theme_oled"] = "Negro OLED puro",
            ["pers_backdrop"] = "Material de ventana",
            ["pers_backdrop_solid"] = "Superficie sólida",
            ["pers_accent"] = "Color de acento",
            ["pers_accent_emerald"] = "Esmeralda",
            ["pers_accent_amber"] = "Ámbar",
            ["pers_accent_violet"] = "Violeta",
            ["pers_accent_monochrome"] = "Monocromo",
            ["pers_prog_style"] = "Estilo de barra de progreso",
            ["pers_prog_fluent"] = "Fluent estándar",
            ["pers_prog_glow"] = "Degradado suave",
            ["pers_prog_minimal"] = "Minimalista plano",
            ["pers_prog_segmented"] = "Bloque nítido",
            ["pers_chart_palette"] = "Paleta del gráfico",
            ["pers_palette_thermal"] = "Térmica",
            ["pers_palette_mono"] = "Monocromo",
            ["pers_density"] = "Densidad de filas",
            ["pers_density_compact"] = "Compacta",
            ["pers_density_comfortable"] = "Cómoda",
            ["pers_status_badges"] = "Insignias de estado con color",
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildPt() => new(StringComparer.Ordinal)
        {
            ["side_status"] = "ESTADO", ["side_categories"] = "CATEGORIAS", ["side_tags"] = "TAGS", ["side_trackers"] = "RASTREADORES",
            ["filter_all"] = "Todos", ["filter_downloading"] = "Baixando", ["filter_seeding"] = "Enviando", ["filter_completed"] = "Concluídos",
            ["filter_paused"] = "Pausados", ["filter_active"] = "Ativos", ["filter_errored"] = "Com erro",
            ["nav_rss"] = "Leitor RSS", ["nav_speed"] = "Gráfico de velocidade", ["nav_log"] = "Registro", ["nav_settings"] = "Configurações",
            ["btn_add_magnet"] = "Adicionar Magnet", ["btn_open_torrent"] = "Abrir .torrent", ["btn_create"] = "Criar",
            ["btn_add"] = "Adicionar", ["btn_cancel"] = "Cancelar", ["btn_remove"] = "Remover", ["btn_save"] = "Salvar",
            ["col_name"] = "Nome", ["col_size"] = "Tamanho", ["col_progress"] = "Progresso", ["col_status"] = "Estado",
            ["col_down"] = "Download", ["col_up"] = "Upload", ["col_peers"] = "Pares",
            ["empty_title"] = "Nenhuma transferência ativa",
            ["pers_title"] = "Aparência e Personalização",
            ["pers_supporter_badge"] = "Sator Supporter — Personalização Visual",
            ["pers_unlock_btn"] = "Apoiar o Sator e desbloquear",
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildZhCn() => new(StringComparer.Ordinal)
        {
            ["side_status"] = "状态", ["side_categories"] = "分类", ["side_tags"] = "标签", ["side_trackers"] = "追踪器",
            ["filter_all"] = "全部", ["filter_downloading"] = "下载中", ["filter_seeding"] = "做种中", ["filter_completed"] = "已完成",
            ["filter_paused"] = "已暂停", ["filter_active"] = "活动中", ["filter_errored"] = "错误",
            ["nav_rss"] = "RSS 订阅", ["nav_speed"] = "速度图表", ["nav_log"] = "运行日志", ["nav_settings"] = "设置",
            ["btn_add_magnet"] = "添加磁力链接", ["btn_open_torrent"] = "打开 .torrent", ["btn_create"] = "制作种子",
            ["btn_add"] = "添加", ["btn_cancel"] = "取消", ["btn_remove"] = "移除", ["btn_save"] = "保存设置",
            ["col_name"] = "名称", ["col_size"] = "大小", ["col_progress"] = "进度", ["col_status"] = "状态",
            ["col_down"] = "下载", ["col_up"] = "上传", ["col_eta"] = "剩余时间", ["col_ratio"] = "分享率", ["col_peers"] = "用户",
            ["empty_title"] = "暂无活动传输",
            ["pers_title"] = "外观与个性化", ["pers_supporter_badge"] = "Sator Supporter — 视觉个性化",
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildZhTw() => new(StringComparer.Ordinal)
        {
            ["side_status"] = "狀態", ["side_categories"] = "分類", ["side_tags"] = "標籤", ["side_trackers"] = "追蹤器",
            ["filter_all"] = "全部", ["filter_downloading"] = "下載中", ["filter_seeding"] = "做種中", ["filter_completed"] = "已完成",
            ["filter_paused"] = "已暫停", ["filter_active"] = "活動中", ["filter_errored"] = "錯誤",
            ["nav_rss"] = "RSS 閱讀器", ["nav_speed"] = "速度圖表", ["nav_log"] = "執行日誌", ["nav_settings"] = "設定",
            ["btn_add_magnet"] = "新增磁力連結", ["btn_open_torrent"] = "開啟 .torrent", ["btn_create"] = "建立種子",
            ["btn_add"] = "新增", ["btn_cancel"] = "取消", ["btn_remove"] = "移除", ["btn_save"] = "儲存設定",
            ["col_name"] = "名稱", ["col_size"] = "大小", ["col_progress"] = "進度", ["col_status"] = "狀態",
            ["empty_title"] = "目前沒有傳輸項目",
            ["pers_title"] = "外觀與個人化", ["pers_supporter_badge"] = "Sator Supporter — 視覺個人化",
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildFr() => new(StringComparer.Ordinal)
        {
            ["side_status"] = "STATUT", ["side_categories"] = "CATÉGORIES", ["side_tags"] = "ÉTIQUETTES", ["side_trackers"] = "TRAQUEURS",
            ["filter_all"] = "Tous", ["filter_downloading"] = "Téléchargement", ["filter_seeding"] = "Partage", ["filter_completed"] = "Terminés",
            ["filter_paused"] = "En pause", ["filter_active"] = "Actifs", ["filter_errored"] = "En erreur",
            ["nav_rss"] = "Lecteur RSS", ["nav_speed"] = "Graphique", ["nav_log"] = "Journal", ["nav_settings"] = "Paramètres",
            ["btn_add_magnet"] = "Ajouter Magnet", ["btn_open_torrent"] = "Ouvrir .torrent", ["btn_create"] = "Créer",
            ["btn_add"] = "Ajouter", ["btn_cancel"] = "Annuler", ["btn_remove"] = "Supprimer", ["btn_save"] = "Enregistrer",
            ["col_name"] = "Nom", ["col_size"] = "Taille", ["col_progress"] = "Progression", ["col_status"] = "Statut",
            ["empty_title"] = "Aucun transfert actif",
            ["pers_title"] = "Apparence et personnalisation", ["pers_supporter_badge"] = "Sator Supporter — Personnalisation",
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildDe() => new(StringComparer.Ordinal)
        {
            ["side_status"] = "STATUS", ["side_categories"] = "KATEGORIEN", ["side_tags"] = "TAGS", ["side_trackers"] = "TRACKER",
            ["filter_all"] = "Alle", ["filter_downloading"] = "Lädt herunter", ["filter_seeding"] = "Seeden", ["filter_completed"] = "Abgeschlossen",
            ["filter_paused"] = "Pausiert", ["filter_active"] = "Aktiv", ["filter_errored"] = "Fehler",
            ["nav_rss"] = "RSS-Reader", ["nav_speed"] = "Geschwindigkeit", ["nav_log"] = "Protokoll", ["nav_settings"] = "Einstellungen",
            ["btn_add_magnet"] = "Magnet hinzufügen", ["btn_open_torrent"] = ".torrent öffnen", ["btn_create"] = "Erstellen",
            ["btn_add"] = "Hinzufügen", ["btn_cancel"] = "Abbrechen", ["btn_remove"] = "Entfernen", ["btn_save"] = "Speichern",
            ["col_name"] = "Name", ["col_size"] = "Größe", ["col_progress"] = "Fortschritt", ["col_status"] = "Status",
            ["empty_title"] = "Keine aktiven Übertragungen",
            ["pers_title"] = "Design & Personalisierung", ["pers_supporter_badge"] = "Sator Supporter — Personalisierung",
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildIt() => new(StringComparer.Ordinal)
        {
            ["side_status"] = "STATO", ["side_categories"] = "CATEGORIE", ["side_tags"] = "TAG", ["side_trackers"] = "TRACKER",
            ["filter_all"] = "Tutti", ["filter_downloading"] = "In download", ["filter_seeding"] = "In upload", ["filter_completed"] = "Completati",
            ["filter_paused"] = "In pausa", ["filter_active"] = "Attivi", ["filter_errored"] = "Errore",
            ["nav_rss"] = "Lettore RSS", ["nav_speed"] = "Grafico velocità", ["nav_log"] = "Registro", ["nav_settings"] = "Impostazioni",
            ["btn_add_magnet"] = "Aggiungi Magnet", ["btn_open_torrent"] = "Apri .torrent", ["btn_create"] = "Crea",
            ["btn_save"] = "Salva impostazioni", ["empty_title"] = "Nessun trasferimento attivo",
            ["pers_title"] = "Aspetto e personalizzazione",
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildJa() => new(StringComparer.Ordinal)
        {
            ["side_status"] = "ステータス", ["side_categories"] = "カテゴリ", ["side_tags"] = "タグ", ["side_trackers"] = "トラッカー",
            ["filter_all"] = "すべて", ["filter_downloading"] = "ダウンロード中", ["filter_seeding"] = "シード中", ["filter_completed"] = "完了",
            ["filter_paused"] = "一時停止", ["filter_active"] = "アクティブ", ["filter_errored"] = "エラー",
            ["nav_rss"] = "RSSリーダー", ["nav_speed"] = "速度グラフ", ["nav_log"] = "実行ログ", ["nav_settings"] = "設定",
            ["btn_add_magnet"] = "マグネット追加", ["btn_open_torrent"] = ".torrentを開く", ["btn_create"] = "作成",
            ["btn_save"] = "設定を保存", ["empty_title"] = "アクティブな転送はありません",
            ["pers_title"] = "外観とカスタマイズ",
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildKo() => new(StringComparer.Ordinal)
        {
            ["side_status"] = "상태", ["side_categories"] = "카테고리", ["side_tags"] = "태그", ["side_trackers"] = "트래커",
            ["filter_all"] = "전체", ["filter_downloading"] = "다운로드 중", ["filter_seeding"] = "시딩 중", ["filter_completed"] = "완료됨",
            ["filter_paused"] = "일시 중지", ["filter_active"] = "활성", ["filter_errored"] = "오류",
            ["nav_rss"] = "RSS 리더", ["nav_speed"] = "속도 그래프", ["nav_log"] = "실행 로그", ["nav_settings"] = "설정",
            ["btn_add_magnet"] = "마그넷 추가", ["btn_open_torrent"] = ".torrent 열기", ["btn_create"] = "생성",
            ["btn_save"] = "설정 저장", ["empty_title"] = "활성 전송 없음",
            ["pers_title"] = "모양 및 개인 설정",
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildRu() => new(StringComparer.Ordinal)
        {
            ["side_status"] = "СТАТУС", ["side_categories"] = "КАТЕГОРИИ", ["side_tags"] = "ТЕГИ", ["side_trackers"] = "ТРЕКЕРЫ",
            ["filter_all"] = "Все", ["filter_downloading"] = "Загрузка", ["filter_seeding"] = "Раздача", ["filter_completed"] = "Завершены",
            ["filter_paused"] = "Пауза", ["filter_active"] = "Активные", ["filter_errored"] = "Ошибки",
            ["nav_rss"] = "RSS-ридер", ["nav_speed"] = "График скорости", ["nav_log"] = "Журнал", ["nav_settings"] = "Настройки",
            ["btn_add_magnet"] = "Добавить Magnet", ["btn_open_torrent"] = "Открыть .torrent", ["btn_create"] = "Создать",
            ["btn_save"] = "Сохранить", ["empty_title"] = "Нет активных загрузок",
            ["pers_title"] = "Оформление и персонализация",
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildAr() => new(StringComparer.Ordinal)
        {
            ["side_status"] = "الحالة", ["side_categories"] = "الفئات", ["side_tags"] = "الوسوم", ["side_trackers"] = "المتتبعات",
            ["filter_all"] = "الكل", ["filter_downloading"] = "جارٍ التنزيل", ["filter_seeding"] = "مشاركة", ["filter_completed"] = "مكتمل",
            ["filter_paused"] = "متوقف", ["filter_active"] = "نشط", ["filter_errored"] = "خطأ",
            ["nav_rss"] = "قارئ RSS", ["nav_speed"] = "رسم السرعة", ["nav_log"] = "سجل التشغيل", ["nav_settings"] = "الإعدادات",
            ["btn_add_magnet"] = "إضافة رابط Magnet", ["btn_open_torrent"] = "فتح .torrent", ["btn_create"] = "إنشاء",
            ["btn_save"] = "حفظ الإعدادات", ["empty_title"] = "لا توجد تنزيلات نشطة",
            ["pers_title"] = "المظهر والتخصيص",
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildHi() => new(StringComparer.Ordinal)
        {
            ["side_status"] = "स्थिति", ["side_categories"] = "श्रेणियाँ", ["side_tags"] = "टैग", ["side_trackers"] = "ट्रैकर",
            ["filter_all"] = "सभी", ["filter_downloading"] = "डाउनलोड हो रहा है", ["filter_seeding"] = "सीडिंग", ["filter_completed"] = "पूर्ण",
            ["filter_paused"] = "रुका हुआ", ["filter_active"] = "सक्रिय", ["filter_errored"] = "त्रुटि",
            ["nav_rss"] = "RSS रीडर", ["nav_speed"] = "गति ग्राफ़", ["nav_log"] = "लॉग", ["nav_settings"] = "सेटिंग्स",
            ["btn_add_magnet"] = "मैग्नेट जोड़ें", ["btn_open_torrent"] = ".torrent खोलें", ["btn_create"] = "बनाएँ",
            ["btn_save"] = "सेटिंग्स सहेजें", ["empty_title"] = "कोई सक्रिय ट्रांसफ़र नहीं",
            ["pers_title"] = "रूप और वैयक्तिकरण",
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildTr() => new(StringComparer.Ordinal)
        {
            ["side_status"] = "DURUM", ["side_categories"] = "KATEGORİLER", ["side_tags"] = "ETİKETLER", ["side_trackers"] = "İZLEYİCİLER",
            ["filter_all"] = "Tümü", ["filter_downloading"] = "İndiriliyor", ["filter_seeding"] = "Gönderiliyor", ["filter_completed"] = "Tamamlandı",
            ["filter_paused"] = "Duraklatıldı", ["filter_active"] = "Etkin", ["filter_errored"] = "Hatalı",
            ["nav_rss"] = "RSS Okuyucu", ["nav_speed"] = "Hız Grafiği", ["nav_log"] = "Günlük", ["nav_settings"] = "Ayarlar",
            ["btn_add_magnet"] = "Magnet Ekle", ["btn_open_torrent"] = ".torrent Aç", ["btn_create"] = "Oluştur",
            ["btn_save"] = "Ayarları Kaydet", ["empty_title"] = "Etkin aktarım yok",
            ["pers_title"] = "Görünüm ve Kişiselleştirme",
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildPl() => new(StringComparer.Ordinal)
        {
            ["side_status"] = "STATUS", ["side_categories"] = "KATEGORIE", ["side_tags"] = "TAGI", ["side_trackers"] = "TRACKERY",
            ["filter_all"] = "Wszystkie", ["filter_downloading"] = "Pobieranie", ["filter_seeding"] = "Udostępnianie", ["filter_completed"] = "Ukończone",
            ["filter_paused"] = "Wstrzymane", ["filter_active"] = "Aktywne", ["filter_errored"] = "Błąd",
            ["nav_rss"] = "Czytnik RSS", ["nav_speed"] = "Wykres prędkości", ["nav_log"] = "Dziennik", ["nav_settings"] = "Ustawienia",
            ["btn_add_magnet"] = "Dodaj Magnet", ["btn_open_torrent"] = "Otwórz .torrent", ["btn_create"] = "Utwórz",
            ["btn_save"] = "Zapisz ustawienia", ["empty_title"] = "Brak aktywnych transferów",
            ["pers_title"] = "Wygląd i personalizacja",
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildNl() => new(StringComparer.Ordinal)
        {
            ["side_status"] = "STATUS", ["side_categories"] = "CATEGORIEËN", ["side_tags"] = "TAGS", ["side_trackers"] = "TRACKERS",
            ["filter_all"] = "Alle", ["filter_downloading"] = "Downloaden", ["filter_seeding"] = "Seeden", ["filter_completed"] = "Voltooid",
            ["filter_paused"] = "Gepauzeerd", ["filter_active"] = "Actief", ["filter_errored"] = "Fout",
            ["nav_rss"] = "RSS-lezer", ["nav_speed"] = "Snelheidsgrafiek", ["nav_log"] = "Logboek", ["nav_settings"] = "Instellingen",
            ["btn_add_magnet"] = "Magnet toevoegen", ["btn_open_torrent"] = ".torrent openen", ["btn_create"] = "Maken",
            ["btn_save"] = "Instellingen opslaan", ["empty_title"] = "Geen actieve overdrachten",
            ["pers_title"] = "Uiterlijk en personalisatie",
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildId() => new(StringComparer.Ordinal)
        {
            ["side_status"] = "STATUS", ["side_categories"] = "KATEGORI", ["side_tags"] = "TAG", ["side_trackers"] = "PELACAK",
            ["filter_all"] = "Semua", ["filter_downloading"] = "Mengunduh", ["filter_seeding"] = "Seeding", ["filter_completed"] = "Selesai",
            ["filter_paused"] = "Dijeda", ["filter_active"] = "Aktif", ["filter_errored"] = "Galat",
            ["nav_rss"] = "Pembaca RSS", ["nav_speed"] = "Grafik Kecepatan", ["nav_log"] = "Log Eksekusi", ["nav_settings"] = "Pengaturan",
            ["btn_add_magnet"] = "Tambah Magnet", ["btn_open_torrent"] = "Buka .torrent", ["btn_create"] = "Buat",
            ["btn_save"] = "Simpan Pengaturan", ["empty_title"] = "Tidak ada transfer aktif",
            ["pers_title"] = "Tampilan & Personalisasi",
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildVi() => new(StringComparer.Ordinal)
        {
            ["side_status"] = "TRẠNG THÁI", ["side_categories"] = "DANH MỤC", ["side_tags"] = "THẺ", ["side_trackers"] = "TRACKER",
            ["filter_all"] = "Tất cả", ["filter_downloading"] = "Đang tải", ["filter_seeding"] = "Đang chia sẻ", ["filter_completed"] = "Hoàn tất",
            ["filter_paused"] = "Tạm dừng", ["filter_active"] = "Hoạt động", ["filter_errored"] = "Lỗi",
            ["nav_rss"] = "Trình đọc RSS", ["nav_speed"] = "Biểu đồ tốc độ", ["nav_log"] = "Nhật ký", ["nav_settings"] = "Cài đặt",
            ["btn_add_magnet"] = "Thêm Magnet", ["btn_open_torrent"] = "Mở .torrent", ["btn_create"] = "Tạo",
            ["btn_save"] = "Lưu cài đặt", ["empty_title"] = "Không có tác vụ đang chạy",
            ["pers_title"] = "Giao diện & Cá nhân hóa",
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildTh() => new(StringComparer.Ordinal)
        {
            ["side_status"] = "สถานะ", ["side_categories"] = "หมวดหมู่", ["side_tags"] = "แท็ก", ["side_trackers"] = "แทร็กเกอร์",
            ["filter_all"] = "ทั้งหมด", ["filter_downloading"] = "กำลังดาวน์โหลด", ["filter_seeding"] = "กำลังอัปโหลด", ["filter_completed"] = "เสร็จสมบูรณ์",
            ["filter_paused"] = "หยุดชั่วคราว", ["filter_active"] = "กำลังทำงาน", ["filter_errored"] = "ข้อผิดพลาด",
            ["nav_rss"] = "ตัวอ่าน RSS", ["nav_speed"] = "กราฟความเร็ว", ["nav_log"] = "บันทึกการทำงาน", ["nav_settings"] = "การตั้งค่า",
            ["btn_add_magnet"] = "เพิ่ม Magnet", ["btn_open_torrent"] = "เปิด .torrent", ["btn_create"] = "สร้าง",
            ["btn_save"] = "บันทึกการตั้งค่า", ["empty_title"] = "ไม่มีรายการที่กำลังถ่ายโอน",
            ["pers_title"] = "รูปลักษณ์และการปรับแต่ง",
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, string> BuildUk() => new(StringComparer.Ordinal)
        {
            ["side_status"] = "СТАТУС", ["side_categories"] = "КАТЕГОРІЇ", ["side_tags"] = "ТЕГИ", ["side_trackers"] = "ТРЕКЕРИ",
            ["filter_all"] = "Усі", ["filter_downloading"] = "Завантаження", ["filter_seeding"] = "Роздача", ["filter_completed"] = "Завершено",
            ["filter_paused"] = "Пауза", ["filter_active"] = "Активні", ["filter_errored"] = "Помилка",
            ["nav_rss"] = "RSS-читач", ["nav_speed"] = "Графік швидкості", ["nav_log"] = "Журнал", ["nav_settings"] = "Налаштування",
            ["btn_add_magnet"] = "Додати Magnet", ["btn_open_torrent"] = "Відкрити .torrent", ["btn_create"] = "Створити",
            ["btn_save"] = "Зберегти", ["empty_title"] = "Немає активних завантажень",
            ["pers_title"] = "Оформлення та персоналізація",
        };
}

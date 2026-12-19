using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Sator;

public sealed record SatorSettingsDto(
    [property: JsonPropertyName("language")] string Language = "en",
    [property: JsonPropertyName("default_save_path")] string DefaultSavePath = "",
    [property: JsonPropertyName("watch_folder")] string WatchFolder = "",
    [property: JsonPropertyName("watch_folder_enabled")] bool WatchFolderEnabled = false,
    [property: JsonPropertyName("start_paused")] bool StartPaused = false,
    [property: JsonPropertyName("confirm_on_delete")] bool ConfirmOnDelete = true,
    [property: JsonPropertyName("close_to_tray")] bool CloseToTray = true,
    [property: JsonPropertyName("start_minimized")] bool StartMinimized = false,
    [property: JsonPropertyName("listen_port")] ushort ListenPort = 6881,
    [property: JsonPropertyName("enable_upnp")] bool EnableUpnp = true,
    [property: JsonPropertyName("enable_dht")] bool EnableDht = true,
    [property: JsonPropertyName("enable_lsd")] bool EnableLsd = true,
    [property: JsonPropertyName("enable_utp")] bool EnableUtp = true,
    [property: JsonPropertyName("ipv4_only")] bool Ipv4Only = false,
    [property: JsonPropertyName("max_peers_per_torrent")] uint MaxPeersPerTorrent = 128,
    [property: JsonPropertyName("global_down_limit_kib")] uint GlobalDownLimitKib = 0,
    [property: JsonPropertyName("global_up_limit_kib")] uint GlobalUpLimitKib = 0,
    [property: JsonPropertyName("alt_down_limit_kib")] uint AltDownLimitKib = 1024,
    [property: JsonPropertyName("alt_up_limit_kib")] uint AltUpLimitKib = 256,
    [property: JsonPropertyName("alt_speed_enabled")] bool AltSpeedEnabled = false,
    [property: JsonPropertyName("alt_schedule_enabled")] bool AltScheduleEnabled = false,
    [property: JsonPropertyName("alt_schedule_from_hour")] byte AltScheduleFromHour = 8,
    [property: JsonPropertyName("alt_schedule_to_hour")] byte AltScheduleToHour = 20,
    [property: JsonPropertyName("max_active_downloads")] uint MaxActiveDownloads = 0,
    [property: JsonPropertyName("max_active_uploads")] uint MaxActiveUploads = 0,
    [property: JsonPropertyName("max_ratio")] double MaxRatio = 0.0,
    [property: JsonPropertyName("max_seeding_minutes")] uint MaxSeedingMinutes = 0,
    [property: JsonPropertyName("ratio_action_remove")] bool RatioActionRemove = false,
    [property: JsonPropertyName("socks_proxy_url")] string SocksProxyUrl = "",
    [property: JsonPropertyName("blocklist_url")] string BlocklistUrl = "",
    [property: JsonPropertyName("default_trackers")] List<string>? DefaultTrackers = null,
    [property: JsonPropertyName("rss_refresh_minutes")] uint RssRefreshMinutes = 15,
    [property: JsonPropertyName("rss_auto_download")] bool RssAutoDownload = false,
    [property: JsonPropertyName("notify_on_complete")] bool NotifyOnComplete = true,
    [property: JsonPropertyName("show_inspector")] bool ShowInspector = true
);

public sealed record CategoryDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("save_path")] string SavePath
);

public sealed record TorrentItemDto(
    [property: JsonPropertyName("id")] ulong Id,
    [property: JsonPropertyName("info_hash")] string InfoHash,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("state")] string State,
    [property: JsonPropertyName("error")] string? Error,
    [property: JsonPropertyName("total_bytes")] ulong TotalBytes,
    [property: JsonPropertyName("progress_bytes")] ulong ProgressBytes,
    [property: JsonPropertyName("uploaded_bytes")] ulong UploadedBytes,
    [property: JsonPropertyName("progress_pct")] double ProgressPct,
    [property: JsonPropertyName("down_speed_bps")] ulong DownSpeedBps,
    [property: JsonPropertyName("up_speed_bps")] ulong UpSpeedBps,
    [property: JsonPropertyName("eta_secs")] ulong? EtaSecs,
    [property: JsonPropertyName("ratio")] double Ratio,
    [property: JsonPropertyName("peers_connected")] int PeersConnected,
    [property: JsonPropertyName("peers_seen")] int PeersSeen,
    [property: JsonPropertyName("peers_connecting")] int PeersConnecting,
    [property: JsonPropertyName("finished")] bool Finished,
    [property: JsonPropertyName("paused")] bool Paused,
    [property: JsonPropertyName("total_pieces")] uint TotalPieces,
    [property: JsonPropertyName("save_path")] string SavePath,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("tags")] List<string> Tags,
    [property: JsonPropertyName("added_unix_ms")] ulong AddedUnixMs,
    [property: JsonPropertyName("completed_unix_ms")] ulong? CompletedUnixMs,
    [property: JsonPropertyName("seeding_seconds")] ulong SeedingSeconds,
    [property: JsonPropertyName("queue_position")] uint QueuePosition,
    [property: JsonPropertyName("force_started")] bool ForceStarted,
    [property: JsonPropertyName("down_limit_kib")] uint DownLimitKib,
    [property: JsonPropertyName("up_limit_kib")] uint UpLimitKib,
    [property: JsonPropertyName("trackers")] List<string> Trackers,
    [property: JsonPropertyName("magnet_uri")] string MagnetUri
);

public sealed record TorrentFileDto(
    [property: JsonPropertyName("index")] int Index,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("length")] ulong Length,
    [property: JsonPropertyName("progress_bytes")] ulong ProgressBytes,
    [property: JsonPropertyName("progress_pct")] double ProgressPct,
    [property: JsonPropertyName("included")] bool Included
);

public sealed record PeerDto(
    [property: JsonPropertyName("address")] string Address,
    [property: JsonPropertyName("client")] string Client,
    [property: JsonPropertyName("protocol")] string Protocol,
    [property: JsonPropertyName("state")] string State,
    [property: JsonPropertyName("downloaded_bytes")] ulong DownloadedBytes,
    [property: JsonPropertyName("uploaded_bytes")] ulong UploadedBytes,
    [property: JsonPropertyName("fetched_pieces")] uint FetchedPieces,
    [property: JsonPropertyName("connection_attempts")] uint ConnectionAttempts,
    [property: JsonPropertyName("errors")] uint Errors
);

public sealed record TrackerDto(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("tier")] int Tier
);

public sealed record TorrentDetailDto(
    [property: JsonPropertyName("id")] ulong Id,
    [property: JsonPropertyName("info_hash")] string InfoHash,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("save_path")] string SavePath,
    [property: JsonPropertyName("total_pieces")] uint TotalPieces,
    [property: JsonPropertyName("have_pieces")] uint HavePieces,
    [property: JsonPropertyName("piece_buckets")] List<byte> PieceBuckets,
    [property: JsonPropertyName("files")] List<TorrentFileDto> Files,
    [property: JsonPropertyName("peers")] List<PeerDto> Peers,
    [property: JsonPropertyName("trackers")] List<TrackerDto> Trackers,
    [property: JsonPropertyName("magnet_uri")] string MagnetUri,
    [property: JsonPropertyName("comment")] string Comment,
    [property: JsonPropertyName("wasted_bytes")] ulong WastedBytes,
    [property: JsonPropertyName("avg_piece_ms")] ulong? AvgPieceMs
);

public sealed record SpeedSampleDto(
    [property: JsonPropertyName("timestamp_unix_ms")] ulong TimestampUnixMs,
    [property: JsonPropertyName("down_bps")] ulong DownBps,
    [property: JsonPropertyName("up_bps")] ulong UpBps
);

public sealed record SessionStatsDto(
    [property: JsonPropertyName("down_speed_bps")] ulong DownSpeedBps,
    [property: JsonPropertyName("up_speed_bps")] ulong UpSpeedBps,
    [property: JsonPropertyName("total_downloaded_bytes")] ulong TotalDownloadedBytes,
    [property: JsonPropertyName("total_uploaded_bytes")] ulong TotalUploadedBytes,
    [property: JsonPropertyName("dht_nodes")] int DhtNodes,
    [property: JsonPropertyName("dht_enabled")] bool DhtEnabled,
    [property: JsonPropertyName("listen_port")] ushort ListenPort,
    [property: JsonPropertyName("peers_live_tcp")] int PeersLiveTcp,
    [property: JsonPropertyName("peers_live_utp")] int PeersLiveUtp,
    [property: JsonPropertyName("peers_connecting")] int PeersConnecting,
    [property: JsonPropertyName("uptime_secs")] ulong UptimeSecs,
    [property: JsonPropertyName("free_disk_bytes")] ulong FreeDiskBytes,
    [property: JsonPropertyName("alt_speed_active")] bool AltSpeedActive,
    [property: JsonPropertyName("effective_down_limit_kib")] uint EffectiveDownLimitKib,
    [property: JsonPropertyName("effective_up_limit_kib")] uint EffectiveUpLimitKib,
    [property: JsonPropertyName("active_torrents")] int ActiveTorrents,
    [property: JsonPropertyName("total_torrents")] int TotalTorrents
);

public sealed record EngineSnapshotDto(
    [property: JsonPropertyName("timestamp_unix_ms")] ulong TimestampUnixMs,
    [property: JsonPropertyName("session")] SessionStatsDto Session,
    [property: JsonPropertyName("torrents")] List<TorrentItemDto> Torrents,
    [property: JsonPropertyName("categories")] List<CategoryDto> Categories,
    [property: JsonPropertyName("tags")] List<string> Tags,
    [property: JsonPropertyName("speed_history")] List<SpeedSampleDto> SpeedHistory,
    [property: JsonPropertyName("newly_completed")] List<string> NewlyCompleted
);

public sealed record PreviewFileDto(
    [property: JsonPropertyName("index")] int Index,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("length")] ulong Length,
    [property: JsonPropertyName("included")] bool Included
);

public sealed record PreviewTorrentDto(
    [property: JsonPropertyName("info_hash")] string InfoHash,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("total_bytes")] ulong TotalBytes,
    [property: JsonPropertyName("total_pieces")] uint TotalPieces,
    [property: JsonPropertyName("files")] List<PreviewFileDto> Files,
    [property: JsonPropertyName("default_save_path")] string DefaultSavePath
);

public sealed record AddTorrentRequestDto(
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("is_file_path")] bool IsFilePath,
    [property: JsonPropertyName("save_path")] string? SavePath = null,
    [property: JsonPropertyName("category")] string Category = "",
    [property: JsonPropertyName("tags")] List<string>? Tags = null,
    [property: JsonPropertyName("paused")] bool Paused = false,
    [property: JsonPropertyName("only_files")] List<int>? OnlyFiles = null,
    [property: JsonPropertyName("trackers")] List<string>? Trackers = null,
    [property: JsonPropertyName("down_limit_kib")] uint DownLimitKib = 0,
    [property: JsonPropertyName("up_limit_kib")] uint UpLimitKib = 0
);

public sealed record CreateTorrentRequestDto(
    [property: JsonPropertyName("source_path")] string SourcePath,
    [property: JsonPropertyName("output_torrent_path")] string OutputTorrentPath,
    [property: JsonPropertyName("name")] string? Name = null,
    [property: JsonPropertyName("trackers")] List<string>? Trackers = null,
    [property: JsonPropertyName("piece_length")] uint? PieceLength = null,
    [property: JsonPropertyName("start_seeding")] bool StartSeeding = false
);

public sealed record CreateTorrentResponseDto(
    [property: JsonPropertyName("info_hash")] string InfoHash,
    [property: JsonPropertyName("output_torrent_path")] string OutputTorrentPath,
    [property: JsonPropertyName("magnet_uri")] string MagnetUri,
    [property: JsonPropertyName("total_bytes")] ulong TotalBytes,
    [property: JsonPropertyName("piece_length")] uint PieceLength
);

public sealed record TorrentLimitsRequestDto(
    [property: JsonPropertyName("id")] ulong Id,
    [property: JsonPropertyName("down_limit_kib")] uint DownLimitKib,
    [property: JsonPropertyName("up_limit_kib")] uint UpLimitKib,
    [property: JsonPropertyName("max_ratio_override")] double? MaxRatioOverride = null
);

public sealed record RssItemDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("link")] string Link,
    [property: JsonPropertyName("torrent_url")] string TorrentUrl,
    [property: JsonPropertyName("published")] string Published,
    [property: JsonPropertyName("size_bytes")] ulong? SizeBytes,
    [property: JsonPropertyName("downloaded")] bool Downloaded
);

public sealed record RssFeedDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("last_updated_unix_ms")] ulong LastUpdatedUnixMs,
    [property: JsonPropertyName("last_error")] string? LastError,
    [property: JsonPropertyName("items")] List<RssItemDto> Items
);

public sealed record RssRuleDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("must_contain")] string MustContain,
    [property: JsonPropertyName("must_not_contain")] string MustNotContain,
    [property: JsonPropertyName("use_regex")] bool UseRegex,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("save_path")] string SavePath,
    [property: JsonPropertyName("start_paused")] bool StartPaused,
    [property: JsonPropertyName("feed_ids")] List<string> FeedIds
);

public sealed record RssStateDto(
    [property: JsonPropertyName("feeds")] List<RssFeedDto> Feeds,
    [property: JsonPropertyName("rules")] List<RssRuleDto> Rules
);

public sealed record LogEntryDto(
    [property: JsonPropertyName("timestamp_unix_ms")] ulong TimestampUnixMs,
    [property: JsonPropertyName("level")] string Level,
    [property: JsonPropertyName("message")] string Message
);

public sealed record FfiEnvelope<T>(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("data")] T? Data,
    [property: JsonPropertyName("error")] string? Error
);

[JsonSerializable(typeof(SatorSettingsDto))]
[JsonSerializable(typeof(PersonalizationState))]
[JsonSerializable(typeof(CategoryDto))]
[JsonSerializable(typeof(AddTorrentRequestDto))]
[JsonSerializable(typeof(CreateTorrentRequestDto))]
[JsonSerializable(typeof(TorrentLimitsRequestDto))]
[JsonSerializable(typeof(RssRuleDto))]
[JsonSerializable(typeof(IReadOnlyList<int>))]
[JsonSerializable(typeof(IReadOnlyList<string>))]
[JsonSerializable(typeof(FfiEnvelope<bool>))]
[JsonSerializable(typeof(FfiEnvelope<int>))]
[JsonSerializable(typeof(FfiEnvelope<EngineSnapshotDto>))]
[JsonSerializable(typeof(FfiEnvelope<TorrentDetailDto>))]
[JsonSerializable(typeof(FfiEnvelope<PreviewTorrentDto>))]
[JsonSerializable(typeof(FfiEnvelope<TorrentItemDto>))]
[JsonSerializable(typeof(FfiEnvelope<List<CategoryDto>>))]
[JsonSerializable(typeof(FfiEnvelope<List<string>>))]
[JsonSerializable(typeof(FfiEnvelope<CreateTorrentResponseDto>))]
[JsonSerializable(typeof(FfiEnvelope<SatorSettingsDto>))]
[JsonSerializable(typeof(FfiEnvelope<RssStateDto>))]
[JsonSerializable(typeof(FfiEnvelope<RssFeedDto>))]
[JsonSerializable(typeof(FfiEnvelope<List<RssFeedDto>>))]
[JsonSerializable(typeof(FfiEnvelope<List<RssRuleDto>>))]
[JsonSerializable(typeof(FfiEnvelope<List<LogEntryDto>>))]
internal sealed partial class SatorJsonContext : JsonSerializerContext;

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(PersonalizationState))]
internal sealed partial class SatorPrettyJsonContext : JsonSerializerContext;

public static class CoreBridge
{
    private const string DllName = "sator_core.dll";

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern void sator_free_string(IntPtr ptr);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_init();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern void sator_shutdown();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_get_snapshot();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_get_torrent_detail(nuint id);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_preview_torrent(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string source,
        [MarshalAs(UnmanagedType.I1)] bool isFilePath);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_add_torrent([MarshalAs(UnmanagedType.LPUTF8Str)] string json);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_pause_torrent(nuint id);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_resume_torrent(nuint id, [MarshalAs(UnmanagedType.I1)] bool force);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_pause_all();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_resume_all();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_delete_torrent(nuint id, [MarshalAs(UnmanagedType.I1)] bool deleteFiles);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_update_only_files(nuint id, [MarshalAs(UnmanagedType.LPUTF8Str)] string indicesJson);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_set_torrent_limits([MarshalAs(UnmanagedType.LPUTF8Str)] string json);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_set_torrent_category(nuint id, [MarshalAs(UnmanagedType.LPUTF8Str)] string category);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_set_torrent_tags(nuint id, [MarshalAs(UnmanagedType.LPUTF8Str)] string tagsJson);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_upsert_category([MarshalAs(UnmanagedType.LPUTF8Str)] string json);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_remove_category([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_add_tag([MarshalAs(UnmanagedType.LPUTF8Str)] string tag);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_remove_tag([MarshalAs(UnmanagedType.LPUTF8Str)] string tag);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_move_queue(nuint id, [MarshalAs(UnmanagedType.LPUTF8Str)] string direction);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_add_tracker(nuint id, [MarshalAs(UnmanagedType.LPUTF8Str)] string url);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_edit_tracker(
        nuint id,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string oldUrl,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string newUrl);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_remove_tracker(nuint id, [MarshalAs(UnmanagedType.LPUTF8Str)] string url);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_apply_default_trackers();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_rename_torrent(nuint id, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_create_torrent([MarshalAs(UnmanagedType.LPUTF8Str)] string json);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_get_settings();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_set_settings([MarshalAs(UnmanagedType.LPUTF8Str)] string json);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_toggle_alt_speed();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_get_rss_state();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_add_rss_feed([MarshalAs(UnmanagedType.LPUTF8Str)] string url);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_remove_rss_feed([MarshalAs(UnmanagedType.LPUTF8Str)] string id);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_refresh_all_rss();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_upsert_rss_rule([MarshalAs(UnmanagedType.LPUTF8Str)] string json);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_remove_rss_rule([MarshalAs(UnmanagedType.LPUTF8Str)] string id);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_get_logs();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sator_clear_logs();

    private static unsafe (T? Data, string? Error) Unwrap<T>(IntPtr ptr, JsonTypeInfo<FfiEnvelope<T>> typeInfo)
    {
        if (ptr == IntPtr.Zero) return (default, "Internal error reading Rust response");
        try
        {
            // Zero-copy UTF-8 span directly over native C-string memory (1 single pass, zero intermediate string/DOM)
            ReadOnlySpan<byte> utf8 = MemoryMarshal.CreateReadOnlySpanFromNullTerminated((byte*)ptr);
            if (utf8.IsEmpty) return (default, "Internal error reading Rust response");
            var env = JsonSerializer.Deserialize(utf8, typeInfo);
            if (env is null) return (default, "Internal error reading Rust response");
            if (!env.Ok) return (default, env.Error ?? "Unknown error");
            return (env.Data, null);
        }
        catch (Exception ex)
        {
            return (default, ex.Message);
        }
        finally
        {
            sator_free_string(ptr);
        }
    }

    public static (bool Ok, string? Error) Init() => Unwrap(sator_init(), SatorJsonContext.Default.FfiEnvelopeBoolean);
    public static Task<(bool Ok, string? Error)> InitAsync() => Task.Run(Init);
    public static void Shutdown() => sator_shutdown();

    /// Lightweight direct read of %LOCALAPPDATA%\Sator\settings.json (~0.1ms, zero native DLL load, zero reflection)
    /// so MainWindow can apply language & layout immediately before first paint.
    public static SatorSettingsDto LoadCachedSettingsFast()
    {
        try
        {
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Sator",
                "settings.json");
            if (!File.Exists(path)) return new SatorSettingsDto();
            var bytes = File.ReadAllBytes(path);
            return JsonSerializer.Deserialize(bytes, SatorJsonContext.Default.SatorSettingsDto) ?? new SatorSettingsDto();
        }
        catch
        {
            return new SatorSettingsDto();
        }
    }

    public static (EngineSnapshotDto? Data, string? Error) GetSnapshot() =>
        Unwrap(sator_get_snapshot(), SatorJsonContext.Default.FfiEnvelopeEngineSnapshotDto);

    public static Task<(EngineSnapshotDto? Data, string? Error)> GetSnapshotAsync() =>
        Task.Run(GetSnapshot);

    public static (TorrentDetailDto? Data, string? Error) GetTorrentDetail(ulong id) =>
        Unwrap(sator_get_torrent_detail((nuint)id), SatorJsonContext.Default.FfiEnvelopeTorrentDetailDto);

    public static Task<(TorrentDetailDto? Data, string? Error)> GetTorrentDetailAsync(ulong id) =>
        Task.Run(() => GetTorrentDetail(id));

    public static Task<(PreviewTorrentDto? Data, string? Error)> PreviewTorrentAsync(string source, bool isFilePath) =>
        Task.Run(() => Unwrap(sator_preview_torrent(source, isFilePath), SatorJsonContext.Default.FfiEnvelopePreviewTorrentDto));

    public static Task<(TorrentItemDto? Data, string? Error)> AddTorrentAsync(AddTorrentRequestDto req) =>
        Task.Run(() => Unwrap(sator_add_torrent(JsonSerializer.Serialize(req, SatorJsonContext.Default.AddTorrentRequestDto)), SatorJsonContext.Default.FfiEnvelopeTorrentItemDto));

    public static Task<(bool Ok, string? Error)> PauseTorrentAsync(ulong id) =>
        Task.Run(() => Unwrap(sator_pause_torrent((nuint)id), SatorJsonContext.Default.FfiEnvelopeBoolean));

    public static Task<(bool Ok, string? Error)> ResumeTorrentAsync(ulong id, bool force = false) =>
        Task.Run(() => Unwrap(sator_resume_torrent((nuint)id, force), SatorJsonContext.Default.FfiEnvelopeBoolean));

    public static Task<(bool Ok, string? Error)> PauseAllAsync() =>
        Task.Run(() => Unwrap(sator_pause_all(), SatorJsonContext.Default.FfiEnvelopeBoolean));

    public static Task<(bool Ok, string? Error)> ResumeAllAsync() =>
        Task.Run(() => Unwrap(sator_resume_all(), SatorJsonContext.Default.FfiEnvelopeBoolean));

    public static Task<(bool Ok, string? Error)> DeleteTorrentAsync(ulong id, bool deleteFiles) =>
        Task.Run(() => Unwrap(sator_delete_torrent((nuint)id, deleteFiles), SatorJsonContext.Default.FfiEnvelopeBoolean));

    public static Task<(bool Ok, string? Error)> UpdateOnlyFilesAsync(ulong id, IReadOnlyList<int> indices) =>
        Task.Run(() => Unwrap(sator_update_only_files((nuint)id, JsonSerializer.Serialize(indices, SatorJsonContext.Default.IReadOnlyListInt32)), SatorJsonContext.Default.FfiEnvelopeBoolean));

    public static Task<(bool Ok, string? Error)> SetTorrentLimitsAsync(TorrentLimitsRequestDto req) =>
        Task.Run(() => Unwrap(sator_set_torrent_limits(JsonSerializer.Serialize(req, SatorJsonContext.Default.TorrentLimitsRequestDto)), SatorJsonContext.Default.FfiEnvelopeBoolean));

    public static Task<(bool Ok, string? Error)> SetTorrentCategoryAsync(ulong id, string category) =>
        Task.Run(() => Unwrap(sator_set_torrent_category((nuint)id, category), SatorJsonContext.Default.FfiEnvelopeBoolean));

    public static Task<(bool Ok, string? Error)> SetTorrentTagsAsync(ulong id, IReadOnlyList<string> tags) =>
        Task.Run(() => Unwrap(sator_set_torrent_tags((nuint)id, JsonSerializer.Serialize(tags, SatorJsonContext.Default.IReadOnlyListString)), SatorJsonContext.Default.FfiEnvelopeBoolean));

    public static List<CategoryDto> UpsertCategory(CategoryDto cat)
    {
        var (data, _) = Unwrap(sator_upsert_category(JsonSerializer.Serialize(cat, SatorJsonContext.Default.CategoryDto)), SatorJsonContext.Default.FfiEnvelopeListCategoryDto);
        return data ?? new List<CategoryDto>();
    }

    public static List<CategoryDto> RemoveCategory(string name)
    {
        var (data, _) = Unwrap(sator_remove_category(name), SatorJsonContext.Default.FfiEnvelopeListCategoryDto);
        return data ?? new List<CategoryDto>();
    }

    public static List<string> AddTag(string tag)
    {
        var (data, _) = Unwrap(sator_add_tag(tag), SatorJsonContext.Default.FfiEnvelopeListString);
        return data ?? new List<string>();
    }

    public static List<string> RemoveTag(string tag)
    {
        var (data, _) = Unwrap(sator_remove_tag(tag), SatorJsonContext.Default.FfiEnvelopeListString);
        return data ?? new List<string>();
    }

    public static Task<(bool Ok, string? Error)> MoveQueueAsync(ulong id, string direction) =>
        Task.Run(() => Unwrap(sator_move_queue((nuint)id, direction), SatorJsonContext.Default.FfiEnvelopeBoolean));

    public static Task<(bool Ok, string? Error)> AddTrackerAsync(ulong id, string url) =>
        Task.Run(() => Unwrap(sator_add_tracker((nuint)id, url), SatorJsonContext.Default.FfiEnvelopeBoolean));

    public static Task<(bool Ok, string? Error)> EditTrackerAsync(ulong id, string oldUrl, string newUrl) =>
        Task.Run(() => Unwrap(sator_edit_tracker((nuint)id, oldUrl, newUrl), SatorJsonContext.Default.FfiEnvelopeBoolean));

    public static Task<(bool Ok, string? Error)> RemoveTrackerAsync(ulong id, string url) =>
        Task.Run(() => Unwrap(sator_remove_tracker((nuint)id, url), SatorJsonContext.Default.FfiEnvelopeBoolean));

    public static Task<(int Count, string? Error)> ApplyDefaultTrackersToAllAsync() =>
        Task.Run(() => Unwrap(sator_apply_default_trackers(), SatorJsonContext.Default.FfiEnvelopeInt32));

    public static Task<(bool Ok, string? Error)> RenameTorrentAsync(ulong id, string newName) =>
        Task.Run(() => Unwrap(sator_rename_torrent((nuint)id, newName), SatorJsonContext.Default.FfiEnvelopeBoolean));

    public static Task<(CreateTorrentResponseDto? Data, string? Error)> CreateTorrentAsync(CreateTorrentRequestDto req) =>
        Task.Run(() => Unwrap(sator_create_torrent(JsonSerializer.Serialize(req, SatorJsonContext.Default.CreateTorrentRequestDto)), SatorJsonContext.Default.FfiEnvelopeCreateTorrentResponseDto));

    public static SatorSettingsDto GetSettings()
    {
        var (data, _) = Unwrap(sator_get_settings(), SatorJsonContext.Default.FfiEnvelopeSatorSettingsDto);
        return data ?? new SatorSettingsDto();
    }

    public static Task<SatorSettingsDto> GetSettingsAsync() => Task.Run(GetSettings);

    public static SatorSettingsDto SaveSettings(SatorSettingsDto settings)
    {
        var (data, _) = Unwrap(sator_set_settings(JsonSerializer.Serialize(settings, SatorJsonContext.Default.SatorSettingsDto)), SatorJsonContext.Default.FfiEnvelopeSatorSettingsDto);
        return data ?? settings;
    }

    public static Task<SatorSettingsDto> SaveSettingsAsync(SatorSettingsDto settings) =>
        Task.Run(() => SaveSettings(settings));

    public static SatorSettingsDto ToggleAltSpeed()
    {
        var (data, _) = Unwrap(sator_toggle_alt_speed(), SatorJsonContext.Default.FfiEnvelopeSatorSettingsDto);
        return data ?? GetSettings();
    }

    public static RssStateDto GetRssState()
    {
        var (data, _) = Unwrap(sator_get_rss_state(), SatorJsonContext.Default.FfiEnvelopeRssStateDto);
        return data ?? new RssStateDto(new List<RssFeedDto>(), new List<RssRuleDto>());
    }

    public static Task<RssStateDto> GetRssStateAsync() => Task.Run(GetRssState);

    public static Task<(RssFeedDto? Data, string? Error)> AddRssFeedAsync(string url) =>
        Task.Run(() => Unwrap(sator_add_rss_feed(url), SatorJsonContext.Default.FfiEnvelopeRssFeedDto));

    public static void RemoveRssFeed(string id) => Unwrap(sator_remove_rss_feed(id), SatorJsonContext.Default.FfiEnvelopeBoolean);

    public static Task<List<RssFeedDto>> RefreshAllRssAsync() =>
        Task.Run(() => Unwrap(sator_refresh_all_rss(), SatorJsonContext.Default.FfiEnvelopeListRssFeedDto).Data ?? new List<RssFeedDto>());

    public static List<RssRuleDto> UpsertRssRule(RssRuleDto rule) =>
        Unwrap(sator_upsert_rss_rule(JsonSerializer.Serialize(rule, SatorJsonContext.Default.RssRuleDto)), SatorJsonContext.Default.FfiEnvelopeListRssRuleDto).Data ?? new List<RssRuleDto>();

    public static List<RssRuleDto> RemoveRssRule(string id) =>
        Unwrap(sator_remove_rss_rule(id), SatorJsonContext.Default.FfiEnvelopeListRssRuleDto).Data ?? new List<RssRuleDto>();

    public static List<LogEntryDto> GetLogs() =>
        Unwrap(sator_get_logs(), SatorJsonContext.Default.FfiEnvelopeListLogEntryDto).Data ?? new List<LogEntryDto>();

    public static Task<List<LogEntryDto>> GetLogsAsync() => Task.Run(GetLogs);

    public static void ClearLogs() => Unwrap(sator_clear_logs(), SatorJsonContext.Default.FfiEnvelopeBoolean);
}

/// Defense-in-depth UI-side guard against duplicate or startup completion notifications.
/// Ensures torrents already completed before launch (or finishing startup hash checks at 100%)
/// never re-trigger completion notifications, while genuine in-session completions notify once.
public sealed class CompletionNotificationTracker
{
    private readonly HashSet<string> _knownCompletedHashes = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _notifiedKeys = new(StringComparer.OrdinalIgnoreCase);
    private bool _hydrated;

    public IReadOnlyList<string> CollectNewNotifications(EngineSnapshotDto snapshot)
    {
        var toNotify = new List<string>();
        var currentHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!_hydrated)
        {
            _hydrated = true;
            foreach (var t in snapshot.Torrents)
            {
                currentHashes.Add(t.InfoHash);
                if (t.Finished || t.CompletedUnixMs.HasValue)
                {
                    _knownCompletedHashes.Add(t.InfoHash);
                    _notifiedKeys.Add(t.InfoHash);
                }
            }
            // Never fire stale completion notifications on initial startup hydration.
            return toNotify;
        }

        var byName = new Dictionary<string, TorrentItemDto>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in snapshot.Torrents)
        {
            currentHashes.Add(t.InfoHash);
            byName[t.Name] = t;
            if (t.Finished && t.CompletedUnixMs.HasValue && !_knownCompletedHashes.Contains(t.InfoHash))
            {
                _knownCompletedHashes.Add(t.InfoHash);
            }
        }

        // Forget removed torrents so re-downloading them later notifies normally.
        _knownCompletedHashes.RemoveWhere(h => !currentHashes.Contains(h));
        _notifiedKeys.RemoveWhere(k => k.Length == 40 && !currentHashes.Contains(k));

        foreach (var name in snapshot.NewlyCompleted)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            if (byName.TryGetValue(name, out var t))
            {
                _knownCompletedHashes.Add(t.InfoHash);
                if (_notifiedKeys.Add(t.InfoHash))
                    toNotify.Add(name);
            }
            else if (_notifiedKeys.Add(name))
            {
                toNotify.Add(name);
            }
        }

        return toNotify;
    }
}

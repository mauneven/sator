using Sator;
using System.IO;
using Xunit;

namespace Sator.Tests;

public sealed class SatorTests
{
    [Fact]
    public void Localization_All20StoreLanguages_CompleteAndNormalized()
    {
        Assert.Equal(20, L10n.SupportedLanguages.Count);
        var keys = L10n.AllKeys;
        Assert.True(keys.Count >= 140);

        foreach (var lang in L10n.SupportedLanguages)
        {
            Assert.True(L10n.HasLanguage(lang.Code), $"Missing language table: {lang.Code}");
            var table = L10n.GetTable(lang.Code);
            foreach (var key in keys)
            {
                Assert.True(table.ContainsKey(key), $"Missing key '{key}' in '{lang.Code}'");
                Assert.False(string.IsNullOrWhiteSpace(table[key]), $"Empty value for '{key}' in '{lang.Code}'");
            }
        }

        Assert.True(L10n.IsRtl("ar"));
        Assert.False(L10n.IsRtl("en"));
        Assert.Equal("zh-TW", L10n.NormalizeLanguage("zh-Hant-TW"));
        Assert.Equal("zh-CN", L10n.NormalizeLanguage("zh_CN"));
        Assert.Equal("es", L10n.NormalizeLanguage("es-MX"));
    }

    [Fact]
    public void Formatting_BytesSpeedsEtaAndRatio_InvariantCulture()
    {
        Assert.Equal("512 B", TorrentFormatHelper.FormatBytes(512));
        Assert.Equal("1.5 KiB", TorrentFormatHelper.FormatBytes(1536));
        Assert.Equal("1.00 MiB", TorrentFormatHelper.FormatBytes(1024 * 1024));
        Assert.Equal("2.50 GiB", TorrentFormatHelper.FormatBytes((ulong)(2.5 * 1024 * 1024 * 1024)));

        Assert.Equal("0 B/s", TorrentFormatHelper.FormatSpeed(0));
        Assert.Equal("1.00 MiB/s", TorrentFormatHelper.FormatSpeed(1024 * 1024));
        Assert.Equal("∞", TorrentFormatHelper.FormatSpeedLimit(0));
        Assert.Equal("500.0 KiB/s", TorrentFormatHelper.FormatSpeedLimit(500));

        Assert.Equal("∞", TorrentFormatHelper.FormatEta(120, finished: true, paused: false));
        Assert.Equal("2m 05s", TorrentFormatHelper.FormatEta(125, finished: false, paused: false));
        Assert.Equal("1h 01m", TorrentFormatHelper.FormatEta(3660, finished: false, paused: false));

        Assert.Equal("1.25", TorrentFormatHelper.FormatRatio(1.25));
        Assert.Equal("tracker.opentrackr.org", TorrentFormatHelper.ExtractTrackerHost("udp://tracker.opentrackr.org:1337/announce"));
        Assert.True(TorrentFormatHelper.IsMagnetOrTorrentSource("magnet:?xt=urn:btih:0123456789abcdef0123456789abcdef01234567"));
        Assert.True(TorrentFormatHelper.IsMagnetOrTorrentSource("ubuntu.torrent"));
        Assert.False(TorrentFormatHelper.IsMagnetOrTorrentSource("random text"));
    }

    [Fact]
    public void Personalization_NormalizationAndSupporterGating()
    {
        var invalid = new PersonalizationState("invalid", "bad", "nope", "weird", "wrong", "giant", false);
        var norm = invalid.Normalize();
        Assert.Equal("default", norm.ThemeMode);
        Assert.Equal("mica", norm.BackdropMaterial);
        Assert.Equal("system", norm.AccentPreset);
        Assert.Equal("fluent", norm.ProgressStyle);
        Assert.Equal("fluent", norm.ChartPalette);
        Assert.Equal("compact", norm.RowDensity);
        Assert.False(norm.StatusBadges);

        var custom = new PersonalizationState("oled", "acrylic", "emerald", "glow", "neon", "comfortable", false);
        Assert.Equal(PersonalizationState.Default, PersonalizationStore.Effective(custom, isSupporter: false));
        Assert.Equal(custom, PersonalizationStore.Effective(custom, isSupporter: true));
    }

    [Fact]
    public void CompletionNotifications_NeverReNotifyStartupCompletedTorrents_AndNotifyNewOnesOnce()
    {
        static SessionStatsDto EmptySession() => new(0, 0, 0, 0, 0, true, 6881, 0, 0, 0, 1, 0, false, 0, 0, 0, 0);
        static TorrentItemDto MakeItem(ulong id, string hash, string name, string state, bool finished, ulong? completedMs) => new(
            Id: id,
            InfoHash: hash,
            Name: name,
            State: state,
            Error: null,
            TotalBytes: 1024,
            ProgressBytes: finished ? 1024UL : 512UL,
            UploadedBytes: 0,
            ProgressPct: finished ? 100.0 : 50.0,
            DownSpeedBps: 0,
            UpSpeedBps: 0,
            EtaSecs: null,
            Ratio: 0,
            PeersConnected: 0,
            PeersSeen: 0,
            PeersConnecting: 0,
            Finished: finished,
            Paused: false,
            TotalPieces: 1,
            SavePath: "C:\\Downloads",
            Category: "",
            Tags: new List<string>(),
            AddedUnixMs: 1000,
            CompletedUnixMs: completedMs,
            SeedingSeconds: 0,
            QueuePosition: 0,
            ForceStarted: false,
            DownLimitKib: 0,
            UpLimitKib: 0,
            Trackers: new List<string>(),
            MagnetUri: ""
        );

        const string oldDoneHash = "1111111111111111111111111111111111111111";
        const string activeDlHash = "2222222222222222222222222222222222222222";

        var tracker = new CompletionNotificationTracker();

        // 1. Initial startup snapshot containing an already-completed torrent (even if NewlyCompleted is non-empty)
        var initialSnap = new EngineSnapshotDto(
            TimestampUnixMs: 2000,
            Session: EmptySession(),
            Torrents: new List<TorrentItemDto>
            {
                MakeItem(1, oldDoneHash, "Old Completed ISO", "stalled_up", finished: true, completedMs: 1500),
                MakeItem(2, activeDlHash, "Active Download", "downloading", finished: false, completedMs: null)
            },
            Categories: new List<CategoryDto>(),
            Tags: new List<string>(),
            SpeedHistory: new List<SpeedSampleDto>(),
            NewlyCompleted: new List<string> { "Old Completed ISO" }
        );
        Assert.Empty(tracker.CollectNewNotifications(initialSnap));

        // 2. Subsequent snapshot where old torrent is still completed (even if spuriously echoed) -> must NOT notify
        var staleSnap = initialSnap with
        {
            TimestampUnixMs = 3000,
            NewlyCompleted = new List<string> { "Old Completed ISO" }
        };
        Assert.Empty(tracker.CollectNewNotifications(staleSnap));

        // 3. Active torrent genuinely finishes in this session -> MUST notify exactly once
        var completedSnap = new EngineSnapshotDto(
            TimestampUnixMs: 4000,
            Session: EmptySession(),
            Torrents: new List<TorrentItemDto>
            {
                MakeItem(1, oldDoneHash, "Old Completed ISO", "stalled_up", finished: true, completedMs: 1500),
                MakeItem(2, activeDlHash, "Active Download", "seeding", finished: true, completedMs: 4000)
            },
            Categories: new List<CategoryDto>(),
            Tags: new List<string>(),
            SpeedHistory: new List<SpeedSampleDto>(),
            NewlyCompleted: new List<string> { "Active Download" }
        );
        var notified = tracker.CollectNewNotifications(completedSnap);
        Assert.Single(notified);
        Assert.Equal("Active Download", notified[0]);

        // 4. Duplicate completion event for the same torrent in the same session -> suppressed
        Assert.Empty(tracker.CollectNewNotifications(completedSnap));

        // 5. Removing and later re-downloading the torrent allows notifying once again
        var removedSnap = completedSnap with
        {
            Torrents = new List<TorrentItemDto>
            {
                MakeItem(1, oldDoneHash, "Old Completed ISO", "stalled_up", finished: true, completedMs: 1500)
            },
            NewlyCompleted = new List<string>()
        };
        Assert.Empty(tracker.CollectNewNotifications(removedSnap));

        var redownloadedSnap = completedSnap with
        {
            TimestampUnixMs = 9000,
            NewlyCompleted = new List<string> { "Active Download" }
        };
        var notifiedAgain = tracker.CollectNewNotifications(redownloadedSnap);
        Assert.Single(notifiedAgain);
        Assert.Equal("Active Download", notifiedAgain[0]);
    }

    [Fact]
    public async Task CoreBridge_AddMagnetWithNullTrackersAndRealTorrentLifecycle_SucceedsEndToEnd()
    {
        var (ok, err) = CoreBridge.Init();
        Assert.True(ok, $"sator_init failed: {err}");

        // 1. Regression test: TPB-style magnet link WITH null Trackers & null Tags (previously failed with serde null error!)
        const string tpbMagnet =
            "magnet:?xt=urn:btih:DD8255ECDC7CA55FB0BBF81323D87062DB1F6D1C" +
            "&dn=Big+Buck+Bunny" +
            "&tr=udp%3A%2F%2Ftracker.opentrackr.org%3A1337%2Fannounce" +
            "&tr=wss%3A%2F%2Ftracker.openwebtorrent.com";

        var addMagnetReq = new AddTorrentRequestDto(
            Source: tpbMagnet,
            IsFilePath: false,
            SavePath: null,
            Category: "TestCat",
            Tags: null,
            Paused: true,
            OnlyFiles: null,
            Trackers: null
        );
        var (addedMagnet, magnetErr) = await CoreBridge.AddTorrentAsync(addMagnetReq);
        Assert.Null(magnetErr);
        Assert.NotNull(addedMagnet);
        Assert.Equal("Big Buck Bunny", addedMagnet!.Name);
        Assert.Equal("dd8255ecdc7ca55fb0bbf81323d87062db1f6d1c", addedMagnet.InfoHash);

        // Verify it immediately appears in snapshot and detail works
        var (snapAfterMagnet, snapErr) = CoreBridge.GetSnapshot();
        Assert.Null(snapErr);
        Assert.Contains(snapAfterMagnet!.Torrents, t => t.Id == addedMagnet.Id);

        var (magnetDetail, detailErr) = await CoreBridge.GetTorrentDetailAsync(addedMagnet.Id);
        Assert.Null(detailErr);
        Assert.NotNull(magnetDetail);
        Assert.True(magnetDetail!.Trackers.Count >= 2);

        // Verify rename + tracker edit + tracker remove work cleanly
        var (renOk, renErr) = await CoreBridge.RenameTorrentAsync(addedMagnet.Id, "Big Buck Bunny HD");
        Assert.True(renOk, $"rename failed: {renErr}");

        var (editTrOk, editTrErr) = await CoreBridge.EditTrackerAsync(
            addedMagnet.Id,
            "udp://tracker.opentrackr.org:1337/announce",
            "udp://open.stealth.si:80/announce");
        Assert.True(editTrOk, $"edit tracker failed: {editTrErr}");

        var (remTrOk, remTrErr) = await CoreBridge.RemoveTrackerAsync(addedMagnet.Id, "udp://open.stealth.si:80/announce");
        Assert.True(remTrOk, $"remove tracker failed: {remTrErr}");

        // Clean up magnet
        var (delMagOk, delMagErr) = await CoreBridge.DeleteTorrentAsync(addedMagnet.Id, false);
        Assert.True(delMagOk, $"delete magnet failed: {delMagErr}");

        // 2. Real .torrent creation -> preview (list_only) -> add paused -> detail -> delete
        var tmpDir = Path.Combine(Path.GetTempPath(), $"sator_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        try
        {
            var payloadFile = Path.Combine(tmpDir, "sample.bin");
            File.WriteAllBytes(payloadFile, new byte[64 * 1024]);
            var torrentFile = Path.Combine(tmpDir, "sample.torrent");

            var (created, createErr) = await CoreBridge.CreateTorrentAsync(new CreateTorrentRequestDto(
                SourcePath: payloadFile,
                OutputTorrentPath: torrentFile,
                Trackers: null,
                PieceLength: 32768,
                StartSeeding: false
            ));
            Assert.Null(createErr);
            Assert.NotNull(created);
            Assert.True(File.Exists(torrentFile));

            var (preview, prevErr) = await CoreBridge.PreviewTorrentAsync(torrentFile, isFilePath: true);
            Assert.Null(prevErr);
            Assert.NotNull(preview);
            Assert.Single(preview!.Files);
            Assert.Equal(64UL * 1024UL, preview.TotalBytes);

            var dlDir = Path.Combine(tmpDir, "dl");
            var (addedFile, addFileErr) = await CoreBridge.AddTorrentAsync(new AddTorrentRequestDto(
                Source: torrentFile,
                IsFilePath: true,
                SavePath: dlDir,
                Paused: true,
                Trackers: null,
                Tags: new List<string> { "e2e" }
            ));
            Assert.Null(addFileErr);
            Assert.NotNull(addedFile);
            Assert.Equal(created!.InfoHash, addedFile!.InfoHash);

            var (fileDetail, fileDetErr) = await CoreBridge.GetTorrentDetailAsync(addedFile.Id);
            Assert.Null(fileDetErr);
            Assert.NotNull(fileDetail);
            Assert.Single(fileDetail!.Files);

            var (delFileOk, delFileErr) = await CoreBridge.DeleteTorrentAsync(addedFile.Id, deleteFiles: true);
            Assert.True(delFileOk, $"delete file torrent failed: {delFileErr}");
            CoreBridge.RemoveTag("e2e");
        }
        finally
        {
            CoreBridge.RemoveTag("e2e");
            try { Directory.Delete(tmpDir, recursive: true); } catch { }
        }
    }
}

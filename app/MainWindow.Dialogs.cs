using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Sator;

public sealed partial class MainWindow
{
    private async Task<string?> PickFolderAsync()
    {
        var picker = new FolderPicker();
        InitializeWithWindow.Initialize(picker, _mainHwnd);
        picker.FileTypeFilter.Add("*");
        var folder = await picker.PickSingleFolderAsync();
        return folder?.Path;
    }

    private async Task<string?> PickTorrentFileAsync()
    {
        var picker = new FileOpenPicker();
        InitializeWithWindow.Initialize(picker, _mainHwnd);
        picker.FileTypeFilter.Add(".torrent");
        var file = await picker.PickSingleFileAsync();
        return file?.Path;
    }

    private async Task<string?> PickAnyFileAsync()
    {
        var picker = new FileOpenPicker();
        InitializeWithWindow.Initialize(picker, _mainHwnd);
        picker.FileTypeFilter.Add("*");
        var file = await picker.PickSingleFileAsync();
        return file?.Path;
    }

    private async Task<string?> PickSaveTorrentFileAsync(string suggestedName)
    {
        var picker = new FileSavePicker();
        InitializeWithWindow.Initialize(picker, _mainHwnd);
        picker.SuggestedFileName = suggestedName;
        picker.FileTypeChoices.Add("BitTorrent File", new List<string> { ".torrent" });
        var file = await picker.PickSaveFileAsync();
        return file?.Path;
    }

    private async Task ShowAddTorrentDialogAsync(string? prefillSource = null, bool isFilePath = false)
    {
        var sourceBox = new TextBox
        {
            Text = prefillSource ?? string.Empty,
            PlaceholderText = "magnet:?xt=urn:btih:...  or  https://.../file.torrent",
            AcceptsReturn = false
        };

        // Try auto-reading magnet from clipboard if nothing was prefilled
        if (string.IsNullOrWhiteSpace(prefillSource))
        {
            try
            {
                var pkg = Clipboard.GetContent();
                if (pkg.Contains(StandardDataFormats.Text))
                {
                    var clip = (await pkg.GetTextAsync()).Trim();
                    if (clip.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase))
                        sourceBox.Text = clip;
                }
            }
            catch { }
        }

        var savePathBox = new TextBox { Text = _settings.DefaultSavePath };
        var browseBtn = new Button { Content = L10n.Get("btn_browse") };
        browseBtn.Click += async (_, _) =>
        {
            var p = await PickFolderAsync();
            if (!string.IsNullOrEmpty(p)) savePathBox.Text = p;
        };
        var saveRow = new Grid { ColumnSpacing = 8 };
        saveRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        saveRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(savePathBox, 0);
        Grid.SetColumn(browseBtn, 1);
        saveRow.Children.Add(savePathBox);
        saveRow.Children.Add(browseBtn);

        var catBox = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        catBox.Items.Add(new ComboBoxItem { Content = L10n.Get("cat_none"), Tag = "" });
        foreach (var c in _snapshot?.Categories ?? new List<CategoryDto>())
            catBox.Items.Add(new ComboBoxItem { Content = c.Name, Tag = c.Name });
        catBox.SelectedIndex = 0;
        catBox.SelectionChanged += (_, _) =>
        {
            if (catBox.SelectedItem is ComboBoxItem ci && ci.Tag is string name && !string.IsNullOrEmpty(name))
            {
                var cat = _snapshot?.Categories.FirstOrDefault(x => x.Name == name);
                if (cat is not null && !string.IsNullOrWhiteSpace(cat.SavePath))
                    savePathBox.Text = cat.SavePath;
            }
        };

        var tagsBox = new TextBox { PlaceholderText = L10n.Get("dlg_tags_placeholder") };
        var startPausedChk = new CheckBox { Content = L10n.Get("dlg_start_paused"), IsChecked = _settings.StartPaused };

        var downLimBox = new NumberBox { Header = L10n.Get("dlg_down_limit"), Value = 0, Minimum = 0, Maximum = 1000000 };
        var upLimBox = new NumberBox { Header = L10n.Get("dlg_up_limit"), Value = 0, Minimum = 0, Maximum = 1000000 };
        var limRow = new Grid { ColumnSpacing = 10 };
        limRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        limRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(downLimBox, 0);
        Grid.SetColumn(upLimBox, 1);
        limRow.Children.Add(downLimBox);
        limRow.Children.Add(upLimBox);

        // Optional file preview area (populated automatically for .torrent files or via Preview button)
        var previewStatus = new TextBlock
        {
            FontSize = 11.5,
            Foreground = ThemeTextSecondaryBrush,
            Visibility = Visibility.Collapsed
        };
        var filesPanel = new StackPanel { Spacing = 3 };
        var filesScroll = new ScrollViewer
        {
            MaxHeight = 160,
            Visibility = Visibility.Collapsed,
            Content = filesPanel
        };
        var fileCheckBoxes = new List<(int Index, CheckBox Box)>();

        async Task LoadPreviewAsync()
        {
            var src = sourceBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(src)) return;
            previewStatus.Text = L10n.Get("dlg_loading_metadata");
            previewStatus.Visibility = Visibility.Visible;
            var (preview, err) = await CoreBridge.PreviewTorrentAsync(src, isFilePath && src == prefillSource);
            if (preview is null)
            {
                previewStatus.Text = err ?? "Could not inspect torrent metadata";
                return;
            }
            previewStatus.Text = $"{preview.Name} · {TorrentFormatHelper.FormatBytes(preview.TotalBytes)} · {preview.Files.Count} {L10n.Get("dlg_files_count")}";
            filesPanel.Children.Clear();
            fileCheckBoxes.Clear();
            foreach (var f in preview.Files.Take(200))
            {
                var cb = new CheckBox
                {
                    IsChecked = f.Included,
                    Content = $"{f.Name}  ({TorrentFormatHelper.FormatBytes(f.Length)})",
                    FontSize = 12
                };
                fileCheckBoxes.Add((f.Index, cb));
                filesPanel.Children.Add(cb);
            }
            filesScroll.Visibility = fileCheckBoxes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        var previewBtn = new Button { Content = L10n.Get("dlg_inspect_files") };
        previewBtn.Click += async (_, _) => await LoadPreviewAsync();

        var stack = new StackPanel { Spacing = 10, MinWidth = 480 };
        stack.Children.Add(new TextBlock { Text = isFilePath ? L10n.Get("dlg_torrent_file") : L10n.Get("dlg_magnet_or_url"), FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        stack.Children.Add(sourceBox);
        stack.Children.Add(new TextBlock { Text = L10n.Get("dlg_save_path"), FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        stack.Children.Add(saveRow);
        stack.Children.Add(new TextBlock { Text = L10n.Get("dlg_category"), FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        stack.Children.Add(catBox);
        stack.Children.Add(tagsBox);
        stack.Children.Add(limRow);
        stack.Children.Add(startPausedChk);
        stack.Children.Add(previewBtn);
        stack.Children.Add(previewStatus);
        stack.Children.Add(filesScroll);

        var dlg = new ContentDialog
        {
            Title = L10n.Get("dlg_add_title"),
            PrimaryButtonText = L10n.Get("btn_add"),
            CloseButtonText = L10n.Get("btn_cancel"),
            DefaultButton = ContentDialogButton.Primary,
            Content = new ScrollViewer { Content = stack, MaxHeight = 520 },
            RequestedTheme = EffectiveElementTheme,
            XamlRoot = RootGrid.XamlRoot
        };

        if (isFilePath && !string.IsNullOrWhiteSpace(prefillSource))
            dlg.Opened += async (_, _) => await LoadPreviewAsync();

        var result = await dlg.ShowAsync();
        if (result != ContentDialogResult.Primary) return;

        var finalSource = sourceBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(finalSource)) return;

        List<int>? onlyFiles = null;
        if (fileCheckBoxes.Count > 0)
        {
            var selected = fileCheckBoxes.Where(x => x.Box.IsChecked == true).Select(x => x.Index).ToList();
            if (selected.Count > 0 && selected.Count < fileCheckBoxes.Count)
                onlyFiles = selected;
        }

        string category = (catBox.SelectedItem as ComboBoxItem)?.Tag as string ?? string.Empty;
        var tags = tagsBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

        var req = new AddTorrentRequestDto(
            Source: finalSource,
            IsFilePath: isFilePath && finalSource == prefillSource,
            SavePath: savePathBox.Text.Trim(),
            Category: category,
            Tags: tags,
            Paused: startPausedChk.IsChecked == true,
            OnlyFiles: onlyFiles,
            Trackers: new List<string>(),
            DownLimitKib: (uint)Math.Max(0, double.IsNaN(downLimBox.Value) ? 0 : downLimBox.Value),
            UpLimitKib: (uint)Math.Max(0, double.IsNaN(upLimBox.Value) ? 0 : upLimBox.Value)
        );

        var (addedTorrent, addErr) = await CoreBridge.AddTorrentAsync(req);
        if (!string.IsNullOrWhiteSpace(addErr))
            await ShowMessageDialogAsync(L10n.Get("dlg_error_title"), addErr);
        else
        {
            if (addedTorrent is not null)
                FocusNewlyAddedTorrent(addedTorrent.Id, addedTorrent.InfoHash);
            await PollEngineAsync();
        }
    }

    private async Task ShowCreateTorrentDialogAsync()
    {
        var sourceBox = new TextBox { PlaceholderText = L10n.Get("dlg_source_placeholder") };
        var pickFileBtn = new Button { Content = L10n.Get("btn_file") };
        var pickFolderBtn = new Button { Content = L10n.Get("btn_folder") };
        pickFileBtn.Click += async (_, _) => { var p = await PickAnyFileAsync(); if (!string.IsNullOrEmpty(p)) sourceBox.Text = p; };
        pickFolderBtn.Click += async (_, _) => { var p = await PickFolderAsync(); if (!string.IsNullOrEmpty(p)) sourceBox.Text = p; };

        var srcRow = new Grid { ColumnSpacing = 6 };
        srcRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        srcRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        srcRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(sourceBox, 0);
        Grid.SetColumn(pickFileBtn, 1);
        Grid.SetColumn(pickFolderBtn, 2);
        srcRow.Children.Add(sourceBox);
        srcRow.Children.Add(pickFileBtn);
        srcRow.Children.Add(pickFolderBtn);

        var pieceBox = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        pieceBox.Items.Add(new ComboBoxItem { Content = "Auto", Tag = 0u });
        pieceBox.Items.Add(new ComboBoxItem { Content = "256 KiB", Tag = 262_144u });
        pieceBox.Items.Add(new ComboBoxItem { Content = "512 KiB", Tag = 524_288u });
        pieceBox.Items.Add(new ComboBoxItem { Content = "1 MiB", Tag = 1_048_576u });
        pieceBox.Items.Add(new ComboBoxItem { Content = "2 MiB", Tag = 2_097_152u });
        pieceBox.Items.Add(new ComboBoxItem { Content = "4 MiB", Tag = 4_194_304u });
        pieceBox.SelectedIndex = 0;

        var trackersBox = new TextBox
        {
            AcceptsReturn = true,
            Height = 84,
            TextWrapping = TextWrapping.Wrap,
            PlaceholderText = "udp://tracker.opentrackr.org:1337/announce"
        };

        var seedChk = new CheckBox { Content = L10n.Get("dlg_start_seeding"), IsChecked = true };

        var stack = new StackPanel { Spacing = 10, MinWidth = 460 };
        stack.Children.Add(new TextBlock { Text = L10n.Get("dlg_source_path"), FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        stack.Children.Add(srcRow);
        stack.Children.Add(new TextBlock { Text = L10n.Get("dlg_piece_size"), FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        stack.Children.Add(pieceBox);
        stack.Children.Add(new TextBlock { Text = L10n.Get("dlg_trackers_lines"), FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        stack.Children.Add(trackersBox);
        stack.Children.Add(seedChk);

        var dlg = new ContentDialog
        {
            Title = L10n.Get("dlg_create_title"),
            PrimaryButtonText = L10n.Get("btn_create"),
            CloseButtonText = L10n.Get("btn_cancel"),
            DefaultButton = ContentDialogButton.Primary,
            Content = stack,
            RequestedTheme = EffectiveElementTheme,
            XamlRoot = RootGrid.XamlRoot
        };

        if (await dlg.ShowAsync() != ContentDialogResult.Primary) return;

        var src = sourceBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(src)) return;

        string suggested = System.IO.Path.GetFileName(src.TrimEnd('\\', '/'));
        if (string.IsNullOrWhiteSpace(suggested)) suggested = "torrent";
        var outPath = await PickSaveTorrentFileAsync(suggested);
        if (string.IsNullOrWhiteSpace(outPath)) return;

        uint rawPiece = (pieceBox.SelectedItem as ComboBoxItem)?.Tag is uint u ? u : 0u;
        var trackers = trackersBox.Text
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        var req = new CreateTorrentRequestDto(
            SourcePath: src,
            OutputTorrentPath: outPath,
            Trackers: trackers,
            PieceLength: rawPiece > 0 ? rawPiece : null,
            StartSeeding: seedChk.IsChecked == true
        );

        var (created, err) = await CoreBridge.CreateTorrentAsync(req);
        if (created is null)
        {
            await ShowMessageDialogAsync(L10n.Get("dlg_error_title"), err ?? "Failed creating torrent");
            return;
        }

        CopyTextToClipboard(created.MagnetUri);
        await ShowMessageDialogAsync(
            L10n.Get("dlg_create_done_title"),
            $"{created.OutputTorrentPath}\n\nHash: {created.InfoHash}\n{L10n.Get("dlg_magnet_copied")}");
        await PollEngineAsync();
    }

    private async Task ShowRemoveTorrentDialogAsync(TorrentItemDto torrent)
    {
        var deleteFilesChk = new CheckBox
        {
            Content = L10n.Get("dlg_delete_files_disk"),
            IsChecked = false
        };

        if (!_settings.ConfirmOnDelete)
        {
            await CoreBridge.DeleteTorrentAsync(torrent.Id, false);
            await PollEngineAsync();
            return;
        }

        var stack = new StackPanel { Spacing = 10 };
        stack.Children.Add(new TextBlock
        {
            Text = $"{L10n.Get("dlg_remove_confirm")} \"{torrent.Name}\"?",
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(deleteFilesChk);

        var dlg = new ContentDialog
        {
            Title = L10n.Get("dlg_remove_title"),
            PrimaryButtonText = L10n.Get("btn_remove"),
            CloseButtonText = L10n.Get("btn_cancel"),
            DefaultButton = ContentDialogButton.Close,
            Content = stack,
            RequestedTheme = EffectiveElementTheme,
            XamlRoot = RootGrid.XamlRoot
        };

        if (await dlg.ShowAsync() == ContentDialogResult.Primary)
        {
            await CoreBridge.DeleteTorrentAsync(torrent.Id, deleteFilesChk.IsChecked == true);
            if (_selectedTorrentId == torrent.Id)
                _selectedTorrentId = null;
            await PollEngineAsync();
        }
    }

    private async Task ShowGlobalSpeedLimitDialogAsync()
    {
        var downBox = new NumberBox
        {
            Header = L10n.Get("set_global_down"),
            Value = _settings.GlobalDownLimitKib,
            Minimum = 0,
            Maximum = 1_000_000,
            SmallChange = 256,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact
        };
        var upBox = new NumberBox
        {
            Header = L10n.Get("set_global_up"),
            Value = _settings.GlobalUpLimitKib,
            Minimum = 0,
            Maximum = 1_000_000,
            SmallChange = 128,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact
        };

        var stack = new StackPanel { Spacing = 10, MinWidth = 340 };
        stack.Children.Add(downBox);
        stack.Children.Add(upBox);

        var dlg = new ContentDialog
        {
            Title = L10n.Get("dlg_speed_limits_title"),
            PrimaryButtonText = L10n.Get("btn_apply"),
            CloseButtonText = L10n.Get("btn_cancel"),
            DefaultButton = ContentDialogButton.Primary,
            Content = stack,
            RequestedTheme = EffectiveElementTheme,
            XamlRoot = RootGrid.XamlRoot
        };

        if (await dlg.ShowAsync() == ContentDialogResult.Primary)
        {
            uint down = (uint)Math.Max(0, double.IsNaN(downBox.Value) ? 0 : downBox.Value);
            uint up = (uint)Math.Max(0, double.IsNaN(upBox.Value) ? 0 : upBox.Value);
            _settings = CoreBridge.SaveSettings(_settings with { GlobalDownLimitKib = down, GlobalUpLimitKib = up });
            LoadSettingsIntoControls();
            await PollEngineAsync();
        }
    }

    private async Task ShowTorrentLimitsDialogAsync(TorrentItemDto torrent)
    {
        var downBox = new NumberBox { Header = L10n.Get("dlg_down_limit"), Value = torrent.DownLimitKib, Minimum = 0, Maximum = 1_000_000 };
        var upBox = new NumberBox { Header = L10n.Get("dlg_up_limit"), Value = torrent.UpLimitKib, Minimum = 0, Maximum = 1_000_000 };
        var ratioBox = new NumberBox { Header = L10n.Get("set_max_ratio"), Value = 0, Minimum = 0, Maximum = 100, SmallChange = 0.5 };

        var stack = new StackPanel { Spacing = 10, MinWidth = 340 };
        stack.Children.Add(downBox);
        stack.Children.Add(upBox);
        stack.Children.Add(ratioBox);

        var dlg = new ContentDialog
        {
            Title = torrent.Name,
            PrimaryButtonText = L10n.Get("btn_apply"),
            CloseButtonText = L10n.Get("btn_cancel"),
            DefaultButton = ContentDialogButton.Primary,
            Content = stack,
            RequestedTheme = EffectiveElementTheme,
            XamlRoot = RootGrid.XamlRoot
        };

        if (await dlg.ShowAsync() == ContentDialogResult.Primary)
        {
            double ratio = double.IsNaN(ratioBox.Value) ? 0 : ratioBox.Value;
            await CoreBridge.SetTorrentLimitsAsync(new TorrentLimitsRequestDto(
                Id: torrent.Id,
                DownLimitKib: (uint)Math.Max(0, double.IsNaN(downBox.Value) ? 0 : downBox.Value),
                UpLimitKib: (uint)Math.Max(0, double.IsNaN(upBox.Value) ? 0 : upBox.Value),
                MaxRatioOverride: ratio > 0 ? ratio : null
            ));
            await PollEngineAsync();
        }
    }

    private async Task ShowAddCategoryDialogAsync(ulong? assignToTorrentId = null)
    {
        var nameBox = new TextBox { PlaceholderText = L10n.Get("dlg_category_name") };
        var pathBox = new TextBox { PlaceholderText = _settings.DefaultSavePath };
        var browse = new Button { Content = L10n.Get("btn_browse") };
        browse.Click += async (_, _) => { var p = await PickFolderAsync(); if (!string.IsNullOrEmpty(p)) pathBox.Text = p; };
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(pathBox, 0);
        Grid.SetColumn(browse, 1);
        row.Children.Add(pathBox);
        row.Children.Add(browse);

        var stack = new StackPanel { Spacing = 10, MinWidth = 380 };
        stack.Children.Add(nameBox);
        stack.Children.Add(row);

        var dlg = new ContentDialog
        {
            Title = L10n.Get("dlg_new_category"),
            PrimaryButtonText = L10n.Get("btn_add"),
            CloseButtonText = L10n.Get("btn_cancel"),
            DefaultButton = ContentDialogButton.Primary,
            Content = stack,
            RequestedTheme = EffectiveElementTheme,
            XamlRoot = RootGrid.XamlRoot
        };

        if (await dlg.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(nameBox.Text))
        {
            var catName = nameBox.Text.Trim();
            CoreBridge.UpsertCategory(new CategoryDto(catName, pathBox.Text.Trim()));
            if (assignToTorrentId.HasValue)
                await CoreBridge.SetTorrentCategoryAsync(assignToTorrentId.Value, catName);
            await PollEngineAsync();
        }
    }

    private async Task ShowAddTagDialogAsync(TorrentItemDto? assignToTorrent = null)
    {
        var box = new TextBox { PlaceholderText = L10n.Get("dlg_tag_name") };
        var dlg = new ContentDialog
        {
            Title = L10n.Get("dlg_new_tag"),
            PrimaryButtonText = L10n.Get("btn_add"),
            CloseButtonText = L10n.Get("btn_cancel"),
            DefaultButton = ContentDialogButton.Primary,
            Content = box,
            RequestedTheme = EffectiveElementTheme,
            XamlRoot = RootGrid.XamlRoot
        };
        if (await dlg.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(box.Text))
        {
            var tagName = box.Text.Trim();
            CoreBridge.AddTag(tagName);
            if (assignToTorrent is not null)
            {
                var nextTags = assignToTorrent.Tags.ToList();
                if (!nextTags.Contains(tagName, StringComparer.OrdinalIgnoreCase))
                    nextTags.Add(tagName);
                await CoreBridge.SetTorrentTagsAsync(assignToTorrent.Id, nextTags);
            }
            await PollEngineAsync();
        }
    }

    private async Task ShowEditTorrentTagsDialogAsync(TorrentItemDto torrent)
    {
        var box = new TextBox
        {
            Text = string.Join(", ", torrent.Tags),
            PlaceholderText = L10n.Get("dlg_tags_placeholder")
        };
        var dlg = new ContentDialog
        {
            Title = L10n.Get("ctx_edit_tags"),
            PrimaryButtonText = L10n.Get("btn_apply"),
            CloseButtonText = L10n.Get("btn_cancel"),
            DefaultButton = ContentDialogButton.Primary,
            Content = box,
            RequestedTheme = EffectiveElementTheme,
            XamlRoot = RootGrid.XamlRoot
        };
        if (await dlg.ShowAsync() == ContentDialogResult.Primary)
        {
            var tags = box.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            await CoreBridge.SetTorrentTagsAsync(torrent.Id, tags);
            await PollEngineAsync();
        }
    }

    private async Task ShowAddTrackerDialogAsync(ulong torrentId)
    {
        var box = new TextBox { PlaceholderText = "udp://tracker.opentrackr.org:1337/announce" };
        var dlg = new ContentDialog
        {
            Title = L10n.Get("btn_add_tracker"),
            PrimaryButtonText = L10n.Get("btn_add"),
            CloseButtonText = L10n.Get("btn_cancel"),
            DefaultButton = ContentDialogButton.Primary,
            Content = box,
            RequestedTheme = EffectiveElementTheme,
            XamlRoot = RootGrid.XamlRoot
        };
        if (await dlg.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(box.Text))
        {
            var (_, err) = await CoreBridge.AddTrackerAsync(torrentId, box.Text.Trim());
            if (!string.IsNullOrWhiteSpace(err))
                await ShowMessageDialogAsync(L10n.Get("dlg_error_title"), err);
            else
                await RefreshSelectedDetailAsync();
        }
    }

    private async Task ShowEditTrackerDialogAsync(ulong torrentId, string currentUrl)
    {
        var box = new TextBox { Text = currentUrl, MinWidth = 400 };
        var dlg = new ContentDialog
        {
            Title = L10n.Get("dlg_edit_tracker"),
            PrimaryButtonText = L10n.Get("btn_save"),
            CloseButtonText = L10n.Get("btn_cancel"),
            DefaultButton = ContentDialogButton.Primary,
            Content = box,
            RequestedTheme = EffectiveElementTheme,
            XamlRoot = RootGrid.XamlRoot
        };
        if (await dlg.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(box.Text))
        {
            var (_, err) = await CoreBridge.EditTrackerAsync(torrentId, currentUrl, box.Text.Trim());
            if (!string.IsNullOrWhiteSpace(err))
                await ShowMessageDialogAsync(L10n.Get("dlg_error_title"), err);
            else
                await RefreshSelectedDetailAsync();
        }
    }

    private async Task ShowRenameTorrentDialogAsync(TorrentItemDto torrent)
    {
        var box = new TextBox { Text = torrent.Name, MinWidth = 380 };
        var dlg = new ContentDialog
        {
            Title = L10n.Get("ctx_rename"),
            PrimaryButtonText = L10n.Get("btn_apply"),
            CloseButtonText = L10n.Get("btn_cancel"),
            DefaultButton = ContentDialogButton.Primary,
            Content = box,
            RequestedTheme = EffectiveElementTheme,
            XamlRoot = RootGrid.XamlRoot
        };
        if (await dlg.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(box.Text))
        {
            var (_, err) = await CoreBridge.RenameTorrentAsync(torrent.Id, box.Text.Trim());
            if (!string.IsNullOrWhiteSpace(err))
                await ShowMessageDialogAsync(L10n.Get("dlg_error_title"), err);
            else
                await PollEngineAsync();
        }
    }

    private async Task ShowAddRssFeedDialogAsync()
    {
        var box = new TextBox { PlaceholderText = "https://example.org/rss.xml" };
        var dlg = new ContentDialog
        {
            Title = L10n.Get("rss_add_feed"),
            PrimaryButtonText = L10n.Get("btn_add"),
            CloseButtonText = L10n.Get("btn_cancel"),
            DefaultButton = ContentDialogButton.Primary,
            Content = box,
            RequestedTheme = EffectiveElementTheme,
            XamlRoot = RootGrid.XamlRoot
        };
        if (await dlg.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(box.Text))
        {
            var (_, err) = await CoreBridge.AddRssFeedAsync(box.Text.Trim());
            if (!string.IsNullOrWhiteSpace(err))
                await ShowMessageDialogAsync(L10n.Get("dlg_error_title"), err);
            RefreshRssPage();
        }
    }

    private async Task ShowAddRssRuleDialogAsync()
    {
        var nameBox = new TextBox { PlaceholderText = L10n.Get("rss_rule_name") };
        var mustBox = new TextBox { PlaceholderText = L10n.Get("rss_rule_must") };
        var notBox = new TextBox { PlaceholderText = L10n.Get("rss_rule_must_not") };
        var regexChk = new CheckBox { Content = L10n.Get("rss_rule_regex"), IsChecked = false };
        var catBox = new TextBox { PlaceholderText = L10n.Get("dlg_category") };

        var stack = new StackPanel { Spacing = 8, MinWidth = 380 };
        stack.Children.Add(nameBox);
        stack.Children.Add(mustBox);
        stack.Children.Add(notBox);
        stack.Children.Add(catBox);
        stack.Children.Add(regexChk);

        var dlg = new ContentDialog
        {
            Title = L10n.Get("rss_add_rule"),
            PrimaryButtonText = L10n.Get("btn_add"),
            CloseButtonText = L10n.Get("btn_cancel"),
            DefaultButton = ContentDialogButton.Primary,
            Content = stack,
            RequestedTheme = EffectiveElementTheme,
            XamlRoot = RootGrid.XamlRoot
        };

        if (await dlg.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(nameBox.Text))
        {
            CoreBridge.UpsertRssRule(new RssRuleDto(
                Id: "",
                Name: nameBox.Text.Trim(),
                Enabled: true,
                MustContain: mustBox.Text.Trim(),
                MustNotContain: notBox.Text.Trim(),
                UseRegex: regexChk.IsChecked == true,
                Category: catBox.Text.Trim(),
                SavePath: "",
                StartPaused: false,
                FeedIds: new List<string>()
            ));
            RefreshRssPage();
        }
    }

    private async Task ShowMessageDialogAsync(string title, string message)
    {
        var dlg = new ContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true },
            CloseButtonText = "OK",
            RequestedTheme = EffectiveElementTheme,
            XamlRoot = RootGrid.XamlRoot
        };
        await dlg.ShowAsync();
    }

    private static void CopyTextToClipboard(string text)
    {
        try
        {
            var dp = new DataPackage();
            dp.SetText(text);
            Clipboard.SetContent(dp);
        }
        catch { }
    }
}

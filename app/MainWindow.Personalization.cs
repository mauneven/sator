using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using Windows.Foundation;
using Windows.Graphics;
using Windows.System;
using Windows.UI;
using WinRT.Interop;

namespace Sator;

public sealed partial class MainWindow
{
    private readonly SupporterStore _supporterStore = new();
    private PersonalizationState _personalizationRaw = PersonalizationState.Default;
    private PersonalizationState _personalization = PersonalizationState.Default;
    private ResourceDictionary? _customAccentDict;
    private string? _appliedBackdropKey;
    private SolidColorBrush? _cachedAccentBrush;
    private Color _cachedAccentColor = Color.FromArgb(255, 56, 189, 248);
    private SolidColorBrush? _cachedRowSelectedLightBg;
    private SolidColorBrush? _cachedRowSelectedLightBorder;
    private SolidColorBrush? _cachedAccentPillBg;
    private SolidColorBrush? _cachedAccentFeedBg;
    private bool _hasAppliedCustomAccent;
    private bool _personalizationPreviewActive;
    private bool _supporterModalOpen;
    private bool _isUpdatingTheme;
    private bool _appearanceRebuildPending;
    private bool _appearanceBuilt;
    private bool _backdropSyncPending;
    private bool _themeChangePending;
    private SolidColorBrush? _customAccentBtnBg;
    private SolidColorBrush? _customAccentBtnFg;

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtrW(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool EnableWindow(IntPtr hWnd, bool bEnable);

    private const int GWLP_HWNDPARENT = -8;

    private void InitPersonalization(PersonalizationState? prefetched = null)
    {
        _personalizationRaw = prefetched ?? PersonalizationStore.Load();
        _personalization = PersonalizationStore.Effective(_personalizationRaw, _supporterStore.IsSupporter);
        RefreshCachedAccent();

        _supporterStore.EntitlementChanged += isSupporter =>
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (_isWindowClosed) return;
                _personalization = PersonalizationStore.Effective(_personalizationRaw, isSupporter);
                RefreshAllPersonalizationConsumers();
            });
        };

        ApplyPersonalizationVisuals();

        RootGrid.ActualThemeChanged += (_, _) =>
        {
            if (_isUpdatingTheme || _isWindowClosed) return;
            if (_themeChangePending) return;
            _themeChangePending = true;
            DispatcherQueue.TryEnqueue(() =>
            {
                _themeChangePending = false;
                if (_isWindowClosed || _isUpdatingTheme) return;
                RefreshAllPersonalizationConsumers();
            });
        };
    }

    private void StartDeferredSupporterRefresh()
    {
        _ = Task.Run(async () =>
        {
            await Task.Delay(1500).ConfigureAwait(false);
            if (_isWindowClosed) return;
            await _supporterStore.RefreshEntitlementAsync(_mainHwnd).ConfigureAwait(false);
        });
    }

    private static Color GetThemeAdaptedAccentColor(AccentPresetInfo preset, bool dark)
    {
        if (dark)
            return Color.FromArgb(255, preset.R, preset.G, preset.B);

        return preset.Id switch
        {
            "system" => Color.FromArgb(255, 2, 132, 199),
            "azure" => Color.FromArgb(255, 2, 132, 199),
            "emerald" => Color.FromArgb(255, 5, 150, 105),
            "amber" => Color.FromArgb(255, 217, 119, 6),
            "coral" => Color.FromArgb(255, 220, 38, 38),
            "violet" => Color.FromArgb(255, 124, 58, 237),
            "monochrome" => Color.FromArgb(255, 39, 39, 42),
            _ => Color.FromArgb(255, preset.R, preset.G, preset.B)
        };
    }

    private void RefreshCachedAccent()
    {
        bool dark = IsDarkTheme;
        var preset = AccentPalettes.GetPreset(_personalization.AccentPreset) ?? AccentPalettes.All[0];
        var nextColor = GetThemeAdaptedAccentColor(preset, dark);
        _cachedAccentColor = nextColor;
        _cachedAccentBrush = null;
        _cachedRowSelectedLightBg = null;
        _cachedRowSelectedLightBorder = null;
        _cachedAccentPillBg = null;
        _cachedAccentFeedBg = null;
        InvalidateTransferBrushCache();
    }

    private SolidColorBrush GetCachedRowSelectedLightBg() =>
        _cachedRowSelectedLightBg ??= new SolidColorBrush(Color.FromArgb(18, _cachedAccentColor.R, _cachedAccentColor.G, _cachedAccentColor.B));
    private SolidColorBrush GetCachedRowSelectedLightBorder() =>
        _cachedRowSelectedLightBorder ??= new SolidColorBrush(Color.FromArgb(42, _cachedAccentColor.R, _cachedAccentColor.G, _cachedAccentColor.B));
    private SolidColorBrush GetCachedAccentPillBg() =>
        _cachedAccentPillBg ??= new SolidColorBrush(Color.FromArgb(IsDarkTheme ? (byte)36 : (byte)24, _cachedAccentColor.R, _cachedAccentColor.G, _cachedAccentColor.B));
    private SolidColorBrush GetCachedAccentFeedBg() =>
        _cachedAccentFeedBg ??= new SolidColorBrush(Color.FromArgb(IsDarkTheme ? (byte)32 : (byte)22, _cachedAccentColor.R, _cachedAccentColor.G, _cachedAccentColor.B));

    private void SavePersonalizationAndApply(PersonalizationState next)
    {
        _personalizationRaw = next.Normalize();
        PersonalizationStore.Save(_personalizationRaw);
        _personalization = PersonalizationStore.Effective(_personalizationRaw, _supporterStore.IsSupporter);
        RefreshAllPersonalizationConsumers();
    }

    private void RefreshAllPersonalizationConsumers()
    {
        if (_isWindowClosed) return;
        ApplyPersonalizationVisuals();
        _lastSidebarSig = string.Empty;
        _lastFilesRenderedTorrentId = null;
        _lastDetailRefreshKey = string.Empty;
        _lastTrackersRenderSig = string.Empty;
        _lastPeersRenderSig = string.Empty;
        _lastLogSig = string.Empty;
        _lastStatusBarSig = string.Empty;
        _lastPollIdleSig = string.Empty;
        _generalKvThemeDirty = true;
        foreach (var row in _rowCache.Values)
            row.LastPatchSig = string.Empty;
        if (_snapshot is not null)
            UpdateSidebarFilters(_snapshot);
        RenderTransfers(forceRebuild: false);
        RefreshCharts();
        UpdateInspectorUi();
        if (_activePage == "rss")
            RefreshRssPage();
        else if (_activePage == "log")
            RefreshLogPage();
        ScheduleRebuildSettingsAppearance();
    }

    private void ScheduleRebuildSettingsAppearance()
    {
        if (_appearanceRebuildPending || _isWindowClosed) return;
        if (!_appearanceBuilt && _activePage != "settings") return;
        _appearanceRebuildPending = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            _appearanceRebuildPending = false;
            if (_isWindowClosed) return;
            BuildSettingsAppearanceSection();
        });
    }

    /// Applies immediately if Supporter; otherwise shows an instant REAL-TIME LIVE PREVIEW
    /// on Sator behind the independent Supporter modal and smoothly reverts if closed without unlocking.
    private async Task ApplyOrPreviewPersonalizationAsync(PersonalizationState candidate)
    {
        var normalized = candidate.Normalize();
        if (_supporterStore.IsSupporter)
        {
            SavePersonalizationAndApply(normalized);
            return;
        }

        if (_personalizationPreviewActive || _supporterModalOpen) return;
        _personalizationPreviewActive = true;

        var previous = _personalization;
        try
        {
            _personalization = normalized;
            RefreshAllPersonalizationConsumers();

            await Task.Delay(260);
            if (_isWindowClosed) return;

            bool unlocked = await ShowSupporterModalAsync();
            if (_isWindowClosed) return;

            if (unlocked && _supporterStore.IsSupporter)
            {
                SavePersonalizationAndApply(normalized);
            }
            else
            {
                _personalization = previous;
                RefreshAllPersonalizationConsumers();
            }
        }
        finally
        {
            _personalizationPreviewActive = false;
            ScheduleRebuildSettingsAppearance();
        }
    }

    private void ApplyPersonalizationVisuals()
    {
        ApplyPersonalizationBackdrop();
        ApplyPersonalizationAccent();
        UpdateNavButtonStyles();
        UpdateInspectorTabStyles();
        UpdateTitleBarCaptionColors();
    }

    private static Color MixColor(Color a, Color b, double t) => Color.FromArgb(
        255,
        (byte)Math.Clamp((int)Math.Round(a.R + (b.R - a.R) * t), 0, 255),
        (byte)Math.Clamp((int)Math.Round(a.G + (b.G - a.G) * t), 0, 255),
        (byte)Math.Clamp((int)Math.Round(a.B + (b.B - a.B) * t), 0, 255));

    private void ApplyPersonalizationAccent()
    {
        if (_customAccentDict is not null)
        {
            RootGrid.Resources.MergedDictionaries.Remove(_customAccentDict);
            _customAccentDict = null;
        }

        var preset = AccentPalettes.GetPreset(_personalization.AccentPreset);
        bool useCustom = preset is not null && preset.Id != "system";

        if (!useCustom)
        {
            _customAccentBtnBg = null;
            _customAccentBtnFg = null;
            if (_hasAppliedCustomAccent)
            {
                _hasAppliedCustomAccent = false;
                UpdateAccentButtons();
            }
            return;
        }

        _hasAppliedCustomAccent = true;
        bool isLight = !IsDarkTheme;
        var baseColor = GetThemeAdaptedAccentColor(preset!, !isLight);
        var hoverColor = isLight ? MixColor(baseColor, Colors.Black, 0.08) : MixColor(baseColor, Colors.White, 0.14);
        var pressedColor = MixColor(baseColor, Colors.Black, 0.16);
        double luma = (0.2126 * baseColor.R + 0.7152 * baseColor.G + 0.0722 * baseColor.B) / 255.0;
        var fgColor = luma > 0.58 ? Color.FromArgb(255, 16, 16, 20) : Colors.White;

        var baseBrush = new SolidColorBrush(baseColor);
        var hoverBrush = new SolidColorBrush(hoverColor);
        var pressedBrush = new SolidColorBrush(pressedColor);
        var fgBrush = new SolidColorBrush(fgColor);
        _customAccentBtnBg = baseBrush;
        _customAccentBtnFg = fgBrush;

        var dict = new ResourceDictionary
        {
            ["SystemAccentColor"] = baseColor,
            ["AccentFillColorDefaultBrush"] = baseBrush,
            ["AccentFillColorSecondaryBrush"] = hoverBrush,
            ["AccentFillColorTertiaryBrush"] = pressedBrush,
            ["AccentTextFillColorPrimaryBrush"] = baseBrush,
            ["TextOnAccentFillColorPrimaryBrush"] = fgBrush,
            ["ToggleSwitchFillOn"] = baseBrush,
            ["ToggleSwitchFillOnPointerOver"] = hoverBrush,
            ["ToggleSwitchFillOnPressed"] = pressedBrush,
            ["ToggleSwitchKnobFillOn"] = fgBrush,
            ["ToggleSwitchKnobFillOnPointerOver"] = fgBrush,
            ["ToggleSwitchKnobFillOnPressed"] = fgBrush,
            ["AccentButtonBackground"] = baseBrush,
            ["AccentButtonBackgroundPointerOver"] = hoverBrush,
            ["AccentButtonBackgroundPressed"] = pressedBrush,
            ["AccentButtonForeground"] = fgBrush,
            ["AccentButtonForegroundPointerOver"] = fgBrush,
            ["AccentButtonForegroundPressed"] = fgBrush,
            ["TextControlBorderBrushFocused"] = baseBrush,
        };
        _customAccentDict = dict;
        RootGrid.Resources.MergedDictionaries.Add(dict);
        UpdateAccentButtons();
    }

    private void UpdateAccentButtons()
    {
        ApplyAccentToButton(AddMagnetBtn);
        if (_emptyStateLoaded) ApplyAccentToButton(EmptyAddMagnetBtn);
        if (_inspectorContentLoaded) ApplyAccentToButton(FilesApplyBtn);
        if (_rssPageLoaded) ApplyAccentToButton(RssAddFeedBtn);
        if (_settingsPageLoaded) ApplyAccentToButton(SaveSettingsBtn);
    }

    private void ApplyAccentToButton(Button? btn)
    {
        if (btn is null) return;
        if (_customAccentBtnBg is not null && _customAccentBtnFg is not null)
        {
            btn.Background = _customAccentBtnBg;
            btn.Foreground = _customAccentBtnFg;
        }
        else
        {
            btn.ClearValue(Control.BackgroundProperty);
            btn.ClearValue(Control.ForegroundProperty);
        }
    }

    private string ComputeDesiredBackdropKey()
    {
        if (_personalization.ThemeMode == "oled")
            return "oled_solid";
        return $"mat_{_personalization.BackdropMaterial}_{(IsDarkTheme ? "dark" : "light")}";
    }

    private void ScheduleBackdropSync()
    {
        string desiredKey = ComputeDesiredBackdropKey();
        if (_appliedBackdropKey == desiredKey || _backdropSyncPending || _isWindowClosed)
            return;

        _backdropSyncPending = true;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            _backdropSyncPending = false;
            if (_isWindowClosed) return;

            string latestKey = ComputeDesiredBackdropKey();
            if (_appliedBackdropKey == latestKey) return;
            _appliedBackdropKey = latestKey;

            if (_personalization.ThemeMode == "oled")
            {
                SystemBackdrop = null;
                return;
            }

            string mat = _personalization.BackdropMaterial;
            SystemBackdrop = mat switch
            {
                "mica_alt" when MicaController.IsSupported() => new MicaBackdrop { Kind = MicaKind.BaseAlt },
                "acrylic" when DesktopAcrylicController.IsSupported() => new DesktopAcrylicBackdrop(),
                "solid" => null,
                _ => MicaController.IsSupported() ? new MicaBackdrop { Kind = MicaKind.Base } : new DesktopAcrylicBackdrop()
            };
        });
    }

    private void ApplyPersonalizationBackdrop()
    {
        if (_isWindowClosed) return;
        bool isOled = _personalization.ThemeMode == "oled";
        ElementTheme targetTheme = isOled ? ElementTheme.Dark : ElementTheme.Default;

        _isUpdatingTheme = true;
        try
        {
            if (RootGrid.RequestedTheme != targetTheme)
                RootGrid.RequestedTheme = targetTheme;

            RefreshCachedAccent();
            ApplyThemeBrushesToChrome();
            UpdateTitleBarCaptionColors();
        }
        finally
        {
            _isUpdatingTheme = false;
        }

        ScheduleBackdropSync();
    }

    private (Color Down, Color Up) GetSpeedChartColors(string? paletteOverride = null)
    {
        string palette = paletteOverride ?? _personalization.ChartPalette;
        if (!IsDarkTheme)
        {
            return palette switch
            {
                "thermal" => (Color.FromArgb(255, 234, 88, 12), Color.FromArgb(255, 217, 119, 6)),
                "neon" => (Color.FromArgb(255, 8, 145, 178), Color.FromArgb(255, 147, 51, 234)),
                "mono" => (Color.FromArgb(255, 30, 41, 59), Color.FromArgb(255, 100, 116, 139)),
                _ => (Color.FromArgb(255, 2, 132, 199), Color.FromArgb(255, 5, 150, 105))
            };
        }

        var (d, u) = ChartPalettes.GetSpeedColors(palette);
        return (Color.FromArgb(255, d.R, d.G, d.B), Color.FromArgb(255, u.R, u.G, u.B));
    }

    private SolidColorBrush GetActiveAccentBrush() => _cachedAccentBrush ??= new SolidColorBrush(_cachedAccentColor);
    private Color GetActiveAccentColor() => _cachedAccentColor;
    private bool IsCompactDensity => _personalization.RowDensity == "compact";
    private bool ShowColoredStatusBadges => _personalization.StatusBadges;
    private string ActiveProgressStyle => _personalization.ProgressStyle;

    private void BuildSettingsAppearanceSection()
    {
        if (_isWindowClosed || !_settingsPageLoaded || SettingsAppearanceHost is null) return;
        _appearanceBuilt = true;
        SettingsAppearanceHost.Children.Clear();
        bool unlocked = _supporterStore.IsSupporter;
        bool dark = IsDarkTheme;
        var active = _personalization;
        var accentColor = _cachedAccentColor;

        SettingsAppearanceHost.Children.Add(new TextBlock
        {
            Text = L10n.Get("pers_title"),
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeTextPrimaryBrush
        });

        // 1. Sator Supporter Banner
        var banner = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 12, 14, 12),
            Background = new SolidColorBrush(Color.FromArgb(dark ? (byte)24 : (byte)16, accentColor.R, accentColor.G, accentColor.B)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(dark ? (byte)72 : (byte)54, accentColor.R, accentColor.G, accentColor.B)),
            BorderThickness = new Thickness(1)
        };
        var bGrid = new Grid { ColumnSpacing = 14 };
        bGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var bText = new StackPanel { Spacing = 4 };
        bText.Children.Add(new TextBlock
        {
            Text = unlocked ? L10n.Get("pers_unlocked_status") : L10n.Get("pers_supporter_badge"),
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = unlocked ? ThemeGreenBrush : ThemeTextPrimaryBrush
        });
        bText.Children.Add(new TextBlock
        {
            Text = L10n.Get("pers_supporter_desc"),
            FontSize = 12,
            Foreground = ThemeTextSecondaryBrush,
            TextWrapping = TextWrapping.Wrap
        });
        Grid.SetColumn(bText, 0);
        bGrid.Children.Add(bText);

        if (!unlocked)
        {
            var unlockBtn = new Button
            {
                Content = $"{L10n.Get("pers_unlock_btn")} ({_supporterStore.FormattedPrice})",
                Style = (Style)Application.Current.Resources["AccentButtonStyle"],
                VerticalAlignment = VerticalAlignment.Center
            };
            if (_customAccentBtnBg is not null && _customAccentBtnFg is not null)
            {
                unlockBtn.Background = _customAccentBtnBg;
                unlockBtn.Foreground = _customAccentBtnFg;
            }
            unlockBtn.Click += async (_, _) =>
            {
                if (await ShowSupporterModalAsync() && _supporterStore.IsSupporter)
                {
                    _personalization = PersonalizationStore.Effective(_personalizationRaw, true);
                    RefreshAllPersonalizationConsumers();
                }
            };
            Grid.SetColumn(unlockBtn, 1);
            bGrid.Children.Add(unlockBtn);
        }
        banner.Child = bGrid;
        SettingsAppearanceHost.Children.Add(banner);

        // 2. Theme Mode — Visual Preview Tiles (always clickable for instant Live Preview!)
        var themeGrid = new Grid { ColumnSpacing = 8 };
        themeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        themeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var sysTile = MakeVisualTile(
            BuildThemePreview(isOled: false),
            L10n.Get("pers_theme_default"),
            active.ThemeMode != "oled",
            accentColor,
            dark,
            async () =>
            {
                if (_personalization.ThemeMode != "default")
                    await ApplyOrPreviewPersonalizationAsync(_personalization with { ThemeMode = "default" });
            });
        var oledTile = MakeVisualTile(
            BuildThemePreview(isOled: true),
            L10n.Get("pers_theme_oled"),
            active.ThemeMode == "oled",
            accentColor,
            dark,
            async () =>
            {
                if (_personalization.ThemeMode != "oled")
                    await ApplyOrPreviewPersonalizationAsync(_personalization with { ThemeMode = "oled" });
            });
        Grid.SetColumn(sysTile, 0);
        Grid.SetColumn(oledTile, 1);
        themeGrid.Children.Add(sysTile);
        themeGrid.Children.Add(oledTile);
        SettingsAppearanceHost.Children.Add(MakeAppearanceSection(L10n.Get("pers_theme_mode"), themeGrid));

        // 3. Window Material — 4 Visual Surface Tiles
        var matGrid = new Grid { ColumnSpacing = 8 };
        (string Id, string Key)[] materials =
        {
            ("mica", "pers_backdrop_mica"),
            ("mica_alt", "pers_backdrop_mica_alt"),
            ("acrylic", "pers_backdrop_acrylic"),
            ("solid", "pers_backdrop_solid"),
        };
        for (int i = 0; i < materials.Length; i++)
        {
            matGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var (id, key) = materials[i];
            var tile = MakeVisualTile(
                BuildMaterialPreview(id, accentColor, dark),
                L10n.Get(key),
                active.BackdropMaterial == id,
                accentColor,
                dark,
                async () =>
                {
                    if (_personalization.BackdropMaterial != id)
                        await ApplyOrPreviewPersonalizationAsync(_personalization with { BackdropMaterial = id });
                });
            Grid.SetColumn(tile, i);
            matGrid.Children.Add(tile);
        }
        SettingsAppearanceHost.Children.Add(MakeAppearanceSection(L10n.Get("pers_backdrop"), matGrid));

        // 4. Accent Color Swatches (dark #18181B selection ring in Light Mode, crisp white in Dark/OLED)
        var swatchBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        var ringColor = dark ? Colors.White : Color.FromArgb(255, 24, 24, 27);
        var idleRingColor = dark ? Color.FromArgb(48, 255, 255, 255) : Color.FromArgb(36, 0, 0, 0);
        foreach (var preset in AccentPalettes.All)
        {
            bool selected = preset.Id == active.AccentPreset;
            var fill = GetThemeAdaptedAccentColor(preset, dark);
            double luma = (0.2126 * fill.R + 0.7152 * fill.G + 0.0722 * fill.B) / 255.0;

            var innerDot = new Grid
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(fill)
            };
            if (selected)
            {
                innerDot.Children.Add(new FontIcon
                {
                    Glyph = "\uE73E",
                    FontSize = 11,
                    Foreground = new SolidColorBrush(luma > 0.58 ? Color.FromArgb(255, 18, 18, 22) : Colors.White),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            var swBtn = new Button
            {
                Width = 30,
                Height = 30,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(15),
                Background = _brushTransparent,
                BorderThickness = new Thickness(selected ? 2 : 1),
                BorderBrush = new SolidColorBrush(selected ? ringColor : idleRingColor),
                Content = innerDot,
                Tag = preset.Id
            };
            ToolTipService.SetToolTip(swBtn, L10n.Get(preset.LocalizationKey));
            swBtn.Click += async (sender, _) =>
            {
                if (sender is Button b && b.Tag is string id && id != _personalization.AccentPreset)
                    await ApplyOrPreviewPersonalizationAsync(_personalization with { AccentPreset = id });
            };
            swatchBar.Children.Add(swBtn);
        }
        SettingsAppearanceHost.Children.Add(MakeSettingsRow(L10n.Get("pers_accent"), swatchBar));

        // 5. Progress Bar Style — 4 Visual Progress Preview Tiles
        var progGrid = new Grid { ColumnSpacing = 8 };
        (string Id, string Key)[] progStyles =
        {
            ("fluent", "pers_prog_fluent"),
            ("glow", "pers_prog_glow"),
            ("minimal", "pers_prog_minimal"),
            ("segmented", "pers_prog_segmented"),
        };
        for (int i = 0; i < progStyles.Length; i++)
        {
            progGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var (id, key) = progStyles[i];
            var tile = MakeVisualTile(
                BuildProgressStylePreview(id, accentColor, dark),
                L10n.Get(key),
                active.ProgressStyle == id,
                accentColor,
                dark,
                async () =>
                {
                    if (_personalization.ProgressStyle != id)
                        await ApplyOrPreviewPersonalizationAsync(_personalization with { ProgressStyle = id });
                });
            Grid.SetColumn(tile, i);
            progGrid.Children.Add(tile);
        }
        SettingsAppearanceHost.Children.Add(MakeAppearanceSection(L10n.Get("pers_prog_style"), progGrid));

        // 6. Speed Graph Palette — 4 Dual-Color Swatch Tiles
        var palGrid = new Grid { ColumnSpacing = 8 };
        (string Id, string Key)[] palettes =
        {
            ("fluent", "pers_palette_fluent"),
            ("thermal", "pers_palette_thermal"),
            ("neon", "pers_palette_neon"),
            ("mono", "pers_palette_mono"),
        };
        for (int i = 0; i < palettes.Length; i++)
        {
            palGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var (id, key) = palettes[i];
            var tile = MakeVisualTile(
                BuildChartPalettePreview(id),
                L10n.Get(key),
                active.ChartPalette == id,
                accentColor,
                dark,
                async () =>
                {
                    if (_personalization.ChartPalette != id)
                        await ApplyOrPreviewPersonalizationAsync(_personalization with { ChartPalette = id });
                });
            Grid.SetColumn(tile, i);
            palGrid.Children.Add(tile);
        }
        SettingsAppearanceHost.Children.Add(MakeAppearanceSection(L10n.Get("pers_chart_palette"), palGrid));

        // 7. Transfer Row Density — 2 Visual Density Tiles
        var densGrid = new Grid { ColumnSpacing = 8 };
        densGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        densGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var compactTile = MakeVisualTile(
            BuildDensityPreview(comfortable: false, dark),
            L10n.Get("pers_density_compact"),
            active.RowDensity != "comfortable",
            accentColor,
            dark,
            async () =>
            {
                if (_personalization.RowDensity != "compact")
                    await ApplyOrPreviewPersonalizationAsync(_personalization with { RowDensity = "compact" });
            });
        var comfyTile = MakeVisualTile(
            BuildDensityPreview(comfortable: true, dark),
            L10n.Get("pers_density_comfortable"),
            active.RowDensity == "comfortable",
            accentColor,
            dark,
            async () =>
            {
                if (_personalization.RowDensity != "comfortable")
                    await ApplyOrPreviewPersonalizationAsync(_personalization with { RowDensity = "comfortable" });
            });
        Grid.SetColumn(compactTile, 0);
        Grid.SetColumn(comfyTile, 1);
        densGrid.Children.Add(compactTile);
        densGrid.Children.Add(comfyTile);
        SettingsAppearanceHost.Children.Add(MakeAppearanceSection(L10n.Get("pers_density"), densGrid));

        // 8. Colored Status Badges Toggle
        var badgeToggle = new ToggleSwitch
        {
            IsOn = active.StatusBadges,
            OnContent = "",
            OffContent = "",
            MinWidth = 0
        };
        badgeToggle.Toggled += async (_, _) =>
        {
            if (badgeToggle.IsOn != _personalization.StatusBadges)
                await ApplyOrPreviewPersonalizationAsync(_personalization with { StatusBadges = badgeToggle.IsOn });
        };
        SettingsAppearanceHost.Children.Add(MakeSettingsRow(L10n.Get("pers_status_badges"), badgeToggle));
    }

    private async Task<bool> ShowSupporterModalAsync()
    {
        if (_supporterModalOpen) return false;
        _supporterModalOpen = true;
        bool unlockedInDialog = false;

        try
        {
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var modal = new Window { Title = L10n.Get("pers_supporter_badge") };

            IntPtr modalHwnd = WindowNative.GetWindowHandle(modal);
            var modalWindowId = Win32Interop.GetWindowIdFromWindow(modalHwnd);
            var modalAppWin = AppWindow.GetFromWindowId(modalWindowId);

            // Independent native WinUI 3 dialog window with its own comfortable fixed size (620x420 DIPs)
            var presenter = OverlappedPresenter.CreateForDialog();
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            modalAppWin.SetPresenter(presenter);

            string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Sator.ico");
            if (File.Exists(iconPath))
                modalAppWin.SetIcon(iconPath);

            var modalSize = DipToPx(620, 420);
            var pPos = _appWindow.Position;
            var pSz = _appWindow.Size;
            int mx = pPos.X + (pSz.Width - modalSize.Width) / 2;
            int my = pPos.Y + (pSz.Height - modalSize.Height) / 2;

            var display = DisplayArea.GetFromWindowId(_appWindow.Id, DisplayAreaFallback.Primary);
            if (display is not null)
            {
                var wa = display.WorkArea;
                mx = Math.Clamp(mx, wa.X + 16, Math.Max(wa.X + 16, wa.X + wa.Width - modalSize.Width - 16));
                my = Math.Clamp(my, wa.Y + 16, Math.Max(wa.Y + 16, wa.Y + wa.Height - modalSize.Height - 16));
            }
            modalAppWin.MoveAndResize(new RectInt32(mx, my, modalSize.Width, modalSize.Height));

            bool dark = IsDarkTheme;
            bool isOled = _personalization.ThemeMode == "oled";
            if (!isOled)
            {
                if (MicaController.IsSupported())
                    modal.SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };
                else if (DesktopAcrylicController.IsSupported())
                    modal.SystemBackdrop = new DesktopAcrylicBackdrop();
            }

            var primary = ThemeTextPrimaryBrush;
            var secondary = ThemeTextSecondaryBrush;
            var dividerBrush = ThemeDividerBrush;
            var greenBrush = ThemeGreenBrush;
            var amberBrush = ThemeAmberBrush;

            var leftPanel = new StackPanel { Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            leftPanel.Children.Add(new Image
            {
                Source = new BitmapImage(new Uri("ms-appx:///Assets/Store/Square44x44Logo.png")),
                Width = 42,
                Height = 42,
                HorizontalAlignment = HorizontalAlignment.Left
            });
            leftPanel.Children.Add(new TextBlock
            {
                Text = L10n.Get("pers_supporter_badge"),
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = primary,
                TextWrapping = TextWrapping.Wrap
            });
            leftPanel.Children.Add(new TextBlock
            {
                Text = L10n.Get("pers_supporter_desc"),
                FontSize = 12.5,
                Foreground = secondary,
                TextWrapping = TextWrapping.Wrap
            });

            var statusText = new TextBlock
            {
                FontSize = 12,
                Foreground = amberBrush,
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed
            };
            leftPanel.Children.Add(statusText);

            var buyBtn = new Button
            {
                Content = $"{L10n.Get("pers_unlock_btn")} ({_supporterStore.FormattedPrice})",
                Style = (Style)Application.Current.Resources["AccentButtonStyle"],
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            if (_customAccentBtnBg is not null && _customAccentBtnFg is not null)
            {
                buyBtn.Background = _customAccentBtnBg;
                buyBtn.Foreground = _customAccentBtnFg;
            }
            var restoreBtn = new Button
            {
                Content = "Restore Purchase",
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            leftPanel.Children.Add(buyBtn);
            leftPanel.Children.Add(restoreBtn);

            var rightPanel = new StackPanel { Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            string[] perks =
            {
                L10n.Get("pers_theme_oled"),
                $"{L10n.Get("pers_backdrop")}: {L10n.Get("pers_backdrop_mica_alt")} / {L10n.Get("pers_backdrop_acrylic")} / {L10n.Get("pers_backdrop_solid")}",
                L10n.Get("pers_accent"),
                L10n.Get("pers_prog_style"),
                L10n.Get("pers_chart_palette"),
                L10n.Get("pers_density"),
                L10n.Get("pers_status_badges")
            };
            foreach (var p in perks)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9 };
                row.Children.Add(new FontIcon { Glyph = "\uE73E", FontSize = 13, Foreground = greenBrush, VerticalAlignment = VerticalAlignment.Center });
                row.Children.Add(new TextBlock { Text = p, FontSize = 13, Foreground = primary, TextWrapping = TextWrapping.Wrap });
                rightPanel.Children.Add(row);
            }

            var twoCol = new Grid { ColumnSpacing = 22 };
            twoCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
            twoCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
            twoCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var divider = new Border
            {
                Width = 1,
                VerticalAlignment = VerticalAlignment.Stretch,
                Background = dividerBrush
            };

            Grid.SetColumn(leftPanel, 0);
            Grid.SetColumn(divider, 1);
            Grid.SetColumn(rightPanel, 2);
            twoCol.Children.Add(leftPanel);
            twoCol.Children.Add(divider);
            twoCol.Children.Add(rightPanel);

            var closeBtn = new Button
            {
                Content = L10n.Get("btn_cancel"),
                MinWidth = 96,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            closeBtn.Click += (_, _) => modal.Close();

            var modalRoot = new Grid
            {
                RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light,
                FlowDirection = L10n.IsRtl() ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
                Background = isOled ? _brushOledSurface : _brushTransparent
            };
            modalRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            modalRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            modalRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var dragArea = new Grid { Background = _brushTransparent };
            Grid.SetRow(dragArea, 0);
            modalRoot.Children.Add(dragArea);

            var bodyPad = new Grid { Padding = new Thickness(24, 4, 24, 14) };
            bodyPad.Children.Add(twoCol);
            Grid.SetRow(bodyPad, 1);
            modalRoot.Children.Add(bodyPad);

            var footerBar = new Border
            {
                Padding = new Thickness(24, 10, 24, 14),
                BorderThickness = new Thickness(0, 1, 0, 0),
                BorderBrush = dividerBrush,
                Child = closeBtn
            };
            Grid.SetRow(footerBar, 2);
            modalRoot.Children.Add(footerBar);

            modalRoot.KeyDown += (_, ke) =>
            {
                if (ke.Key == VirtualKey.Escape)
                {
                    ke.Handled = true;
                    modal.Close();
                }
            };

            modal.Content = modalRoot;
            if (AppWindowTitleBar.IsCustomizationSupported())
            {
                var tb = modalAppWin.TitleBar;
                tb.ExtendsContentIntoTitleBar = true;
                tb.ButtonBackgroundColor = Colors.Transparent;
                tb.ButtonInactiveBackgroundColor = Colors.Transparent;
                tb.ButtonForegroundColor = dark ? Color.FromArgb(255, 242, 242, 245) : Color.FromArgb(255, 24, 24, 27);
                tb.ButtonHoverForegroundColor = dark ? Colors.White : Colors.Black;
                tb.ButtonHoverBackgroundColor = dark ? Color.FromArgb(24, 255, 255, 255) : Color.FromArgb(16, 0, 0, 0);
                tb.ButtonPressedForegroundColor = dark ? Color.FromArgb(210, 255, 255, 255) : Color.FromArgb(210, 0, 0, 0);
                tb.ButtonPressedBackgroundColor = dark ? Color.FromArgb(36, 255, 255, 255) : Color.FromArgb(26, 0, 0, 0);
                tb.ButtonInactiveForegroundColor = dark ? Color.FromArgb(130, 255, 255, 255) : Color.FromArgb(120, 0, 0, 0);
                modal.SetTitleBar(dragArea);
            }

            buyBtn.Click += async (_, _) =>
            {
                buyBtn.IsEnabled = false;
                restoreBtn.IsEnabled = false;
                statusText.Visibility = Visibility.Collapsed;

                var res = await _supporterStore.PurchaseAsync(modalHwnd);
                if (res.Outcome is SupporterPurchaseOutcome.Purchased or SupporterPurchaseOutcome.AlreadyPurchased)
                {
                    unlockedInDialog = true;
                    modal.Close();
                }
                else if (res.Outcome == SupporterPurchaseOutcome.NotPackaged)
                {
                    statusText.Text = L10n.Get("pers_store_notice");
                    statusText.Visibility = Visibility.Visible;
                    buyBtn.IsEnabled = true;
                    restoreBtn.IsEnabled = true;
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(res.Message))
                    {
                        statusText.Text = res.Message;
                        statusText.Visibility = Visibility.Visible;
                    }
                    buyBtn.IsEnabled = true;
                    restoreBtn.IsEnabled = true;
                }
            };

            restoreBtn.Click += async (_, _) =>
            {
                buyBtn.IsEnabled = false;
                restoreBtn.IsEnabled = false;
                statusText.Visibility = Visibility.Collapsed;
                if (await _supporterStore.RefreshEntitlementAsync(modalHwnd))
                {
                    unlockedInDialog = true;
                    modal.Close();
                }
                else
                {
                    statusText.Text = L10n.Get("pers_store_notice");
                    statusText.Visibility = Visibility.Visible;
                    buyBtn.IsEnabled = true;
                    restoreBtn.IsEnabled = true;
                }
            };

            modal.Closed += (_, _) =>
            {
                if (_mainHwnd != IntPtr.Zero)
                {
                    EnableWindow(_mainHwnd, true);
                    SetForegroundWindow(_mainHwnd);
                }
                tcs.TrySetResult(unlockedInDialog);
            };

            if (_mainHwnd != IntPtr.Zero && modalHwnd != IntPtr.Zero)
            {
                SetWindowLongPtrW(modalHwnd, GWLP_HWNDPARENT, _mainHwnd);
                EnableWindow(_mainHwnd, false);
            }

            modal.Activate();
            await tcs.Task;
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"ShowSupporterModalAsync error: {ex.Message}");
            if (_mainHwnd != IntPtr.Zero) EnableWindow(_mainHwnd, true);
        }
        finally
        {
            _supporterModalOpen = false;
        }

        return unlockedInDialog;
    }

    private Grid MakeSettingsRow(string label, FrameworkElement control)
    {
        var g = new Grid { ColumnSpacing = 12 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var tb = new TextBlock { Text = label, FontSize = 13, Foreground = ThemeTextPrimaryBrush, VerticalAlignment = VerticalAlignment.Center };
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(tb, 0);
        Grid.SetColumn(control, 1);
        g.Children.Add(tb);
        g.Children.Add(control);
        return g;
    }

    private StackPanel MakeAppearanceSection(string label, FrameworkElement content)
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 13,
            FontWeight = FontWeights.Medium,
            Foreground = ThemeTextSecondaryBrush
        });
        panel.Children.Add(content);
        return panel;
    }

    private Button MakeVisualTile(
        UIElement preview,
        string label,
        bool selected,
        Color accentColor,
        bool dark,
        Func<Task> onClick)
    {
        var stack = new StackPanel
        {
            Spacing = 7,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        stack.Children.Add(preview);
        stack.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 11.5,
            FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = selected ? ThemeTextPrimaryBrush : ThemeTextSecondaryBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        var btn = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(8, 9, 8, 8),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(selected ? 1.5 : 1),
            BorderBrush = selected
                ? new SolidColorBrush(accentColor)
                : ThemeControlStrokeBrush,
            Background = selected
                ? new SolidColorBrush(Color.FromArgb(dark ? (byte)28 : (byte)20, accentColor.R, accentColor.G, accentColor.B))
                : ThemeControlFillBrush,
            Content = stack
        };

        btn.Click += async (_, _) => await onClick();
        return btn;
    }

    private static UIElement BuildThemePreview(bool isOled)
    {
        var box = new Border
        {
            Height = 32,
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(44, 128, 128, 128)),
            Padding = new Thickness(6, 5, 6, 5)
        };

        if (isOled)
        {
            box.Background = new SolidColorBrush(Color.FromArgb(255, 0, 0, 0));
            var bars = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            bars.Children.Add(new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(255, 28, 30, 36)) });
            bars.Children.Add(new Border { Height = 6, Width = 54, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(255, 20, 22, 28)) });
            box.Child = bars;
        }
        else
        {
            box.Background = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1),
                GradientStops =
                {
                    new GradientStop { Color = Color.FromArgb(255, 240, 243, 248), Offset = 0.0 },
                    new GradientStop { Color = Color.FromArgb(255, 220, 226, 236), Offset = 0.49 },
                    new GradientStop { Color = Color.FromArgb(255, 42, 45, 52), Offset = 0.51 },
                    new GradientStop { Color = Color.FromArgb(255, 28, 30, 36), Offset = 1.0 }
                }
            };
            box.Child = new Border
            {
                Height = 6,
                Width = 42,
                CornerRadius = new CornerRadius(3),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(140, 255, 255, 255))
            };
        }
        return box;
    }

    private static UIElement BuildMaterialPreview(string id, Color accentColor, bool dark)
    {
        var swatch = new Border
        {
            Height = 28,
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(dark ? Color.FromArgb(46, 255, 255, 255) : Color.FromArgb(30, 0, 0, 0))
        };

        if (!dark)
        {
            swatch.Background = id switch
            {
                "mica_alt" => new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(1, 1),
                    GradientStops =
                    {
                        new GradientStop { Color = Color.FromArgb(255, 226, 232, 244), Offset = 0.0 },
                        new GradientStop { Color = Color.FromArgb(255, 242, 245, 250), Offset = 1.0 }
                    }
                },
                "acrylic" => new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(1, 1),
                    GradientStops =
                    {
                        new GradientStop { Color = Color.FromArgb(140, accentColor.R, accentColor.G, accentColor.B), Offset = 0.0 },
                        new GradientStop { Color = Color.FromArgb(220, 255, 255, 255), Offset = 0.52 },
                        new GradientStop { Color = Color.FromArgb(255, 226, 232, 240), Offset = 1.0 }
                    }
                },
                "solid" => new SolidColorBrush(Color.FromArgb(255, 243, 244, 248)),
                _ => new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(1, 1),
                    GradientStops =
                    {
                        new GradientStop { Color = Color.FromArgb(255, 236, 240, 248), Offset = 0.0 },
                        new GradientStop { Color = Color.FromArgb(255, 250, 251, 253), Offset = 1.0 }
                    }
                }
            };
            return swatch;
        }

        swatch.Background = id switch
        {
            "mica_alt" => new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1),
                GradientStops =
                {
                    new GradientStop { Color = Color.FromArgb(255, 46, 52, 66), Offset = 0.0 },
                    new GradientStop { Color = Color.FromArgb(255, 26, 29, 36), Offset = 1.0 }
                }
            },
            "acrylic" => new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1),
                GradientStops =
                {
                    new GradientStop { Color = Color.FromArgb(190, accentColor.R, accentColor.G, accentColor.B), Offset = 0.0 },
                    new GradientStop { Color = Color.FromArgb(110, 255, 255, 255), Offset = 0.48 },
                    new GradientStop { Color = Color.FromArgb(150, 32, 36, 44), Offset = 1.0 }
                }
            },
            "solid" => new SolidColorBrush(Color.FromArgb(255, 34, 36, 42)),
            _ => new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1),
                GradientStops =
                {
                    new GradientStop { Color = Color.FromArgb(180, 62, 66, 78), Offset = 0.0 },
                    new GradientStop { Color = Color.FromArgb(190, 36, 38, 44), Offset = 1.0 }
                }
            }
        };
        return swatch;
    }

    private static UIElement BuildProgressStylePreview(string style, Color accentColor, bool dark)
    {
        var host = new Grid
        {
            Height = 24,
            Padding = new Thickness(4, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center
        };

        double h = style == "minimal" ? 4 : (style == "segmented" ? 8 : 6);
        double r = style == "segmented" ? 2 : h / 2.0;

        var track = new Grid
        {
            Height = h,
            CornerRadius = new CornerRadius(r),
            Background = new SolidColorBrush(dark ? Color.FromArgb(36, 255, 255, 255) : Color.FromArgb(24, 0, 0, 0)),
            VerticalAlignment = VerticalAlignment.Center
        };

        Brush fillBrush = style == "glow"
            ? new LinearGradientBrush
            {
                StartPoint = new Point(0, 0.5),
                EndPoint = new Point(1, 0.5),
                GradientStops =
                {
                    new GradientStop { Color = accentColor, Offset = 0.0 },
                    new GradientStop { Color = MixColor(accentColor, Colors.White, 0.35), Offset = 1.0 }
                }
            }
            : new SolidColorBrush(accentColor);

        track.Children.Add(new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 48,
            CornerRadius = new CornerRadius(r),
            Background = fillBrush
        });

        host.Children.Add(track);
        return host;
    }

    private UIElement BuildChartPalettePreview(string paletteId)
    {
        var (d, u) = GetSpeedChartColors(paletteId);
        var grid = new Grid { Height = 24, ColumnSpacing = 4 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var downPill = new Border
        {
            Height = 14,
            CornerRadius = new CornerRadius(4),
            VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(d)
        };
        var upPill = new Border
        {
            Height = 14,
            CornerRadius = new CornerRadius(4),
            VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(u)
        };
        Grid.SetColumn(downPill, 0);
        Grid.SetColumn(upPill, 1);
        grid.Children.Add(downPill);
        grid.Children.Add(upPill);
        return grid;
    }

    private static UIElement BuildDensityPreview(bool comfortable, bool dark)
    {
        var stack = new StackPanel
        {
            Height = 26,
            Spacing = comfortable ? 5 : 3,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(4, 0, 4, 0)
        };
        int count = comfortable ? 2 : 3;
        double h = comfortable ? 7 : 4.5;
        for (int i = 0; i < count; i++)
        {
            stack.Children.Add(new Border
            {
                Height = h,
                CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush(dark
                    ? Color.FromArgb((byte)(125 - i * 20), 186, 196, 212)
                    : Color.FromArgb((byte)(110 - i * 18), 71, 85, 105))
            });
        }
        return stack;
    }
}

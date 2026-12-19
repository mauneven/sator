using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.Storage;
using Windows.System;
using Windows.UI;
using WinRT.Interop;

namespace Sator;

public sealed partial class MainWindow : Window
{
    private readonly IntPtr _mainHwnd;
    private readonly AppWindow _appWindow;
    private readonly DispatcherTimer _pollTimer;
    private SystemTrayIcon? _tray;
    private PiecesMapControl? _piecesMap;
    private SpeedChartControl? _inspectorSpeedChart;
    private SpeedChartControl? _fullSpeedChart;
    private readonly SmoothNumberAnimator _numAnim = new();
    private readonly CompletionNotificationTracker _completionNotifications = new();

    private SatorSettingsDto _settings = new();
    private EngineSnapshotDto? _snapshot;
    private TorrentDetailDto? _selectedDetail;
    private ulong? _selectedTorrentId;
    private string? _selectedInfoHash;
    private string _activePage = "transfers";
    private string _statusFilter = "all";
    private string? _categoryFilter;
    private string? _tagFilter;
    private string? _trackerFilter;
    private string _searchQuery = string.Empty;
    private string _sortField = "queue";
    private bool _sortAsc = true;
    private string _inspectorTab = "general";
    private bool _inspectorVisible = true;
    private bool _allowClose;
    private bool _isLoadingSettings;
    private bool _isPolling;
    private string? _selectedRssFeedId;
    private string _lastRowOrderSig = string.Empty;
    private string _lastSidebarSig = string.Empty;
    private string _lastDetailRefreshKey = string.Empty;
    private string _lastTrackersRenderSig = string.Empty;
    private string _lastPeersRenderSig = string.Empty;
    private string _lastLogSig = string.Empty;
    private string _lastStatusBarSig = string.Empty;
    private string _lastPollIdleSig = string.Empty;
    private ulong _lastTrayDownBps = ulong.MaxValue;
    private ulong _lastTrayUpBps = ulong.MaxValue;
    private bool _tooltipsApplied;
    private bool _hasAppliedNonEnglish;
    private string? _lastAnimatedInspectorHash;
    private ulong? _lastFilesRenderedTorrentId;
    private int _lastFilesRenderedCount = -1;
    private readonly Dictionary<string, TransferRowRefs> _rowCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(int Index, CheckBox Box, TextBlock PctText)> _inspectorFileRows = new();
    private (TextBlock Key, TextBlock Val)[]? _generalKvRows;
    private bool _generalKvThemeDirty = true;
    private readonly IReadOnlyList<string> _startupInputs;
    private readonly Task<(bool Ok, string? Error)>? _prestartedEngineInit;
    private readonly Queue<string> _pendingExternalInputs = new();
    private Task? _engineInitTask;
    private bool _engineReady;
    private bool _settingsInitialized;
    private bool _isWindowHiddenOrMinimized;
    private bool _rootLoaded;
    private bool _isProcessingExternalQueue;
    private bool _isWindowClosed;

    // Lazy x:Load="False" subtree realization flags
    private bool _emptyStateLoaded;
    private bool _inspectorGeneralLoaded;
    private bool _inspectorTrackersLoaded;
    private bool _inspectorPeersLoaded;
    private bool _inspectorContentLoaded;
    private bool _inspectorSpeedLoaded;
    private bool _rssPageLoaded;
    private bool _speedPageLoaded;
    private bool _logPageLoaded;
    private bool _settingsPageLoaded;

    private const int SW_SHOW = 5;
    private const int SW_RESTORE = 9;
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private static readonly IntPtr HWND_NOTOPMOST = new(-2);
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_SHOWWINDOW = 0x0040;

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);

    private double GetDpiScale()
    {
        uint dpi = _mainHwnd != IntPtr.Zero ? GetDpiForWindow(_mainHwnd) : 96;
        return dpi > 0 ? dpi / 96.0 : 1.0;
    }

    private SizeInt32 DipToPx(int widthDip, int heightDip)
    {
        double scale = GetDpiScale();
        return new SizeInt32(
            (int)Math.Round(widthDip * scale),
            (int)Math.Round(heightDip * scale));
    }

    // Lazy zero-allocation theme brushes (only instantiate brushes for the active theme — avoids 40+ WinRT COM allocations before Frame 1)
    private SolidColorBrush? _brushTransparentBacking;
    private SolidColorBrush _brushTransparent => _brushTransparentBacking ??= new(Colors.Transparent);
    private SolidColorBrush? _brushBlackBacking;
    private SolidColorBrush _brushBlack => _brushBlackBacking ??= new(Colors.Black);
    private SolidColorBrush? _brushOledSurfaceBacking;
    private SolidColorBrush _brushOledSurface => _brushOledSurfaceBacking ??= new(Color.FromArgb(255, 8, 9, 12));
    private SolidColorBrush? _brushOledPanelBacking;
    private SolidColorBrush _brushOledPanel => _brushOledPanelBacking ??= new(Color.FromArgb(255, 13, 15, 20));
    private SolidColorBrush? _brushOledBorderBacking;
    private SolidColorBrush _brushOledBorder => _brushOledBorderBacking ??= new(Color.FromArgb(28, 255, 255, 255));
    private SolidColorBrush? _brushSolidDarkBacking;
    private SolidColorBrush _brushSolidDark => _brushSolidDarkBacking ??= new(Color.FromArgb(255, 22, 24, 29));
    private SolidColorBrush? _brushSolidLightBacking;
    private SolidColorBrush _brushSolidLight => _brushSolidLightBacking ??= new(Color.FromArgb(255, 243, 244, 248));
    private SolidColorBrush? _brushDarkSurfaceBacking;
    private SolidColorBrush _brushDarkSurface => _brushDarkSurfaceBacking ??= new(Color.FromArgb(180, 28, 31, 38));
    private SolidColorBrush? _brushDarkSolidSurfaceBacking;
    private SolidColorBrush _brushDarkSolidSurface => _brushDarkSolidSurfaceBacking ??= new(Color.FromArgb(255, 28, 31, 38));
    private SolidColorBrush? _brushDarkPanelBacking;
    private SolidColorBrush _brushDarkPanel => _brushDarkPanelBacking ??= new(Color.FromArgb(195, 22, 25, 31));
    private SolidColorBrush? _brushDarkBorderBacking;
    private SolidColorBrush _brushDarkBorder => _brushDarkBorderBacking ??= new(Color.FromArgb(24, 255, 255, 255));
    private SolidColorBrush? _brushLightSurfaceBacking;
    private SolidColorBrush _brushLightSurface => _brushLightSurfaceBacking ??= new(Color.FromArgb(204, 255, 255, 255));
    private SolidColorBrush? _brushLightSolidSurfaceBacking;
    private SolidColorBrush _brushLightSolidSurface => _brushLightSolidSurfaceBacking ??= new(Color.FromArgb(230, 255, 255, 255));
    private SolidColorBrush? _brushLightPanelBacking;
    private SolidColorBrush _brushLightPanel => _brushLightPanelBacking ??= new(Color.FromArgb(228, 246, 247, 251));
    private SolidColorBrush? _brushLightHeaderBgBacking;
    private SolidColorBrush _brushLightHeaderBg => _brushLightHeaderBgBacking ??= new(Color.FromArgb(10, 0, 0, 0));
    private SolidColorBrush? _brushDarkHeaderBgBacking;
    private SolidColorBrush _brushDarkHeaderBg => _brushDarkHeaderBgBacking ??= new(Color.FromArgb(10, 255, 255, 255));
    private SolidColorBrush? _brushLightBorderBacking;
    private SolidColorBrush _brushLightBorder => _brushLightBorderBacking ??= new(Color.FromArgb(20, 0, 0, 0));

    private SolidColorBrush? _brushTextPrimaryDarkBacking;
    private SolidColorBrush _brushTextPrimaryDark => _brushTextPrimaryDarkBacking ??= new(Color.FromArgb(242, 255, 255, 255));
    private SolidColorBrush? _brushTextSecondaryDarkBacking;
    private SolidColorBrush _brushTextSecondaryDark => _brushTextSecondaryDarkBacking ??= new(Color.FromArgb(179, 255, 255, 255));
    private SolidColorBrush? _brushTextTertiaryDarkBacking;
    private SolidColorBrush _brushTextTertiaryDark => _brushTextTertiaryDarkBacking ??= new(Color.FromArgb(128, 255, 255, 255));
    private SolidColorBrush? _brushTextPrimaryLightBacking;
    private SolidColorBrush _brushTextPrimaryLight => _brushTextPrimaryLightBacking ??= new(Color.FromArgb(228, 0, 0, 0));
    private SolidColorBrush? _brushTextSecondaryLightBacking;
    private SolidColorBrush _brushTextSecondaryLight => _brushTextSecondaryLightBacking ??= new(Color.FromArgb(158, 0, 0, 0));
    private SolidColorBrush? _brushTextTertiaryLightBacking;
    private SolidColorBrush _brushTextTertiaryLight => _brushTextTertiaryLightBacking ??= new(Color.FromArgb(114, 0, 0, 0));

    private SolidColorBrush? _brushControlFillDarkBacking;
    private SolidColorBrush _brushControlFillDark => _brushControlFillDarkBacking ??= new(Color.FromArgb(16, 255, 255, 255));
    private SolidColorBrush? _brushControlFillLightBacking;
    private SolidColorBrush _brushControlFillLight => _brushControlFillLightBacking ??= new(Color.FromArgb(196, 255, 255, 255));
    private SolidColorBrush? _brushControlStrokeDarkBacking;
    private SolidColorBrush _brushControlStrokeDark => _brushControlStrokeDarkBacking ??= new(Color.FromArgb(28, 255, 255, 255));
    private SolidColorBrush? _brushControlStrokeLightBacking;
    private SolidColorBrush _brushControlStrokeLight => _brushControlStrokeLightBacking ??= new(Color.FromArgb(24, 0, 0, 0));

    private SolidColorBrush? _brushProgressTrackDarkBacking;
    private SolidColorBrush _brushProgressTrackDark => _brushProgressTrackDarkBacking ??= new(Color.FromArgb(28, 255, 255, 255));
    private SolidColorBrush? _brushProgressTrackLightBacking;
    private SolidColorBrush _brushProgressTrackLight => _brushProgressTrackLightBacking ??= new(Color.FromArgb(20, 0, 0, 0));
    private SolidColorBrush? _brushCountPillDarkBacking;
    private SolidColorBrush _brushCountPillDark => _brushCountPillDarkBacking ??= new(Color.FromArgb(24, 255, 255, 255));
    private SolidColorBrush? _brushCountPillLightBacking;
    private SolidColorBrush _brushCountPillLight => _brushCountPillLightBacking ??= new(Color.FromArgb(16, 0, 0, 0));
    private SolidColorBrush? _brushInkOnBrightBacking;
    private SolidColorBrush _brushInkOnBright => _brushInkOnBrightBacking ??= new(Color.FromArgb(255, 10, 14, 20));
    private SolidColorBrush? _brushWhiteBacking;
    private SolidColorBrush _brushWhite => _brushWhiteBacking ??= new(Colors.White);

    private SolidColorBrush? _brushSkyDarkBacking;
    private SolidColorBrush _brushSkyDark => _brushSkyDarkBacking ??= new(Color.FromArgb(255, 56, 189, 248));
    private SolidColorBrush? _brushSkyLightBacking;
    private SolidColorBrush _brushSkyLight => _brushSkyLightBacking ??= new(Color.FromArgb(255, 2, 132, 199));
    private SolidColorBrush? _brushGreenDarkBacking;
    private SolidColorBrush _brushGreenDark => _brushGreenDarkBacking ??= new(Color.FromArgb(255, 52, 211, 153));
    private SolidColorBrush? _brushGreenLightBacking;
    private SolidColorBrush _brushGreenLight => _brushGreenLightBacking ??= new(Color.FromArgb(255, 5, 150, 105));
    private SolidColorBrush? _brushAmberDarkBacking;
    private SolidColorBrush _brushAmberDark => _brushAmberDarkBacking ??= new(Color.FromArgb(255, 245, 158, 11));
    private SolidColorBrush? _brushAmberLightBacking;
    private SolidColorBrush _brushAmberLight => _brushAmberLightBacking ??= new(Color.FromArgb(255, 217, 119, 6));
    private SolidColorBrush? _brushRedDarkBacking;
    private SolidColorBrush _brushRedDark => _brushRedDarkBacking ??= new(Color.FromArgb(255, 248, 113, 113));
    private SolidColorBrush? _brushRedLightBacking;
    private SolidColorBrush _brushRedLight => _brushRedLightBacking ??= new(Color.FromArgb(255, 220, 38, 38));
    private SolidColorBrush? _brushMutedDarkBacking;
    private SolidColorBrush _brushMutedDark => _brushMutedDarkBacking ??= new(Color.FromArgb(255, 148, 163, 184));
    private SolidColorBrush? _brushMutedLightBacking;
    private SolidColorBrush _brushMutedLight => _brushMutedLightBacking ??= new(Color.FromArgb(255, 100, 116, 139));

    private SolidColorBrush? _brushRowSelectedDarkBacking;
    private SolidColorBrush _brushRowSelectedDark => _brushRowSelectedDarkBacking ??= new(Color.FromArgb(22, 255, 255, 255));
    private SolidColorBrush? _brushRowHoverDarkBacking;
    private SolidColorBrush _brushRowHoverDark => _brushRowHoverDarkBacking ??= new(Color.FromArgb(11, 255, 255, 255));
    private SolidColorBrush? _brushRowHoverLightBacking;
    private SolidColorBrush _brushRowHoverLight => _brushRowHoverLightBacking ??= new(Color.FromArgb(8, 0, 0, 0));
    private SolidColorBrush? _brushRowBorderSelectedDarkBacking;
    private SolidColorBrush _brushRowBorderSelectedDark => _brushRowBorderSelectedDarkBacking ??= new(Color.FromArgb(30, 255, 255, 255));
    private SolidColorBrush? _brushNavActiveDarkBacking;
    private SolidColorBrush _brushNavActiveDark => _brushNavActiveDarkBacking ??= new(Color.FromArgb(18, 255, 255, 255));
    private SolidColorBrush? _brushNavActiveLightBacking;
    private SolidColorBrush _brushNavActiveLight => _brushNavActiveLightBacking ??= new(Color.FromArgb(13, 0, 0, 0));
    private SolidColorBrush? _brushAltSpeedBgDarkBacking;
    private SolidColorBrush _brushAltSpeedBgDark => _brushAltSpeedBgDarkBacking ??= new(Color.FromArgb(42, 245, 158, 11));
    private SolidColorBrush? _brushAltSpeedBgLightBacking;
    private SolidColorBrush _brushAltSpeedBgLight => _brushAltSpeedBgLightBacking ??= new(Color.FromArgb(28, 217, 119, 6));

    // Cached dynamic per-state row brushes (invalidated only when theme, accent, or progress style changes)
    private readonly Dictionary<(Color Color, bool Dark, bool IsGlow), Brush> _progressFillBrushCache = new();
    private readonly Dictionary<(Color Color, bool Dark), (SolidColorBrush Solid, SolidColorBrush BadgeBg)> _statusBrushCache = new();

    private void InvalidateTransferBrushCache()
    {
        _progressFillBrushCache.Clear();
        _statusBrushCache.Clear();
    }

    private Brush GetCachedProgressFillBrush(Color barColor, bool dark, bool isGlow)
    {
        var key = (barColor, dark, isGlow);
        if (_progressFillBrushCache.TryGetValue(key, out var cached))
            return cached;

        Brush created;
        if (isGlow)
        {
            var grad = new LinearGradientBrush { StartPoint = new Windows.Foundation.Point(0, 0), EndPoint = new Windows.Foundation.Point(1, 0) };
            grad.GradientStops.Add(new GradientStop { Color = Color.FromArgb(200, barColor.R, barColor.G, barColor.B), Offset = 0 });
            grad.GradientStops.Add(new GradientStop { Color = Color.FromArgb(245, barColor.R, barColor.G, barColor.B), Offset = 1 });
            created = grad;
        }
        else
        {
            created = new SolidColorBrush(Color.FromArgb(dark ? (byte)220 : (byte)235, barColor.R, barColor.G, barColor.B));
        }

        _progressFillBrushCache[key] = created;
        return created;
    }

    private (SolidColorBrush Solid, SolidColorBrush BadgeBg) GetCachedStatusBrushes(Color badgeColor, bool dark)
    {
        var key = (badgeColor, dark);
        if (_statusBrushCache.TryGetValue(key, out var cached))
            return cached;

        var pair = (
            new SolidColorBrush(badgeColor),
            new SolidColorBrush(Color.FromArgb(dark ? (byte)32 : (byte)24, badgeColor.R, badgeColor.G, badgeColor.B))
        );
        _statusBrushCache[key] = pair;
        return pair;
    }

    private bool IsSystemDarkTheme =>
        RootGrid.ActualTheme == ElementTheme.Dark
        || (RootGrid.ActualTheme == ElementTheme.Default && Application.Current.RequestedTheme == ApplicationTheme.Dark);

    private bool IsDarkTheme =>
        _personalization.ThemeMode == "oled" || IsSystemDarkTheme;

    private ElementTheme EffectiveElementTheme =>
        IsDarkTheme ? ElementTheme.Dark : ElementTheme.Light;

    private SolidColorBrush ThemeTextPrimaryBrush => IsDarkTheme ? _brushTextPrimaryDark : _brushTextPrimaryLight;
    private SolidColorBrush ThemeTextSecondaryBrush => IsDarkTheme ? _brushTextSecondaryDark : _brushTextSecondaryLight;
    private SolidColorBrush ThemeTextTertiaryBrush => IsDarkTheme ? _brushTextTertiaryDark : _brushTextTertiaryLight;
    private SolidColorBrush ThemeDividerBrush => IsDarkTheme ? _brushDarkBorder : _brushLightBorder;
    private SolidColorBrush ThemeControlFillBrush => IsDarkTheme ? _brushControlFillDark : _brushControlFillLight;
    private SolidColorBrush ThemeControlStrokeBrush => IsDarkTheme ? _brushControlStrokeDark : _brushControlStrokeLight;
    private SolidColorBrush ThemeProgressTrackBrush => IsDarkTheme ? _brushProgressTrackDark : _brushProgressTrackLight;
    private SolidColorBrush ThemeCountPillBgBrush => IsDarkTheme ? _brushCountPillDark : _brushCountPillLight;
    private SolidColorBrush ThemeSkyBrush => IsDarkTheme ? _brushSkyDark : _brushSkyLight;
    private SolidColorBrush ThemeGreenBrush => IsDarkTheme ? _brushGreenDark : _brushGreenLight;
    private SolidColorBrush ThemeAmberBrush => IsDarkTheme ? _brushAmberDark : _brushAmberLight;
    private SolidColorBrush ThemeRedBrush => IsDarkTheme ? _brushRedDark : _brushRedLight;
    private SolidColorBrush ThemeMutedBrush => IsDarkTheme ? _brushMutedDark : _brushMutedLight;

    private sealed class TransferRowRefs
    {
        public required Border Root { get; init; }
        public required Border SelectionPill { get; init; }
        public required TextBlock NameText { get; init; }
        public required TextBlock SubMetaText { get; init; }
        public required TextBlock SizeText { get; init; }
        public required Grid ProgressTrack { get; init; }
        public required Border ProgressFill { get; init; }
        public required TextBlock ProgressPctText { get; init; }
        public required Border StatusBadge { get; init; }
        public required Microsoft.UI.Xaml.Shapes.Ellipse StatusDot { get; init; }
        public required TextBlock StatusText { get; init; }
        public required TextBlock DownText { get; init; }
        public required TextBlock UpText { get; init; }
        public required TextBlock EtaText { get; init; }
        public required TextBlock RatioText { get; init; }
        public required TextBlock PeersText { get; init; }
        public double LastFraction { get; set; } = -1.0;
        public string ActiveAnimMode { get; set; } = string.Empty;
        public string LastState { get; set; } = string.Empty;
        public string LastPatchSig { get; set; } = string.Empty;
        public bool IsHovered { get; set; }
    }

    public MainWindow(
        IReadOnlyList<string>? startupInputs = null,
        Task<(bool Ok, string? Error)>? prestartedEngineInit = null)
    {
        _startupInputs = startupInputs ?? Array.Empty<string>();
        _prestartedEngineInit = prestartedEngineInit;
        InitializeComponent();

        _mainHwnd = WindowNative.GetWindowHandle(this);
        var windowId = Win32Interop.GetWindowIdFromWindow(_mainHwnd);
        _appWindow = AppWindow.GetFromWindowId(windowId);

        ConfigureWindowChrome();

        // Tabular figures on live numeric readouts so smooth animations never jitter horizontally
        Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(StatusDownText, FontNumeralAlignment.Tabular);
        Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(StatusUpText, FontNumeralAlignment.Tabular);

        // Fast source-generated local settings preload (~0.1ms, zero reflection, zero native DLL load)
        _settings = CoreBridge.LoadCachedSettingsFast();
        L10n.Lang = string.IsNullOrWhiteSpace(_settings.Language)
            ? L10n.DetectSystemLanguage()
            : _settings.Language;
        _inspectorVisible = _settings.ShowInspector;
        InspectorPane.Visibility = _inspectorVisible ? Visibility.Visible : Visibility.Collapsed;

        InitPersonalization();
        // Fast-path: XAML defaults are already exact English; skip redundant L10n dictionary init & 30+ WinRT Text writes on Frame 1
        if (L10n.Lang != "en")
        {
            _hasAppliedNonEnglish = true;
            ApplyLocalization();
        }

        _appWindow.Closing += AppWindow_Closing;
        _appWindow.Changed += AppWindow_Changed;
        Closed += (_, _) => _isWindowClosed = true;

        // Adaptive polling timer (starts once Rust engine finishes async init)
        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _pollTimer.Tick += async (_, _) => await PollEngineAsync();

        RootGrid.Loaded += (_, _) =>
        {
            if (_rootLoaded) return;
            _rootLoaded = true;

            // Attach engine completion immediately (already running in parallel since App.OnLaunched!)
            _engineInitTask = InitializeEngineAsync();

            // Defer non-frame-1 integrations cleanly to Low priority so Frame 1 paints with zero contention
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                if (_isWindowClosed) return;
                ApplyToolbarTooltips();
                InitSystemTray();
                StartDeferredSupporterRefresh();
                _ = Task.Run(() => ProtocolRegistration.EnsureRegisteredIfMissing());
            });
        };
    }

    // ==================== LAZY x:Load="False" SUBTREE REALIZATION ====================

    private void EnsureEmptyStateLoaded()
    {
        if (_emptyStateLoaded) return;
        _emptyStateLoaded = true;
        _ = RootGrid.FindName(nameof(EmptyTransfersState));
        ApplyEmptyStateLocalization();
        ApplyAccentToButton(EmptyAddMagnetBtn);
    }

    private void EnsureInspectorGeneralLoaded()
    {
        if (_inspectorGeneralLoaded) return;
        _inspectorGeneralLoaded = true;
        _ = RootGrid.FindName(nameof(InspectorGeneralView));
        _piecesMap ??= new PiecesMapControl();
        PiecesMapHost.Child = _piecesMap;
        PiecesLabel.Text = L10n.Get("gen_pieces");
    }

    private void EnsureInspectorTrackersLoaded()
    {
        if (_inspectorTrackersLoaded) return;
        _inspectorTrackersLoaded = true;
        _ = RootGrid.FindName(nameof(InspectorTrackersView));
        AddTrackerInlineBtn.Content = L10n.Get("btn_add_tracker");
        CopyMagnetInlineBtn.Content = L10n.Get("ctx_copy_magnet");
    }

    private void EnsureInspectorPeersLoaded()
    {
        if (_inspectorPeersLoaded) return;
        _inspectorPeersLoaded = true;
        _ = RootGrid.FindName(nameof(InspectorPeersView));
    }

    private void EnsureInspectorContentLoaded()
    {
        if (_inspectorContentLoaded) return;
        _inspectorContentLoaded = true;
        _ = RootGrid.FindName(nameof(InspectorContentView));
        FilesSelectAllBtn.Content = L10n.Get("btn_select_all");
        FilesSelectNoneBtn.Content = L10n.Get("btn_select_none");
        FilesApplyBtn.Content = L10n.Get("btn_apply_selection");
        ApplyAccentToButton(FilesApplyBtn);
    }

    private void EnsureInspectorSpeedLoaded()
    {
        if (_inspectorSpeedLoaded) return;
        _inspectorSpeedLoaded = true;
        _ = RootGrid.FindName(nameof(InspectorSpeedView));
        _inspectorSpeedChart ??= new SpeedChartControl();
        InspectorSpeedChartHost.Child = _inspectorSpeedChart;
    }

    private void EnsureRssPageLoaded()
    {
        if (_rssPageLoaded) return;
        _rssPageLoaded = true;
        _ = RootGrid.FindName(nameof(RssPage));
        ApplyRssPageLocalization();
        ApplyAccentToButton(RssAddFeedBtn);
    }

    private void EnsureSpeedPageLoaded()
    {
        if (_speedPageLoaded) return;
        _speedPageLoaded = true;
        _ = RootGrid.FindName(nameof(SpeedPage));
        _fullSpeedChart ??= new SpeedChartControl();
        FullSpeedChartHost.Child = _fullSpeedChart;
        Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(SpeedCardDownVal, FontNumeralAlignment.Tabular);
        Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(SpeedCardUpVal, FontNumeralAlignment.Tabular);
        ApplySpeedPageLocalization();
    }

    private void EnsureLogPageLoaded()
    {
        if (_logPageLoaded) return;
        _logPageLoaded = true;
        _ = RootGrid.FindName(nameof(LogPage));
        ApplyLogPageLocalization();
    }

    private void EnsureSettingsPageLoaded()
    {
        if (_settingsPageLoaded) return;
        _settingsPageLoaded = true;
        _ = RootGrid.FindName(nameof(SettingsPage));
        SetTrackersFeedback.Foreground = ThemeGreenBrush;
        SettingsSavedHint.Foreground = ThemeGreenBrush;
        ApplySettingsPageLocalization();
        ApplyAccentToButton(SaveSettingsBtn);
    }

    private void InitSystemTray()
    {
        if (_tray is not null || _isWindowClosed) return;
        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Sator.ico");
        _tray = new SystemTrayIcon(_mainHwnd, iconPath);
        _tray.MenuStateProvider = () => new TrayMenuState(
            _snapshot?.Session.AltSpeedActive ?? false,
            _snapshot?.Session.ActiveTorrents ?? 0,
            TorrentFormatHelper.FormatSpeed(_snapshot?.Session.DownSpeedBps ?? 0),
            TorrentFormatHelper.FormatSpeed(_snapshot?.Session.UpSpeedBps ?? 0)
        );
        _tray.OpenRequested += () => DispatcherQueue.TryEnqueue(RestoreFromTray);
        _tray.ResumeAllRequested += () => DispatcherQueue.TryEnqueue(async () => { await EnsureEngineReadyAsync(); await CoreBridge.ResumeAllAsync(); await PollEngineAsync(); });
        _tray.PauseAllRequested += () => DispatcherQueue.TryEnqueue(async () => { await EnsureEngineReadyAsync(); await CoreBridge.PauseAllAsync(); await PollEngineAsync(); });
        _tray.ToggleAltSpeedRequested += () => DispatcherQueue.TryEnqueue(ToggleAltSpeed);
        _tray.ExitRequested += () => DispatcherQueue.TryEnqueue(ExitApplication);
        _tray.SystemShutdownRequested += () => CoreBridge.Shutdown();
    }

    private async Task InitializeEngineAsync()
    {
        try
        {
            var (ok, err) = await (_prestartedEngineInit ?? CoreBridge.InitAsync());
            if (!ok)
                App.LogDiagnostic($"CoreBridge.InitAsync warning: {err}");
            if (_isWindowClosed) return;

            var loaded = await CoreBridge.GetSettingsAsync();
            if (_isWindowClosed) return;

            string prevLang = L10n.Lang;
            _settings = loaded;
            string nextLang = string.IsNullOrWhiteSpace(_settings.Language)
                ? L10n.DetectSystemLanguage()
                : _settings.Language;
            if (!string.Equals(prevLang, nextLang, StringComparison.OrdinalIgnoreCase))
            {
                L10n.Lang = nextLang;
                ApplyLocalization();
            }

            if (_inspectorVisible != _settings.ShowInspector)
            {
                _inspectorVisible = _settings.ShowInspector;
                InspectorPane.Visibility = _inspectorVisible ? Visibility.Visible : Visibility.Collapsed;
            }

            if (_settingsInitialized && _settingsPageLoaded)
                LoadSettingsIntoControls();

            _engineReady = true;
            _pollTimer.Start();
            await PollEngineAsync();
            if (_activePage == "rss") RefreshRssPage();
            else if (_activePage == "log") RefreshLogPage();

            foreach (var arg in _startupInputs)
                _pendingExternalInputs.Enqueue(arg);

            if (_pendingExternalInputs.Count > 0)
                _ = DrainExternalInputsAsync();
            else if (_settings.StartMinimized)
                HideToTray();

            // Coalesced compacting GC + OS working-set trim once startup settles
            MemoryHelper.ScheduleStartupTrim(() => _isWindowClosed);
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"InitializeEngineAsync error: {ex}");
        }
    }

    private async Task EnsureEngineReadyAsync()
    {
        if (_engineReady) return;
        if (_engineInitTask is not null)
        {
            await _engineInitTask;
            return;
        }
        await CoreBridge.InitAsync();
        _engineReady = true;
    }

    private void EnsureSettingsPagePopulated()
    {
        EnsureSettingsPageLoaded();
        if (!_settingsInitialized)
        {
            _settingsInitialized = true;
            PopulateLanguageComboBox();
            LoadSettingsIntoControls();
            BuildSettingsAppearanceSection();
            _ = RefreshStartupToggleAsync();
        }
        else
        {
            LoadSettingsIntoControls();
            if (!_appearanceBuilt)
                BuildSettingsAppearanceSection();
        }
    }

    private void AppWindow_Changed(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (_isWindowClosed || !args.DidPresenterChange && !args.DidVisibilityChange) return;
        bool minimized = sender.Presenter is OverlappedPresenter op && op.State == OverlappedPresenterState.Minimized;
        bool hiddenOrMin = !sender.IsVisible || minimized;

        if (hiddenOrMin && !_isWindowHiddenOrMinimized)
        {
            _isWindowHiddenOrMinimized = true;
            _numAnim.Clear();
            UpdateAdaptivePollInterval(_snapshot);
            MemoryHelper.TrimMemory(aggressive: true);
        }
        else if (!hiddenOrMin && _isWindowHiddenOrMinimized)
        {
            _isWindowHiddenOrMinimized = false;
            UpdateAdaptivePollInterval(_snapshot);
            if (_engineReady)
                _ = PollEngineAsync();
        }
    }

    private void UpdateAdaptivePollInterval(EngineSnapshotDto? snap)
    {
        int totalTorrents = snap?.Torrents.Count ?? 0;
        bool hasActiveDownloads = snap is not null
            && (snap.Session.DownSpeedBps > 0
                || snap.Torrents.Any(t => t.State is "downloading" or "metadata" or "checking"));
        bool hasAnyActivity = hasActiveDownloads
            || (snap is not null && snap.Session.UpSpeedBps > 0);

        TimeSpan desired;
        if (_isWindowHiddenOrMinimized)
        {
            desired = hasActiveDownloads
                ? TimeSpan.FromSeconds(3)
                : (totalTorrents == 0 ? TimeSpan.FromSeconds(30) : TimeSpan.FromSeconds(15));
        }
        else
        {
            desired = hasAnyActivity
                ? TimeSpan.FromSeconds(1)
                : (totalTorrents == 0 ? TimeSpan.FromSeconds(4) : TimeSpan.FromMilliseconds(2500));
        }

        if (_pollTimer.Interval != desired)
            _pollTimer.Interval = desired;
    }

    private void ConfigureWindowChrome()
    {
        Title = "Sator";
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBarDragRegion);

        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Sator.ico");
        if (File.Exists(iconPath))
            _appWindow.SetIcon(iconPath);

        var target = DipToPx(1160, 740);
        var minPx = DipToPx(960, 580);
        var display = DisplayArea.GetFromWindowId(_appWindow.Id, DisplayAreaFallback.Primary);
        if (display is not null)
        {
            var wa = display.WorkArea;
            int w = Math.Clamp(target.Width, Math.Min(minPx.Width, wa.Width - 32), (int)(wa.Width * 0.92));
            int h = Math.Clamp(target.Height, Math.Min(minPx.Height, wa.Height - 32), (int)(wa.Height * 0.92));
            int x = wa.X + Math.Max(0, (wa.Width - w) / 2);
            int y = wa.Y + Math.Max(0, (wa.Height - h) / 2);
            _appWindow.MoveAndResize(new RectInt32(x, y, w, h));
        }
        else
        {
            _appWindow.Resize(target);
        }

        UpdateTitleBarCaptionColors();
    }

    private void UpdateTitleBarCaptionColors()
    {
        if (_isWindowClosed || !AppWindowTitleBar.IsCustomizationSupported()) return;
        var tb = _appWindow.TitleBar;
        bool dark = IsDarkTheme;
        tb.ButtonBackgroundColor = Colors.Transparent;
        tb.ButtonInactiveBackgroundColor = Colors.Transparent;
        tb.ButtonForegroundColor = dark ? Color.FromArgb(255, 242, 242, 245) : Color.FromArgb(255, 24, 24, 27);
        tb.ButtonHoverForegroundColor = dark ? Colors.White : Colors.Black;
        tb.ButtonHoverBackgroundColor = dark ? Color.FromArgb(24, 255, 255, 255) : Color.FromArgb(16, 0, 0, 0);
        tb.ButtonPressedForegroundColor = dark ? Color.FromArgb(210, 255, 255, 255) : Color.FromArgb(210, 0, 0, 0);
        tb.ButtonPressedBackgroundColor = dark ? Color.FromArgb(36, 255, 255, 255) : Color.FromArgb(26, 0, 0, 0);
        tb.ButtonInactiveForegroundColor = dark ? Color.FromArgb(130, 255, 255, 255) : Color.FromArgb(120, 0, 0, 0);
    }

    private void ApplyThemeBrushesToChrome()
    {
        bool dark = IsDarkTheme;
        bool isOled = _personalization.ThemeMode == "oled";
        bool isSolid = _personalization.BackdropMaterial == "solid";

        if (isOled)
        {
            RootGrid.Background = _brushBlack;
            ContentSurface.Background = _brushOledSurface;
            ContentSurface.BorderBrush = _brushOledBorder;
            InspectorPane.Background = _brushOledPanel;
            StatusBarBorder.Background = _brushOledPanel;
        }
        else if (dark)
        {
            RootGrid.Background = isSolid ? _brushSolidDark : _brushTransparent;
            ContentSurface.Background = isSolid ? _brushDarkSolidSurface : _brushDarkSurface;
            ContentSurface.BorderBrush = _brushDarkBorder;
            InspectorPane.Background = _brushDarkPanel;
            StatusBarBorder.Background = _brushDarkPanel;
        }
        else
        {
            RootGrid.Background = isSolid ? _brushSolidLight : _brushTransparent;
            ContentSurface.Background = isSolid ? _brushLightSolidSurface : _brushLightSurface;
            ContentSurface.BorderBrush = _brushLightBorder;
            InspectorPane.Background = _brushLightPanel;
            StatusBarBorder.Background = _brushLightPanel;
        }

        var divider = ThemeDividerBrush;
        SidebarDivider.Background = divider;
        ColumnHeaderBorder.BorderBrush = divider;
        ColumnHeaderBorder.Background = dark ? _brushDarkHeaderBg : _brushLightHeaderBg;
        InspectorPane.BorderBrush = divider;
        InspectorTabBar.BorderBrush = divider;
        StatusBarBorder.BorderBrush = divider;

        TitleBrandText.Foreground = ThemeTextPrimaryBrush;
        StatusDownText.Foreground = ThemeSkyBrush;
        StatusUpText.Foreground = ThemeGreenBrush;
        if (_settingsPageLoaded)
        {
            SetTrackersFeedback.Foreground = ThemeGreenBrush;
            SettingsSavedHint.Foreground = ThemeGreenBrush;
        }

        if (_snapshot is not null)
            UpdateStatusBar(_snapshot.Session);
        else
            StatusDhtDot.Fill = ThemeGreenBrush;
    }

    private void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (!_allowClose && _settings.CloseToTray)
        {
            args.Cancel = true;
            HideToTray();
            return;
        }
        _isWindowClosed = true;
        _numAnim.Clear();
        _pollTimer.Stop();
        _tray?.Dispose();
        CoreBridge.Shutdown();
    }

    private void HideToTray()
    {
        _isWindowHiddenOrMinimized = true;
        _numAnim.Clear();
        UpdateAdaptivePollInterval(_snapshot);
        _appWindow.Hide();
        MemoryHelper.TrimMemory(aggressive: true);
    }

    public void BringToFront() => RestoreFromTray();

    private void RestoreFromTray()
    {
        _isWindowHiddenOrMinimized = false;
        _appWindow.Show();
        ShowWindow(_mainHwnd, IsIconic(_mainHwnd) ? SW_RESTORE : SW_SHOW);

        IntPtr fgWnd = GetForegroundWindow();
        uint curThread = GetCurrentThreadId();
        uint fgThread = fgWnd != IntPtr.Zero ? GetWindowThreadProcessId(fgWnd, out _) : 0;
        bool attached = false;
        try
        {
            if (fgThread != 0 && fgThread != curThread)
                attached = AttachThreadInput(fgThread, curThread, true);

            // Briefly promote Z-order then clear topmost so Windows reliably brings Sator above Chrome/Edge/Explorer
            SetWindowPos(_mainHwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
            SetWindowPos(_mainHwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
            BringWindowToTop(_mainHwnd);
            SetForegroundWindow(_mainHwnd);
            Activate();
        }
        finally
        {
            if (attached)
                AttachThreadInput(fgThread, curThread, false);
        }

        UpdateAdaptivePollInterval(_snapshot);
        if (_engineReady)
            _ = PollEngineAsync();
    }

    private void ExitApplication()
    {
        _allowClose = true;
        _isWindowClosed = true;
        _pollTimer.Stop();
        _tray?.Dispose();
        if (Application.Current is App app)
            app.ShutdownApp();
        else
            Close();
    }

    public void HandleExternalTorrentInput(string input)
    {
        var cleaned = input.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(cleaned)) return;

        RestoreFromTray();
        _pendingExternalInputs.Enqueue(cleaned);
        if (_rootLoaded && _engineReady)
            _ = DrainExternalInputsAsync();
    }

    private async Task DrainExternalInputsAsync()
    {
        if (_isProcessingExternalQueue) return;
        _isProcessingExternalQueue = true;
        try
        {
            await EnsureEngineReadyAsync();
            while (_pendingExternalInputs.Count > 0 && !_isWindowClosed)
            {
                var input = _pendingExternalInputs.Dequeue();
                bool isFile = File.Exists(input) && input.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase);
                if (isFile || TorrentFormatHelper.IsMagnetOrTorrentSource(input))
                {
                    RestoreFromTray();
                    SwitchPage("transfers");
                    await ShowAddTorrentDialogAsync(input, isFile);
                }
            }
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"HandleExternalTorrentInput error: {ex}");
        }
        finally
        {
            _isProcessingExternalQueue = false;
        }
    }

    private void FocusNewlyAddedTorrent(ulong id, string infoHash)
    {
        _selectedTorrentId = id;
        _selectedInfoHash = infoHash;
        _statusFilter = "all";
        _categoryFilter = null;
        _tagFilter = null;
        _trackerFilter = null;
        _searchQuery = string.Empty;
        if (!string.IsNullOrEmpty(SearchBox.Text))
            SearchBox.Text = string.Empty;
        SwitchPage("transfers");

        _inspectorTab = "general";
        if (!_inspectorVisible)
        {
            _inspectorVisible = true;
            InspectorPane.Visibility = Visibility.Visible;
            AnimateFluentReveal(InspectorPane);
            _settings = CoreBridge.SaveSettings(_settings with { ShowInspector = true });
        }
        UpdateInspectorTabStyles();
    }

    // ==================== POLLING & DATA REFRESH ====================

    private async Task PollEngineAsync()
    {
        if (_isPolling || _isWindowClosed || !_engineReady) return;
        _isPolling = true;
        try
        {
            var (snap, _) = await CoreBridge.GetSnapshotAsync();
            if (snap is null || _isWindowClosed) return;
            _snapshot = snap;

            // Keep selection seamlessly locked across pending-magnet -> active-torrent handoff via InfoHash
            if (_selectedTorrentId.HasValue)
            {
                var current = snap.Torrents.FirstOrDefault(t => t.Id == _selectedTorrentId.Value);
                if (current is not null)
                {
                    _selectedInfoHash = current.InfoHash;
                }
                else if (!string.IsNullOrEmpty(_selectedInfoHash))
                {
                    var migrated = snap.Torrents.FirstOrDefault(t => string.Equals(t.InfoHash, _selectedInfoHash, StringComparison.OrdinalIgnoreCase));
                    if (migrated is not null)
                        _selectedTorrentId = migrated.Id;
                }
            }

            // Fire completion notifications ONLY for torrents genuinely completed in THIS session
            var newCompletions = _completionNotifications.CollectNewNotifications(snap);
            if (_settings.NotifyOnComplete && newCompletions.Count > 0)
            {
                foreach (var name in newCompletions)
                    _tray?.ShowNotification(L10n.Get("notif_complete_title"), name);
            }

            // Update tray tooltip only when speed values change (zero string allocs when idle)
            if (_tray is not null && (_lastTrayDownBps != snap.Session.DownSpeedBps || _lastTrayUpBps != snap.Session.UpSpeedBps))
            {
                _lastTrayDownBps = snap.Session.DownSpeedBps;
                _lastTrayUpBps = snap.Session.UpSpeedBps;
                _tray.UpdateTooltip($"Sator · ↓ {TorrentFormatHelper.FormatSpeed(snap.Session.DownSpeedBps)} · ↑ {TorrentFormatHelper.FormatSpeed(snap.Session.UpSpeedBps)}");
            }
            UpdateAdaptivePollInterval(snap);

            // Zero-CPU background/tray mode: skip all UI patching, charts, and animations while hidden or minimized
            if (_isWindowHiddenOrMinimized)
                return;

            UpdateStatusBar(snap.Session);
            UpdateSidebarFilters(snap);

            if (_activePage == "transfers")
            {
                // Skip transfer-list LINQ sorting & inspector repaints when snapshot is completely idle and unchanged
                var h = new HashCode();
                h.Add(snap.Torrents.Count);
                h.Add(snap.Session.DownSpeedBps);
                h.Add(snap.Session.UpSpeedBps);
                for (int i = 0; i < snap.Torrents.Count; i++)
                {
                    var ti = snap.Torrents[i];
                    h.Add(ti.Id);
                    h.Add(ti.State);
                    h.Add(ti.Name);
                    h.Add(ti.Category);
                    h.Add(ti.Tags.Count);
                    h.Add(ti.ProgressBytes);
                    h.Add(ti.UploadedBytes);
                    h.Add(ti.PeersConnected);
                    h.Add(ti.PeersSeen);
                    h.Add(ti.QueuePosition);
                    h.Add(ti.Paused);
                }
                string pollSig = $"{h.ToHashCode()}|{_selectedTorrentId}|{_inspectorVisible}|{_inspectorTab}|{_statusFilter}|{_categoryFilter}|{_tagFilter}|{_searchQuery}|{_sortField}|{_sortAsc}|{IsDarkTheme}|{_personalization.AccentPreset}|{_personalization.RowDensity}|{_personalization.ProgressStyle}|{_personalization.StatusBadges}";
                if (pollSig != _lastPollIdleSig)
                {
                    _lastPollIdleSig = pollSig;
                    RenderTransfers(forceRebuild: false);
                    if (_inspectorVisible && _selectedTorrentId.HasValue)
                        await RefreshSelectedDetailAsync(force: false);
                    else
                        UpdateInspectorUi();
                }
            }
            else if (_activePage == "speed")
            {
                UpdateSpeedPage(snap);
            }
            else if (_activePage == "log")
            {
                RefreshLogPage();
            }
        }
        finally
        {
            _isPolling = false;
        }
    }

    private async Task RefreshSelectedDetailAsync(bool force = true)
    {
        if (!_selectedTorrentId.HasValue)
        {
            _selectedDetail = null;
            _lastDetailRefreshKey = string.Empty;
            UpdateInspectorUi();
            return;
        }

        var selected = _snapshot?.Torrents.FirstOrDefault(t => t.Id == _selectedTorrentId.Value);
        if (!force && selected is not null && _selectedDetail is not null && _selectedDetail.Id == selected.Id)
        {
            string key = $"{selected.Id}|{selected.State}|{selected.ProgressBytes}|{selected.UploadedBytes}|{selected.DownSpeedBps}|{selected.UpSpeedBps}|{selected.PeersConnected}|{selected.PeersSeen}|{selected.Category}|{selected.Trackers.Count}|{_inspectorTab}|{IsDarkTheme}|{_personalization.AccentPreset}";
            if (key == _lastDetailRefreshKey)
                return;
            _lastDetailRefreshKey = key;
        }
        else if (selected is not null)
        {
            _lastDetailRefreshKey = $"{selected.Id}|{selected.State}|{selected.ProgressBytes}|{selected.UploadedBytes}|{selected.DownSpeedBps}|{selected.UpSpeedBps}|{selected.PeersConnected}|{selected.PeersSeen}|{selected.Category}|{selected.Trackers.Count}|{_inspectorTab}|{IsDarkTheme}|{_personalization.AccentPreset}";
        }

        var (detail, _) = await CoreBridge.GetTorrentDetailAsync(_selectedTorrentId.Value);
        if (_isWindowClosed) return;
        _selectedDetail = detail;
        UpdateInspectorUi();
    }

    // ==================== STATUS BAR ====================

    private void UpdateStatusBar(SessionStatsDto s)
    {
        bool dark = IsDarkTheme;
        string sig = $"{s.DhtEnabled}|{s.DhtNodes}|{s.ListenPort}|{s.FreeDiskBytes}|{s.AltSpeedActive}|{s.EffectiveDownLimitKib}|{s.EffectiveUpLimitKib}|{s.DownSpeedBps}|{s.UpSpeedBps}|{dark}|{L10n.Lang}";
        if (sig == _lastStatusBarSig)
            return;
        _lastStatusBarSig = sig;

        StatusDhtDot.Fill = !s.DhtEnabled ? ThemeMutedBrush : (s.DhtNodes > 0 ? ThemeGreenBrush : ThemeAmberBrush);
        StatusDhtText.Text = s.DhtEnabled
            ? $"{L10n.Get("status_dht")}: {s.DhtNodes}"
            : $"{L10n.Get("status_dht")}: {L10n.Get("status_off")}";
        StatusPortText.Text = $"{L10n.Get("status_port")}: {s.ListenPort}";
        StatusDiskText.Text = $"{L10n.Get("status_free")}: {TorrentFormatHelper.FormatBytes(s.FreeDiskBytes)}";

        StatusAltSpeedBtn.Background = s.AltSpeedActive
            ? (dark ? _brushAltSpeedBgDark : _brushAltSpeedBgLight)
            : _brushTransparent;
        StatusAltIcon.Foreground = s.AltSpeedActive ? ThemeAmberBrush : ThemeTextSecondaryBrush;
        StatusAltText.Foreground = s.AltSpeedActive ? ThemeAmberBrush : ThemeTextSecondaryBrush;
        StatusAltText.Text = s.AltSpeedActive ? L10n.Get("status_alt_on") : L10n.Get("status_alt");
        StatusDownText.Foreground = ThemeSkyBrush;
        StatusUpText.Foreground = ThemeGreenBrush;

        string downLim = s.EffectiveDownLimitKib > 0 ? $" [{TorrentFormatHelper.FormatSpeedLimit(s.EffectiveDownLimitKib)}]" : "";
        string upLim = s.EffectiveUpLimitKib > 0 ? $" [{TorrentFormatHelper.FormatSpeedLimit(s.EffectiveUpLimitKib)}]" : "";
        _numAnim.AnimateTo("status_down", s.DownSpeedBps, v =>
        {
            StatusDownText.Text = $"↓ {TorrentFormatHelper.FormatSpeed((ulong)Math.Max(0, Math.Round(v)))}{downLim}";
        }, durationMs: 420, epsilon: 16);
        _numAnim.AnimateTo("status_up", s.UpSpeedBps, v =>
        {
            StatusUpText.Text = $"↑ {TorrentFormatHelper.FormatSpeed((ulong)Math.Max(0, Math.Round(v)))}{upLim}";
        }, durationMs: 420, epsilon: 16);
    }

    // ==================== SIDEBAR FILTERS ====================

    private void UpdateSidebarFilters(EngineSnapshotDto snap)
    {
        int all = snap.Torrents.Count;
        int dl = snap.Torrents.Count(t => t.State is "downloading" or "stalled_dl" or "metadata" or "checking");
        int seed = snap.Torrents.Count(t => t.State is "seeding" or "stalled_up");
        int comp = snap.Torrents.Count(t => t.Finished);
        int paused = snap.Torrents.Count(t => t.Paused);
        int active = snap.Torrents.Count(t => t.DownSpeedBps > 0 || t.UpSpeedBps > 0);
        int err = snap.Torrents.Count(t => t.State == "error");

        string sig = $"{_activePage}|{_statusFilter}|{_categoryFilter}|{_tagFilter}|{all},{dl},{seed},{comp},{paused},{active},{err}|{string.Join(",", snap.Categories.Select(c => c.Name))}|{string.Join(",", snap.Tags)}|{L10n.Lang}|{_personalization.AccentPreset}|{IsDarkTheme}";
        if (sig == _lastSidebarSig) return;
        _lastSidebarSig = sig;

        // Status filters
        StatusFiltersPanel.Children.Clear();
        AddSidebarFilterButton(StatusFiltersPanel, L10n.Get("filter_all"), "\uE8A9", all,
            _activePage == "transfers" && _statusFilter == "all" && _categoryFilter is null && _tagFilter is null && _trackerFilter is null,
            () => SelectTransferFilter("all", null, null, null));
        AddSidebarFilterButton(StatusFiltersPanel, L10n.Get("filter_downloading"), "\uE896", dl,
            _activePage == "transfers" && _statusFilter == "downloading",
            () => SelectTransferFilter("downloading", null, null, null));
        AddSidebarFilterButton(StatusFiltersPanel, L10n.Get("filter_seeding"), "\uE898", seed,
            _activePage == "transfers" && _statusFilter == "seeding",
            () => SelectTransferFilter("seeding", null, null, null));
        AddSidebarFilterButton(StatusFiltersPanel, L10n.Get("filter_completed"), "\uE73E", comp,
            _activePage == "transfers" && _statusFilter == "completed",
            () => SelectTransferFilter("completed", null, null, null));
        AddSidebarFilterButton(StatusFiltersPanel, L10n.Get("filter_paused"), "\uE769", paused,
            _activePage == "transfers" && _statusFilter == "paused",
            () => SelectTransferFilter("paused", null, null, null));
        AddSidebarFilterButton(StatusFiltersPanel, L10n.Get("filter_active"), "\uE945", active,
            _activePage == "transfers" && _statusFilter == "active",
            () => SelectTransferFilter("active", null, null, null));
        if (err > 0)
        {
            AddSidebarFilterButton(StatusFiltersPanel, L10n.Get("filter_errored"), "\uE783", err,
                _activePage == "transfers" && _statusFilter == "error",
                () => SelectTransferFilter("error", null, null, null));
        }

        // Categories
        CategoriesPanel.Children.Clear();
        if (snap.Categories.Count == 0)
        {
            CategoriesPanel.Children.Add(new TextBlock
            {
                Text = L10n.Get("side_no_categories"),
                FontSize = 11.5,
                Margin = new Thickness(10, 2, 0, 2),
                Foreground = ThemeTextTertiaryBrush
            });
        }
        else
        {
            foreach (var cat in snap.Categories)
            {
                int cnt = snap.Torrents.Count(t => string.Equals(t.Category, cat.Name, StringComparison.OrdinalIgnoreCase));
                var btn = AddSidebarFilterButton(CategoriesPanel, cat.Name, "\uE8B7", cnt,
                    _activePage == "transfers" && _categoryFilter == cat.Name,
                    () => SelectTransferFilter("all", cat.Name, null, null));
                var fly = new MenuFlyout();
                var delItem = new MenuFlyoutItem { Text = L10n.Get("btn_remove"), Icon = new FontIcon { Glyph = "\uE74D" } };
                var capturedName = cat.Name;
                delItem.Click += async (_, _) =>
                {
                    CoreBridge.RemoveCategory(capturedName);
                    if (_categoryFilter == capturedName) _categoryFilter = null;
                    await PollEngineAsync();
                };
                fly.Items.Add(delItem);
                btn.ContextFlyout = fly;
            }
        }

        // Tags
        TagsPanel.Children.Clear();
        if (snap.Tags.Count == 0)
        {
            TagsPanel.Children.Add(new TextBlock
            {
                Text = L10n.Get("side_no_tags"),
                FontSize = 11.5,
                Margin = new Thickness(10, 2, 0, 2),
                Foreground = ThemeTextTertiaryBrush
            });
        }
        else
        {
            foreach (var tag in snap.Tags)
            {
                int cnt = snap.Torrents.Count(t => t.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase));
                var btn = AddSidebarFilterButton(TagsPanel, tag, "\uE8EC", cnt,
                    _activePage == "transfers" && _tagFilter == tag,
                    () => SelectTransferFilter("all", null, tag, null));
                var fly = new MenuFlyout();
                var delItem = new MenuFlyoutItem { Text = L10n.Get("btn_remove"), Icon = new FontIcon { Glyph = "\uE74D" } };
                var capturedTag = tag;
                delItem.Click += async (_, _) =>
                {
                    CoreBridge.RemoveTag(capturedTag);
                    if (_tagFilter == capturedTag) _tagFilter = null;
                    await PollEngineAsync();
                };
                fly.Items.Add(delItem);
                btn.ContextFlyout = fly;
            }
        }
    }

    private Button AddSidebarFilterButton(StackPanel parent, string label, string glyph, int count, bool active, Action onClick)
    {
        bool dark = IsDarkTheme;
        var grid = new Grid();
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9, VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(new FontIcon
        {
            Glyph = glyph,
            FontSize = 13,
            Foreground = active ? GetActiveAccentBrush() : ThemeTextSecondaryBrush
        });
        left.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 12.5,
            MaxWidth = 118,
            TextTrimming = TextTrimming.CharacterEllipsis,
            FontWeight = active ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            Foreground = active ? ThemeTextPrimaryBrush : ThemeTextSecondaryBrush,
            VerticalAlignment = VerticalAlignment.Center
        });
        grid.Children.Add(left);

        if (count > 0)
        {
            var pill = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(6, 1, 6, 1),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Background = active ? GetCachedAccentPillBg() : ThemeCountPillBgBrush,
                Child = new TextBlock
                {
                    Text = count.ToString(),
                    FontSize = 10.5,
                    FontWeight = active ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
                    Foreground = active ? GetActiveAccentBrush() : ThemeTextSecondaryBrush
                }
            };
            grid.Children.Add(pill);
        }

        var btn = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Height = 32,
            Padding = new Thickness(10, 0, 10, 0),
            CornerRadius = new CornerRadius(7),
            BorderThickness = new Thickness(0),
            Background = active ? (dark ? _brushNavActiveDark : _brushNavActiveLight) : _brushTransparent,
            Content = grid
        };
        btn.Click += (_, _) => onClick();
        parent.Children.Add(btn);
        return btn;
    }

    private void SelectTransferFilter(string status, string? category, string? tag, string? tracker)
    {
        _statusFilter = status;
        _categoryFilter = category;
        _tagFilter = tag;
        _trackerFilter = tracker;
        SwitchPage("transfers");
        _lastSidebarSig = string.Empty;
        if (_snapshot is not null)
            UpdateSidebarFilters(_snapshot);
        RenderTransfers(forceRebuild: false);
    }

    // ==================== TRANSFER LIST (IN-PLACE PATCHED, ZERO FLICKER) ====================

    private List<TorrentItemDto> GetFilteredAndSortedTorrents()
    {
        if (_snapshot is null) return new List<TorrentItemDto>();
        IEnumerable<TorrentItemDto> q = _snapshot.Torrents;

        q = _statusFilter switch
        {
            "downloading" => q.Where(t => t.State is "downloading" or "stalled_dl" or "metadata" or "checking"),
            "seeding" => q.Where(t => t.State is "seeding" or "stalled_up"),
            "completed" => q.Where(t => t.Finished),
            "paused" => q.Where(t => t.Paused),
            "active" => q.Where(t => t.DownSpeedBps > 0 || t.UpSpeedBps > 0),
            "error" => q.Where(t => t.State == "error"),
            _ => q
        };

        if (!string.IsNullOrEmpty(_categoryFilter))
            q = q.Where(t => string.Equals(t.Category, _categoryFilter, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrEmpty(_tagFilter))
            q = q.Where(t => t.Tags.Contains(_tagFilter, StringComparer.OrdinalIgnoreCase));
        if (!string.IsNullOrEmpty(_trackerFilter))
            q = q.Where(t => t.Trackers.Any(tr => string.Equals(TorrentFormatHelper.ExtractTrackerHost(tr), _trackerFilter, StringComparison.OrdinalIgnoreCase)));

        if (!string.IsNullOrWhiteSpace(_searchQuery))
        {
            string s = _searchQuery.Trim();
            q = q.Where(t =>
                t.Name.Contains(s, StringComparison.OrdinalIgnoreCase)
                || t.InfoHash.Contains(s, StringComparison.OrdinalIgnoreCase)
                || t.Category.Contains(s, StringComparison.OrdinalIgnoreCase)
                || t.Tags.Any(tg => tg.Contains(s, StringComparison.OrdinalIgnoreCase)));
        }

        IOrderedEnumerable<TorrentItemDto> ordered = _sortField switch
        {
            "name" => _sortAsc ? q.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase) : q.OrderByDescending(t => t.Name, StringComparer.OrdinalIgnoreCase),
            "size" => _sortAsc ? q.OrderBy(t => t.TotalBytes) : q.OrderByDescending(t => t.TotalBytes),
            "progress" => _sortAsc ? q.OrderBy(t => t.ProgressPct) : q.OrderByDescending(t => t.ProgressPct),
            "state" => _sortAsc ? q.OrderBy(t => t.State) : q.OrderByDescending(t => t.State),
            "down" => _sortAsc ? q.OrderBy(t => t.DownSpeedBps) : q.OrderByDescending(t => t.DownSpeedBps),
            "up" => _sortAsc ? q.OrderBy(t => t.UpSpeedBps) : q.OrderByDescending(t => t.UpSpeedBps),
            "eta" => _sortAsc ? q.OrderBy(t => t.EtaSecs ?? ulong.MaxValue) : q.OrderByDescending(t => t.EtaSecs ?? 0),
            "ratio" => _sortAsc ? q.OrderBy(t => t.Ratio) : q.OrderByDescending(t => t.Ratio),
            "peers" => _sortAsc ? q.OrderBy(t => t.PeersConnected) : q.OrderByDescending(t => t.PeersConnected),
            _ => q.OrderBy(t => t.QueuePosition).ThenBy(t => t.Id)
        };

        return ordered.ToList();
    }

    private void RenderTransfers(bool forceRebuild)
    {
        var items = GetFilteredAndSortedTorrents();
        bool hasItems = items.Count > 0;
        if (!hasItems)
        {
            EnsureEmptyStateLoaded();
            EmptyTransfersState.Visibility = Visibility.Visible;
        }
        else if (_emptyStateLoaded)
        {
            EmptyTransfersState.Visibility = Visibility.Collapsed;
        }

        if (_selectedTorrentId.HasValue && !items.Any(t => t.Id == _selectedTorrentId.Value))
        {
            if (_snapshot is null || !_snapshot.Torrents.Any(t => t.Id == _selectedTorrentId.Value))
                _selectedTorrentId = null;
        }

        UpdateToolbarActionState();

        string orderSig = $"{string.Join(",", items.Select(t => t.InfoHash))}|{IsCompactDensity}|{ActiveProgressStyle}|{_personalization.AccentPreset}|{ShowColoredStatusBadges}";
        bool needRebuild = forceRebuild || orderSig != _lastRowOrderSig;

        if (needRebuild)
        {
            _lastRowOrderSig = orderSig;
            _numAnim.RemovePrefix("row_");
            TransferRowsPanel.Children.Clear();
            _rowCache.Clear();
            foreach (var item in items)
            {
                var row = CreateTransferRow(item);
                _rowCache[item.InfoHash] = row;
                TransferRowsPanel.Children.Add(row.Root);
            }
        }

        bool dark = IsDarkTheme;
        foreach (var item in items)
        {
            if (_rowCache.TryGetValue(item.InfoHash, out var row))
                PatchTransferRow(row, item, dark);
        }
    }

    private TransferRowRefs CreateTransferRow(TorrentItemDto item)
    {
        double rowHeight = IsCompactDensity ? 40 : 50;
        var grid = new Grid { ColumnSpacing = 10, Height = rowHeight };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.6, GridUnitType.Star), MinWidth = 180 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(136) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(106) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });

        // Col 0: Name + subtle category/tags line
        var nameStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
        var nameTb = new TextBlock { FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = ThemeTextPrimaryBrush, TextTrimming = TextTrimming.CharacterEllipsis };
        var subTb = new TextBlock { FontSize = 10.5, Foreground = ThemeTextTertiaryBrush, TextTrimming = TextTrimming.CharacterEllipsis };
        nameStack.Children.Add(nameTb);
        nameStack.Children.Add(subTb);
        Grid.SetColumn(nameStack, 0);
        grid.Children.Add(nameStack);

        // Col 1: Size
        var sizeTb = MakeCellText(HorizontalAlignment.Right);
        Grid.SetColumn(sizeTb, 1);
        grid.Children.Add(sizeTb);

        // Col 2: Pixel-exact Clean Fluent Progress Bar with Centered Percentage Inside (zero Scale distortion)
        double barH = ActiveProgressStyle == "minimal" ? 18 : 20;
        var radius = new CornerRadius(ActiveProgressStyle == "segmented" ? 3 : 5);

        var fill = new Border
        {
            Width = 0,
            Height = barH,
            HorizontalAlignment = HorizontalAlignment.Left,
            CornerRadius = radius
        };

        var pctTb = new TextBlock
        {
            FontSize = 11,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(pctTb, FontNumeralAlignment.Tabular);

        var track = new Grid
        {
            Width = 136,
            Height = barH,
            VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = radius,
            Background = ThemeProgressTrackBrush
        };
        track.Children.Add(fill);
        track.Children.Add(pctTb);
        Grid.SetColumn(track, 2);
        grid.Children.Add(track);

        // Col 3: Status Badge with Live Pulse Dot
        var statusDot = new Microsoft.UI.Xaml.Shapes.Ellipse
        {
            Width = 6,
            Height = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed
        };
        var statusTb = new TextBlock { FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var statusStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        statusStack.Children.Add(statusDot);
        statusStack.Children.Add(statusTb);
        var statusBadge = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(7, 2, 7, 2),
            Child = statusStack
        };
        Grid.SetColumn(statusBadge, 3);
        grid.Children.Add(statusBadge);

        // Col 4-8: Down, Up, ETA, Ratio, Peers
        var downTb = MakeCellText(HorizontalAlignment.Right);
        var upTb = MakeCellText(HorizontalAlignment.Right);
        var etaTb = MakeCellText(HorizontalAlignment.Right);
        var ratioTb = MakeCellText(HorizontalAlignment.Right);
        var peersTb = MakeCellText(HorizontalAlignment.Right);
        Grid.SetColumn(downTb, 4);
        Grid.SetColumn(upTb, 5);
        Grid.SetColumn(etaTb, 6);
        Grid.SetColumn(ratioTb, 7);
        Grid.SetColumn(peersTb, 8);
        grid.Children.Add(downTb);
        grid.Children.Add(upTb);
        grid.Children.Add(etaTb);
        grid.Children.Add(ratioTb);
        grid.Children.Add(peersTb);

        var selectionPill = new Border
        {
            Width = 3,
            Height = 16,
            CornerRadius = new CornerRadius(1.5),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0
        };

        var outerHost = new Grid { ColumnSpacing = 8 };
        outerHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
        outerHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(selectionPill, 0);
        Grid.SetColumn(grid, 1);
        outerHost.Children.Add(selectionPill);
        outerHost.Children.Add(grid);

        var root = new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(4, 2, 10, 2),
            BorderThickness = new Thickness(1),
            BorderBrush = _brushTransparent,
            Background = _brushTransparent,
            Child = outerHost
        };

        var rowRefs = new TransferRowRefs
        {
            Root = root,
            SelectionPill = selectionPill,
            NameText = nameTb,
            SubMetaText = subTb,
            SizeText = sizeTb,
            ProgressTrack = track,
            ProgressFill = fill,
            ProgressPctText = pctTb,
            StatusBadge = statusBadge,
            StatusDot = statusDot,
            StatusText = statusTb,
            DownText = downTb,
            UpText = upTb,
            EtaText = etaTb,
            RatioText = ratioTb,
            PeersText = peersTb
        };

        var capturedHash = item.InfoHash;
        root.PointerEntered += (_, _) =>
        {
            rowRefs.IsHovered = true;
            UpdateRowSurfaceState(rowRefs, capturedHash);
        };
        root.PointerExited += (_, _) =>
        {
            rowRefs.IsHovered = false;
            UpdateRowSurfaceState(rowRefs, capturedHash);
        };
        root.PointerPressed += async (_, e) =>
        {
            var cur = _snapshot?.Torrents.FirstOrDefault(x => string.Equals(x.InfoHash, capturedHash, StringComparison.OrdinalIgnoreCase));
            if (cur is null) return;
            _selectedTorrentId = cur.Id;
            _selectedInfoHash = cur.InfoHash;
            UpdateToolbarActionState();
            RenderTransfers(forceRebuild: false);
            if (_inspectorVisible)
                await RefreshSelectedDetailAsync();
        };
        root.DoubleTapped += async (_, _) =>
        {
            var t = _snapshot?.Torrents.FirstOrDefault(x => string.Equals(x.InfoHash, capturedHash, StringComparison.OrdinalIgnoreCase));
            if (t is null) return;
            if (t.Paused) await CoreBridge.ResumeTorrentAsync(t.Id);
            else await CoreBridge.PauseTorrentAsync(t.Id);
            await PollEngineAsync();
        };
        root.RightTapped += (_, e) =>
        {
            var t = _snapshot?.Torrents.FirstOrDefault(x => string.Equals(x.InfoHash, capturedHash, StringComparison.OrdinalIgnoreCase));
            if (t is null) return;
            _selectedTorrentId = t.Id;
            _selectedInfoHash = t.InfoHash;
            UpdateToolbarActionState();
            RenderTransfers(forceRebuild: false);
            BuildTorrentContextFlyout(t).ShowAt(root, e.GetPosition(root));
        };

        return rowRefs;
    }

    private void UpdateRowSurfaceState(TransferRowRefs r, string rowHash)
    {
        bool selected = !string.IsNullOrEmpty(_selectedInfoHash)
            && string.Equals(_selectedInfoHash, rowHash, StringComparison.OrdinalIgnoreCase);
        bool dark = IsDarkTheme;
        if (selected)
        {
            r.Root.Background = dark ? _brushRowSelectedDark : GetCachedRowSelectedLightBg();
            r.Root.BorderBrush = dark ? _brushRowBorderSelectedDark : GetCachedRowSelectedLightBorder();
            r.SelectionPill.Background = GetActiveAccentBrush();
            r.SelectionPill.Opacity = 1;
        }
        else if (r.IsHovered)
        {
            r.Root.Background = dark ? _brushRowHoverDark : _brushRowHoverLight;
            r.Root.BorderBrush = _brushTransparent;
            r.SelectionPill.Opacity = 0;
        }
        else
        {
            r.Root.Background = _brushTransparent;
            r.Root.BorderBrush = _brushTransparent;
            r.SelectionPill.Opacity = 0;
        }
    }

    private void PatchTransferRow(TransferRowRefs r, TorrentItemDto t, bool dark)
    {
        UpdateRowSurfaceState(r, t.InfoHash);

        string patchSig = $"{t.Name}|{t.Category}|{t.Tags.Count}|{t.TotalBytes}|{t.State}|{t.ProgressPct:F2}|{t.DownSpeedBps}|{t.UpSpeedBps}|{t.EtaSecs}|{t.Ratio:F2}|{t.PeersConnected}|{t.PeersSeen}|{dark}|{_personalization.AccentPreset}|{ActiveProgressStyle}|{ShowColoredStatusBadges}|{IsCompactDensity}";
        if (r.LastPatchSig == patchSig)
            return;
        r.LastPatchSig = patchSig;

        var accent = GetActiveAccentColor();

        var primaryBrush = ThemeTextPrimaryBrush;
        var secondaryBrush = ThemeTextSecondaryBrush;
        var mutedBrush = ThemeTextTertiaryBrush;

        r.NameText.Text = t.Name;
        r.NameText.Foreground = primaryBrush;
        bool hasCat = !string.IsNullOrWhiteSpace(t.Category);
        bool hasTags = t.Tags.Count > 0;
        if (hasCat && hasTags)
            r.SubMetaText.Text = $"{t.Category}  ·  {string.Join(" · ", t.Tags.Select(static x => $"#{x}"))}";
        else if (hasCat)
            r.SubMetaText.Text = t.Category;
        else if (hasTags)
            r.SubMetaText.Text = string.Join(" · ", t.Tags.Select(static x => $"#{x}"));
        else
            r.SubMetaText.Text = t.InfoHash[..Math.Min(12, t.InfoHash.Length)];
        r.SubMetaText.Foreground = mutedBrush;
        r.SubMetaText.Visibility = IsCompactDensity && !hasCat && !hasTags ? Visibility.Collapsed : Visibility.Visible;

        string nextSize = t.TotalBytes > 0 ? TorrentFormatHelper.FormatBytes(t.TotalBytes) : "—";
        bool sizeResolved = r.SizeText.Text == "—" && nextSize != "—";
        r.SizeText.Text = nextSize;
        r.SizeText.Foreground = primaryBrush;
        if (sizeResolved)
            AnimateStatusTransition(r.SizeText);

        bool isIndeterminate = t.State is "metadata" or "checking";
        if (isIndeterminate)
        {
            r.ProgressPctText.Text = t.State == "metadata" ? L10n.Get("st_metadata") : L10n.Get("st_checking");
        }
        else
        {
            _numAnim.AnimateTo($"row_{t.InfoHash}_pct", t.ProgressPct, v =>
            {
                r.ProgressPctText.Text = TorrentFormatHelper.FormatPercent(v);
            }, durationMs: 360, epsilon: 0.04);
        }

        var barColor = t.State switch
        {
            "error" => dark ? Color.FromArgb(255, 248, 113, 113) : Color.FromArgb(255, 220, 38, 38),
            "seeding" or "stalled_up" => dark ? Color.FromArgb(255, 52, 211, 153) : Color.FromArgb(255, 5, 150, 105),
            "paused_dl" or "paused_up" => dark ? Color.FromArgb(255, 148, 163, 184) : Color.FromArgb(255, 148, 163, 184),
            _ => accent
        };

        r.ProgressFill.Background = GetCachedProgressFillBrush(barColor, dark, ActiveProgressStyle == "glow");
        r.ProgressTrack.Background = ThemeProgressTrackBrush;

        // High-contrast crisp percentage inside the bar (compute luminance of fill bar)
        double frac = Math.Clamp(t.ProgressPct / 100.0, 0.0, 1.0);
        double barLuma = (0.2126 * barColor.R + 0.7152 * barColor.G + 0.0722 * barColor.B) / 255.0;
        r.ProgressPctText.Foreground = (frac >= 0.48 && !isIndeterminate)
            ? (barLuma > 0.56 ? _brushInkOnBright : _brushWhite)
            : primaryBrush;

        // Clean Width-based smooth fill (never distorts CornerRadius, pixel-sharp at any DPI)
        UpdateRowProgressAnimations(r, t.InfoHash, frac, isIndeterminate, t.State == "downloading");

        (string statusLabel, Color badgeColor) = t.State switch
        {
            "downloading" => (L10n.Get("st_downloading"), dark ? accent : Color.FromArgb(255, 2, 132, 199)),
            "stalled_dl" => (L10n.Get("st_stalled_dl"), dark ? Color.FromArgb(255, 148, 163, 184) : Color.FromArgb(255, 100, 116, 139)),
            "seeding" => (L10n.Get("st_seeding"), dark ? Color.FromArgb(255, 52, 211, 153) : Color.FromArgb(255, 5, 150, 105)),
            "stalled_up" => (L10n.Get("st_completed"), dark ? Color.FromArgb(255, 52, 211, 153) : Color.FromArgb(255, 5, 150, 105)),
            "paused_dl" or "paused_up" => (L10n.Get("st_paused"), dark ? Color.FromArgb(255, 245, 158, 11) : Color.FromArgb(255, 217, 119, 6)),
            "checking" => (L10n.Get("st_checking"), dark ? Color.FromArgb(255, 167, 139, 250) : Color.FromArgb(255, 124, 58, 237)),
            "metadata" => (L10n.Get("st_metadata"), dark ? Color.FromArgb(255, 56, 189, 248) : Color.FromArgb(255, 2, 132, 199)),
            "error" => (L10n.Get("st_error"), dark ? Color.FromArgb(255, 248, 113, 113) : Color.FromArgb(255, 220, 38, 38)),
            _ => (t.State, dark ? Color.FromArgb(255, 148, 163, 184) : Color.FromArgb(255, 100, 116, 139))
        };

        bool stateChanged = !string.IsNullOrEmpty(r.LastState) && r.LastState != t.State;
        r.LastState = t.State;

        r.StatusText.Text = statusLabel;
        bool isLiveActivity = t.State is "downloading" or "seeding" or "metadata" or "checking";
        r.StatusDot.Visibility = isLiveActivity ? Visibility.Visible : Visibility.Collapsed;
        var (badgeSolidBrush, badgeBgBrush) = GetCachedStatusBrushes(badgeColor, dark);
        r.StatusDot.Fill = badgeSolidBrush;

        if (ShowColoredStatusBadges)
        {
            r.StatusBadge.Background = badgeBgBrush;
            r.StatusText.Foreground = badgeSolidBrush;
        }
        else
        {
            r.StatusBadge.Background = _brushTransparent;
            r.StatusText.Foreground = secondaryBrush;
        }

        if (stateChanged)
            AnimateStatusTransition(r.StatusBadge);

        var skyBrush = ThemeSkyBrush;
        var greenBrush = ThemeGreenBrush;
        _numAnim.AnimateTo($"row_{t.InfoHash}_down", t.DownSpeedBps, v =>
        {
            ulong bps = (ulong)Math.Max(0, Math.Round(v));
            r.DownText.Text = bps > 0 ? TorrentFormatHelper.FormatSpeed(bps) : "—";
            r.DownText.Foreground = bps > 0 ? skyBrush : mutedBrush;
        }, durationMs: 400, epsilon: 16);

        _numAnim.AnimateTo($"row_{t.InfoHash}_up", t.UpSpeedBps, v =>
        {
            ulong bps = (ulong)Math.Max(0, Math.Round(v));
            r.UpText.Text = bps > 0 ? TorrentFormatHelper.FormatSpeed(bps) : "—";
            r.UpText.Foreground = bps > 0 ? greenBrush : mutedBrush;
        }, durationMs: 400, epsilon: 16);

        r.EtaText.Text = TorrentFormatHelper.FormatEta(t.EtaSecs, t.Finished, t.Paused);
        r.EtaText.Foreground = secondaryBrush;
        _numAnim.AnimateTo($"row_{t.InfoHash}_ratio", t.Ratio, v =>
        {
            r.RatioText.Text = TorrentFormatHelper.FormatRatio(v);
        }, durationMs: 360, epsilon: 0.004);
        r.RatioText.Foreground = secondaryBrush;
        r.PeersText.Text = $"{t.PeersConnected} ({t.PeersSeen})";
        r.PeersText.Foreground = secondaryBrush;
    }

    private static void AnimateStatusTransition(UIElement badge)
    {
        try
        {
            ElementCompositionPreview.SetIsTranslationEnabled(badge, true);
            var vis = ElementCompositionPreview.GetElementVisual(badge);
            var comp = vis.Compositor;
            var ease = comp.CreateCubicBezierEasingFunction(new Vector2(0.1f, 0.9f), new Vector2(0.2f, 1.0f));

            var fade = comp.CreateScalarKeyFrameAnimation();
            fade.InsertKeyFrame(0.0f, 0.35f);
            fade.InsertKeyFrame(1.0f, 1.0f, ease);
            fade.Duration = TimeSpan.FromMilliseconds(240);
            vis.StartAnimation("Opacity", fade);

            var slide = comp.CreateVector3KeyFrameAnimation();
            slide.InsertKeyFrame(0.0f, new Vector3(0, 4f, 0));
            slide.InsertKeyFrame(1.0f, Vector3.Zero, ease);
            slide.Duration = TimeSpan.FromMilliseconds(240);
            vis.StartAnimation("Translation", slide);
        }
        catch { }
    }

    private void UpdateRowProgressAnimations(TransferRowRefs r, string infoHash, double fraction, bool isIndeterminate, bool isDownloading)
    {
        try
        {
            const double trackWidth = 136.0;
            var fillVis = ElementCompositionPreview.GetElementVisual(r.ProgressFill);
            var comp = fillVis.Compositor;

            if (isIndeterminate)
            {
                r.ProgressFill.Width = trackWidth;
                r.LastFraction = -1.0;
                if (r.ActiveAnimMode != "indeterminate")
                {
                    r.ActiveAnimMode = "indeterminate";
                    var breathe = comp.CreateScalarKeyFrameAnimation();
                    breathe.InsertKeyFrame(0.0f, 0.22f);
                    breathe.InsertKeyFrame(0.5f, 0.55f);
                    breathe.InsertKeyFrame(1.0f, 0.22f);
                    breathe.Duration = TimeSpan.FromMilliseconds(1300);
                    breathe.IterationBehavior = AnimationIterationBehavior.Forever;
                    fillVis.StartAnimation("Opacity", breathe);
                }
                return;
            }

            if (r.ActiveAnimMode == "indeterminate")
            {
                fillVis.StopAnimation("Opacity");
                fillVis.Opacity = 1.0f;
                r.ProgressFill.Width = 0;
                r.LastFraction = 0.0;
            }

            double clamped = Math.Clamp(fraction, 0.0, 1.0);
            if (r.LastFraction < 0)
            {
                r.ProgressFill.Width = Math.Round(trackWidth * clamped, 1);
                r.LastFraction = clamped;
            }
            else if (Math.Abs(r.LastFraction - clamped) > 0.0005)
            {
                _numAnim.AnimateTo($"row_{infoHash}_barw", clamped, f =>
                {
                    r.ProgressFill.Width = Math.Round(trackWidth * Math.Clamp(f, 0.0, 1.0), 1);
                }, durationMs: 360, epsilon: 0.0005);
                r.LastFraction = clamped;
            }

            // Subtle breathing indicator dot only when actively transferring
            if (isDownloading)
            {
                if (r.ActiveAnimMode != "downloading")
                {
                    r.ActiveAnimMode = "downloading";
                    var dotVis = ElementCompositionPreview.GetElementVisual(r.StatusDot);
                    var pulse = comp.CreateScalarKeyFrameAnimation();
                    pulse.InsertKeyFrame(0.0f, 1.0f);
                    pulse.InsertKeyFrame(0.5f, 0.35f);
                    pulse.InsertKeyFrame(1.0f, 1.0f);
                    pulse.Duration = TimeSpan.FromMilliseconds(1300);
                    pulse.IterationBehavior = AnimationIterationBehavior.Forever;
                    dotVis.StartAnimation("Opacity", pulse);
                }
            }
            else if (r.ActiveAnimMode != "idle")
            {
                r.ActiveAnimMode = "idle";
                var dotVis = ElementCompositionPreview.GetElementVisual(r.StatusDot);
                dotVis.StopAnimation("Opacity");
                dotVis.Opacity = 1.0f;
            }
        }
        catch { }
    }

    private static TextBlock MakeCellText(HorizontalAlignment align)
    {
        var tb = new TextBlock
        {
            FontSize = 12,
            HorizontalAlignment = align,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(tb, FontNumeralAlignment.Tabular);
        return tb;
    }

    private MenuFlyout BuildTorrentContextFlyout(TorrentItemDto t)
    {
        var fly = new MenuFlyout();

        var resume = new MenuFlyoutItem { Text = L10n.Get("ctx_resume"), Icon = new FontIcon { Glyph = "\uE768" } };
        resume.Click += async (_, _) => { await CoreBridge.ResumeTorrentAsync(t.Id, false); await PollEngineAsync(); };
        fly.Items.Add(resume);

        var force = new MenuFlyoutItem { Text = L10n.Get("ctx_force_start"), Icon = new FontIcon { Glyph = "\uE945" } };
        force.Click += async (_, _) => { await CoreBridge.ResumeTorrentAsync(t.Id, true); await PollEngineAsync(); };
        fly.Items.Add(force);

        var pause = new MenuFlyoutItem { Text = L10n.Get("ctx_pause"), Icon = new FontIcon { Glyph = "\uE769" } };
        pause.Click += async (_, _) => { await CoreBridge.PauseTorrentAsync(t.Id); await PollEngineAsync(); };
        fly.Items.Add(pause);

        fly.Items.Add(new MenuFlyoutSeparator());

        // Queue submenu
        var qSub = new MenuFlyoutSubItem { Text = L10n.Get("ctx_queue"), Icon = new FontIcon { Glyph = "\uE8CB" } };
        foreach (var (key, dir) in new[] { ("ctx_q_top", "top"), ("ctx_q_up", "up"), ("ctx_q_down", "down"), ("ctx_q_bottom", "bottom") })
        {
            var qi = new MenuFlyoutItem { Text = L10n.Get(key) };
            var d = dir;
            qi.Click += async (_, _) => { await CoreBridge.MoveQueueAsync(t.Id, d); await PollEngineAsync(); };
            qSub.Items.Add(qi);
        }
        fly.Items.Add(qSub);

        // Category submenu (with inline "New Category..." that creates AND assigns immediately)
        var catSub = new MenuFlyoutSubItem { Text = L10n.Get("ctx_category"), Icon = new FontIcon { Glyph = "\uE8B7" } };
        var noneCat = new ToggleMenuFlyoutItem { Text = L10n.Get("cat_none"), IsChecked = string.IsNullOrWhiteSpace(t.Category) };
        noneCat.Click += async (_, _) => { await CoreBridge.SetTorrentCategoryAsync(t.Id, ""); await PollEngineAsync(); };
        catSub.Items.Add(noneCat);
        foreach (var c in _snapshot?.Categories ?? new List<CategoryDto>())
        {
            var ci = new ToggleMenuFlyoutItem
            {
                Text = c.Name,
                IsChecked = string.Equals(t.Category, c.Name, StringComparison.OrdinalIgnoreCase)
            };
            var name = c.Name;
            ci.Click += async (_, _) => { await CoreBridge.SetTorrentCategoryAsync(t.Id, name); await PollEngineAsync(); };
            catSub.Items.Add(ci);
        }
        catSub.Items.Add(new MenuFlyoutSeparator());
        var newCatItem = new MenuFlyoutItem { Text = L10n.Get("ctx_new_category"), Icon = new FontIcon { Glyph = "\uE710" } };
        newCatItem.Click += async (_, _) => await ShowAddCategoryDialogAsync(assignToTorrentId: t.Id);
        catSub.Items.Add(newCatItem);
        fly.Items.Add(catSub);

        // Tags submenu (toggle existing tags with 1 click OR create & assign a new tag immediately)
        var tagSub = new MenuFlyoutSubItem { Text = L10n.Get("ctx_tags"), Icon = new FontIcon { Glyph = "\uE8EC" } };
        var allTags = _snapshot?.Tags ?? new List<string>();
        foreach (var tag in allTags)
        {
            bool hasTag = t.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase);
            var ti = new ToggleMenuFlyoutItem { Text = tag, IsChecked = hasTag };
            var capturedTag = tag;
            ti.Click += async (_, _) =>
            {
                var next = t.Tags.ToList();
                if (hasTag) next.RemoveAll(x => string.Equals(x, capturedTag, StringComparison.OrdinalIgnoreCase));
                else next.Add(capturedTag);
                await CoreBridge.SetTorrentTagsAsync(t.Id, next);
                await PollEngineAsync();
            };
            tagSub.Items.Add(ti);
        }
        if (allTags.Count > 0)
            tagSub.Items.Add(new MenuFlyoutSeparator());
        var newTagItem = new MenuFlyoutItem { Text = L10n.Get("ctx_new_tag"), Icon = new FontIcon { Glyph = "\uE710" } };
        newTagItem.Click += async (_, _) => await ShowAddTagDialogAsync(assignToTorrent: t);
        tagSub.Items.Add(newTagItem);
        var editTagsItem = new MenuFlyoutItem { Text = L10n.Get("ctx_edit_tags"), Icon = new FontIcon { Glyph = "\uE70F" } };
        editTagsItem.Click += async (_, _) => await ShowEditTorrentTagsDialogAsync(t);
        tagSub.Items.Add(editTagsItem);
        fly.Items.Add(tagSub);

        var renameItem = new MenuFlyoutItem { Text = L10n.Get("ctx_rename"), Icon = new FontIcon { Glyph = "\uE8AC" } };
        renameItem.Click += async (_, _) => await ShowRenameTorrentDialogAsync(t);
        fly.Items.Add(renameItem);

        var limItem = new MenuFlyoutItem { Text = L10n.Get("ctx_limits"), Icon = new FontIcon { Glyph = "\uEC49" } };
        limItem.Click += async (_, _) => await ShowTorrentLimitsDialogAsync(t);
        fly.Items.Add(limItem);

        fly.Items.Add(new MenuFlyoutSeparator());

        var openFolder = new MenuFlyoutItem { Text = L10n.Get("ctx_open_folder"), Icon = new FontIcon { Glyph = "\uE838" } };
        openFolder.Click += (_, _) =>
        {
            try
            {
                if (Directory.Exists(t.SavePath))
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{t.SavePath}\"") { UseShellExecute = true });
            }
            catch { }
        };
        fly.Items.Add(openFolder);

        var copyMag = new MenuFlyoutItem { Text = L10n.Get("ctx_copy_magnet"), Icon = new FontIcon { Glyph = "\uE71B" } };
        copyMag.Click += (_, _) => CopyTextToClipboard(t.MagnetUri);
        fly.Items.Add(copyMag);

        var copyHash = new MenuFlyoutItem { Text = L10n.Get("ctx_copy_hash"), Icon = new FontIcon { Glyph = "\uE8C8" } };
        copyHash.Click += (_, _) => CopyTextToClipboard(t.InfoHash);
        fly.Items.Add(copyHash);

        fly.Items.Add(new MenuFlyoutSeparator());

        var del = new MenuFlyoutItem { Text = L10n.Get("ctx_remove"), Icon = new FontIcon { Glyph = "\uE74D" } };
        del.Click += async (_, _) => await ShowRemoveTorrentDialogAsync(t);
        fly.Items.Add(del);

        return fly;
    }

    private void UpdateToolbarActionState()
    {
        bool hasSel = _selectedTorrentId.HasValue;
        ResumeBtn.IsEnabled = hasSel;
        PauseBtn.IsEnabled = hasSel;
        RemoveBtn.IsEnabled = hasSel;
        OpenFolderBtn.IsEnabled = hasSel;
        QueueUpBtn.IsEnabled = hasSel;
        QueueDownBtn.IsEnabled = hasSel;
    }

    // ==================== BOTTOM INSPECTOR ====================

    private void CollapseAllInspectorViews()
    {
        if (_inspectorGeneralLoaded) InspectorGeneralView.Visibility = Visibility.Collapsed;
        if (_inspectorTrackersLoaded) InspectorTrackersView.Visibility = Visibility.Collapsed;
        if (_inspectorPeersLoaded) InspectorPeersView.Visibility = Visibility.Collapsed;
        if (_inspectorContentLoaded) InspectorContentView.Visibility = Visibility.Collapsed;
        if (_inspectorSpeedLoaded) InspectorSpeedView.Visibility = Visibility.Collapsed;
    }

    private void EnsureGeneralKvRowsBuilt()
    {
        if (_generalKvRows is not null)
        {
            if (_generalKvThemeDirty)
            {
                _generalKvThemeDirty = false;
                var sec = ThemeTextSecondaryBrush;
                var pri = ThemeTextPrimaryBrush;
                string[] keys =
                {
                    L10n.Get("gen_downloaded"), L10n.Get("gen_uploaded"), L10n.Get("gen_down_speed"),
                    L10n.Get("gen_up_speed"), L10n.Get("gen_wasted"), L10n.Get("gen_save_path"),
                    L10n.Get("gen_hash"), L10n.Get("gen_added"), L10n.Get("gen_seeding_time"), L10n.Get("gen_category")
                };
                for (int i = 0; i < _generalKvRows.Length; i++)
                {
                    _generalKvRows[i].Key.Text = keys[i];
                    _generalKvRows[i].Key.Foreground = sec;
                    _generalKvRows[i].Val.Foreground = pri;
                }
            }
            return;
        }

        _generalKvThemeDirty = false;
        string[] labels =
        {
            L10n.Get("gen_downloaded"), L10n.Get("gen_uploaded"), L10n.Get("gen_down_speed"),
            L10n.Get("gen_up_speed"), L10n.Get("gen_wasted"), L10n.Get("gen_save_path"),
            L10n.Get("gen_hash"), L10n.Get("gen_added"), L10n.Get("gen_seeding_time"), L10n.Get("gen_category")
        };

        _generalKvRows = new (TextBlock Key, TextBlock Val)[10];
        GeneralTransferCol.Children.Clear();
        GeneralInfoCol.Children.Clear();
        for (int i = 0; i < 10; i++)
        {
            var (grid, kTb, vTb) = MakeKvRow(labels[i], string.Empty);
            _generalKvRows[i] = (kTb, vTb);
            if (i < 5) GeneralTransferCol.Children.Add(grid);
            else GeneralInfoCol.Children.Add(grid);
        }
    }

    private void UpdateInspectorUi()
    {
        UpdateInspectorTabStyles();
        if (_inspectorTab == "speed")
        {
            InspectorEmptyHint.Visibility = Visibility.Collapsed;
            CollapseAllInspectorViews();
            EnsureInspectorSpeedLoaded();
            InspectorSpeedView.Visibility = Visibility.Visible;
            RefreshCharts();
            return;
        }

        var selected = _selectedTorrentId.HasValue
            ? _snapshot?.Torrents.FirstOrDefault(t => t.Id == _selectedTorrentId.Value)
            : null;
        var detail = _selectedDetail;

        if (selected is null || detail is null || detail.Id != selected.Id)
        {
            _lastAnimatedInspectorHash = null;
            InspectorSelectedName.Text = string.Empty;
            CollapseAllInspectorViews();
            InspectorEmptyHint.Visibility = Visibility.Visible;
            return;
        }

        bool inspectorTorrentChanged = !string.Equals(_lastAnimatedInspectorHash, selected.InfoHash, StringComparison.OrdinalIgnoreCase);
        _lastAnimatedInspectorHash = selected.InfoHash;

        InspectorEmptyHint.Visibility = Visibility.Collapsed;
        InspectorSelectedName.Text = selected.Name;

        CollapseAllInspectorViews();

        bool dark = IsDarkTheme;

        if (_inspectorTab == "general")
        {
            EnsureInspectorGeneralLoaded();
            InspectorGeneralView.Visibility = Visibility.Visible;
            if (inspectorTorrentChanged) AnimateInspectorActiveView();

            _piecesMap?.UpdatePieces(selected.InfoHash, detail.PieceBuckets, detail.TotalPieces, selected.Finished, GetActiveAccentColor(), dark);
            PiecesSummaryText.Text = $"{detail.HavePieces} / {detail.TotalPieces}";

            EnsureGeneralKvRowsBuilt();
            var rows = _generalKvRows!;
            rows[0].Val.Text = $"{TorrentFormatHelper.FormatBytes(selected.ProgressBytes)} / {TorrentFormatHelper.FormatBytes(selected.TotalBytes)}";
            rows[1].Val.Text = $"{TorrentFormatHelper.FormatBytes(selected.UploadedBytes)}  ({L10n.Get("col_ratio")} {TorrentFormatHelper.FormatRatio(selected.Ratio)})";
            rows[2].Val.Text = $"{TorrentFormatHelper.FormatSpeed(selected.DownSpeedBps)} ({TorrentFormatHelper.FormatSpeedLimit(selected.DownLimitKib)})";
            rows[3].Val.Text = $"{TorrentFormatHelper.FormatSpeed(selected.UpSpeedBps)} ({TorrentFormatHelper.FormatSpeedLimit(selected.UpLimitKib)})";
            rows[4].Val.Text = TorrentFormatHelper.FormatBytes(detail.WastedBytes);
            rows[5].Val.Text = detail.SavePath;
            rows[6].Val.Text = detail.InfoHash;
            rows[7].Val.Text = TorrentFormatHelper.FormatTimestamp(selected.AddedUnixMs);
            rows[8].Val.Text = TorrentFormatHelper.FormatDuration(selected.SeedingSeconds);
            rows[9].Val.Text = string.IsNullOrWhiteSpace(selected.Category) ? "—" : selected.Category;
        }
        else if (_inspectorTab == "trackers")
        {
            EnsureInspectorTrackersLoaded();
            InspectorTrackersView.Visibility = Visibility.Visible;
            if (inspectorTorrentChanged) AnimateInspectorActiveView();

            string trSig = $"{detail.Id}|{detail.Trackers.Count}|{dark}|{L10n.Lang}|{string.Join("|", detail.Trackers.Select(static x => x.Url + ":" + x.Status))}";
            if (trSig == _lastTrackersRenderSig) return;
            _lastTrackersRenderSig = trSig;

            InspectorTrackersList.Children.Clear();
            foreach (var tr in detail.Trackers)
            {
                var row = new Grid { ColumnSpacing = 8, Padding = new Thickness(6, 3, 6, 3) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var urlTb = new TextBlock { Text = tr.Url, FontSize = 12, Foreground = ThemeTextPrimaryBrush, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                var stTb = new TextBlock { Text = tr.statusLabel(), FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Foreground = ThemeGreenBrush };

                var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
                var capturedUrl = tr.Url;
                var capturedTid = detail.Id;

                var editBtn = new Button { Width = 26, Height = 26, Padding = new Thickness(0), Background = _brushTransparent, BorderThickness = new Thickness(0), Content = new FontIcon { Glyph = "\uE70F", FontSize = 11 } };
                ToolTipService.SetToolTip(editBtn, L10n.Get("btn_edit"));
                editBtn.Click += async (_, _) => await ShowEditTrackerDialogAsync(capturedTid, capturedUrl);

                var copyBtn = new Button { Width = 26, Height = 26, Padding = new Thickness(0), Background = _brushTransparent, BorderThickness = new Thickness(0), Content = new FontIcon { Glyph = "\uE8C8", FontSize = 11 } };
                ToolTipService.SetToolTip(copyBtn, L10n.Get("btn_copy"));
                copyBtn.Click += (_, _) => CopyTextToClipboard(capturedUrl);

                var delBtn = new Button { Width = 26, Height = 26, Padding = new Thickness(0), Background = _brushTransparent, BorderThickness = new Thickness(0), Content = new FontIcon { Glyph = "\uE74D", FontSize = 11 } };
                ToolTipService.SetToolTip(delBtn, L10n.Get("btn_remove"));
                delBtn.Click += async (_, _) => { await CoreBridge.RemoveTrackerAsync(capturedTid, capturedUrl); await RefreshSelectedDetailAsync(); };

                actions.Children.Add(editBtn);
                actions.Children.Add(copyBtn);
                actions.Children.Add(delBtn);

                Grid.SetColumn(urlTb, 0);
                Grid.SetColumn(stTb, 1);
                Grid.SetColumn(actions, 2);
                row.Children.Add(urlTb);
                row.Children.Add(stTb);
                row.Children.Add(actions);
                InspectorTrackersList.Children.Add(row);
            }
            if (detail.Trackers.Count == 0)
            {
                InspectorTrackersList.Children.Add(new TextBlock
                {
                    Text = L10n.Get("insp_no_trackers"),
                    FontSize = 12,
                    Foreground = ThemeTextSecondaryBrush
                });
            }
        }
        else if (_inspectorTab == "peers")
        {
            EnsureInspectorPeersLoaded();
            InspectorPeersView.Visibility = Visibility.Visible;
            if (inspectorTorrentChanged) AnimateInspectorActiveView();

            ulong peerSum = 0;
            for (int i = 0; i < detail.Peers.Count; i++)
                peerSum += detail.Peers[i].DownloadedBytes + detail.Peers[i].UploadedBytes;
            string pSig = $"{detail.Id}|{detail.Peers.Count}|{peerSum}|{dark}|{L10n.Lang}";
            if (pSig == _lastPeersRenderSig) return;
            _lastPeersRenderSig = pSig;

            InspectorPeersList.Children.Clear();
            foreach (var p in detail.Peers)
            {
                var row = new Grid { ColumnSpacing = 10, Padding = new Thickness(6, 3, 6, 3) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });

                AddGridText(row, 0, p.Address, HorizontalAlignment.Left);
                AddGridText(row, 1, p.Client, HorizontalAlignment.Left);
                AddGridText(row, 2, p.Protocol.ToUpperInvariant(), HorizontalAlignment.Center);
                AddGridText(row, 3, $"↓ {TorrentFormatHelper.FormatBytes(p.DownloadedBytes)}", HorizontalAlignment.Right);
                AddGridText(row, 4, $"↑ {TorrentFormatHelper.FormatBytes(p.UploadedBytes)}", HorizontalAlignment.Right);
                AddGridText(row, 5, p.State, HorizontalAlignment.Right);
                InspectorPeersList.Children.Add(row);
            }
            if (detail.Peers.Count == 0)
            {
                InspectorPeersList.Children.Add(new TextBlock
                {
                    Text = L10n.Get("insp_no_peers"),
                    FontSize = 12,
                    Foreground = ThemeTextSecondaryBrush
                });
            }
        }
        else if (_inspectorTab == "content")
        {
            EnsureInspectorContentLoaded();
            InspectorContentView.Visibility = Visibility.Visible;
            if (inspectorTorrentChanged) AnimateInspectorActiveView();

            if (_lastFilesRenderedTorrentId != detail.Id || _lastFilesRenderedCount != detail.Files.Count)
            {
                _lastFilesRenderedTorrentId = detail.Id;
                _lastFilesRenderedCount = detail.Files.Count;
                InspectorFilesList.Children.Clear();
                _inspectorFileRows.Clear();
                foreach (var f in detail.Files)
                {
                    var row = new Grid { ColumnSpacing = 10 };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });

                    var cb = new CheckBox { IsChecked = f.Included, Content = f.Name, FontSize = 12, MinHeight = 26 };
                    var sz = new TextBlock { Text = TorrentFormatHelper.FormatBytes(f.Length), FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Foreground = ThemeTextSecondaryBrush };
                    var pct = new TextBlock { Text = TorrentFormatHelper.FormatPercent(f.ProgressPct), FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Foreground = ThemeTextPrimaryBrush };

                    Grid.SetColumn(cb, 0);
                    Grid.SetColumn(sz, 1);
                    Grid.SetColumn(pct, 2);
                    row.Children.Add(cb);
                    row.Children.Add(sz);
                    row.Children.Add(pct);
                    InspectorFilesList.Children.Add(row);
                    _inspectorFileRows.Add((f.Index, cb, pct));
                }
            }
            else
            {
                for (int i = 0; i < Math.Min(detail.Files.Count, _inspectorFileRows.Count); i++)
                    _inspectorFileRows[i].PctText.Text = TorrentFormatHelper.FormatPercent(detail.Files[i].ProgressPct);
            }
        }
    }

    private (Grid Row, TextBlock KeyText, TextBlock ValText) MakeKvRow(string key, string val)
    {
        var g = new Grid { ColumnSpacing = 8 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(128) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var k = new TextBlock { Text = key, FontSize = 11.5, Foreground = ThemeTextSecondaryBrush };
        var v = new TextBlock { Text = val, FontSize = 11.5, Foreground = ThemeTextPrimaryBrush, TextTrimming = TextTrimming.CharacterEllipsis, IsTextSelectionEnabled = true };
        Grid.SetColumn(k, 0);
        Grid.SetColumn(v, 1);
        g.Children.Add(k);
        g.Children.Add(v);
        return (g, k, v);
    }

    private void AddGridText(Grid g, int col, string text, HorizontalAlignment align)
    {
        var tb = new TextBlock { Text = text, FontSize = 11.5, Foreground = ThemeTextPrimaryBrush, HorizontalAlignment = align, TextTrimming = TextTrimming.CharacterEllipsis };
        Grid.SetColumn(tb, col);
        g.Children.Add(tb);
    }

    private void UpdateInspectorTabStyles()
    {
        bool dark = IsDarkTheme;
        var activeBg = dark ? _brushNavActiveDark : _brushNavActiveLight;
        var activeFg = ThemeTextPrimaryBrush;
        var inactiveFg = ThemeTextSecondaryBrush;

        TabGeneralBtn.Background = _inspectorTab == "general" ? activeBg : _brushTransparent;
        TabTrackersBtn.Background = _inspectorTab == "trackers" ? activeBg : _brushTransparent;
        TabPeersBtn.Background = _inspectorTab == "peers" ? activeBg : _brushTransparent;
        TabContentBtn.Background = _inspectorTab == "content" ? activeBg : _brushTransparent;
        TabSpeedBtn.Background = _inspectorTab == "speed" ? activeBg : _brushTransparent;

        TabGeneralText.Foreground = _inspectorTab == "general" ? activeFg : inactiveFg;
        TabTrackersText.Foreground = _inspectorTab == "trackers" ? activeFg : inactiveFg;
        TabPeersText.Foreground = _inspectorTab == "peers" ? activeFg : inactiveFg;
        TabContentText.Foreground = _inspectorTab == "content" ? activeFg : inactiveFg;
        TabSpeedText.Foreground = _inspectorTab == "speed" ? activeFg : inactiveFg;
    }

    // ==================== SECONDARY PAGES (RSS, SPEED, LOG, SETTINGS) ====================

    private void RefreshCharts()
    {
        if (_snapshot is null || _isWindowHiddenOrMinimized) return;
        bool dark = IsDarkTheme;
        var (downC, upC) = GetSpeedChartColors();
        if (_activePage == "transfers" && _inspectorVisible && _inspectorTab == "speed" && _inspectorSpeedLoaded)
            _inspectorSpeedChart?.UpdateData(_snapshot.SpeedHistory, downC, upC, dark);
        if (_activePage == "speed" && _speedPageLoaded)
            _fullSpeedChart?.UpdateData(_snapshot.SpeedHistory, downC, upC, dark);
    }

    private void UpdateSpeedPage(EngineSnapshotDto snap)
    {
        if (!_speedPageLoaded) return;
        var s = snap.Session;
        _numAnim.AnimateTo("speed_card_down", s.DownSpeedBps, v =>
        {
            SpeedCardDownVal.Text = TorrentFormatHelper.FormatSpeed((ulong)Math.Max(0, Math.Round(v)));
        }, durationMs: 420, epsilon: 16);
        SpeedCardDownTotal.Text = $"{L10n.Get("speed_session")}: {TorrentFormatHelper.FormatBytes(s.TotalDownloadedBytes)}";
        _numAnim.AnimateTo("speed_card_up", s.UpSpeedBps, v =>
        {
            SpeedCardUpVal.Text = TorrentFormatHelper.FormatSpeed((ulong)Math.Max(0, Math.Round(v)));
        }, durationMs: 420, epsilon: 16);
        SpeedCardUpTotal.Text = $"{L10n.Get("speed_session")}: {TorrentFormatHelper.FormatBytes(s.TotalUploadedBytes)}";
        SpeedCardPeersVal.Text = (s.PeersLiveTcp + s.PeersLiveUtp).ToString();
        SpeedCardPeersDetail.Text = $"TCP {s.PeersLiveTcp} · uTP {s.PeersLiveUtp}";
        SpeedCardDhtVal.Text = $"{s.DhtNodes} {L10n.Get("speed_nodes")}";
        SpeedCardUptimeVal.Text = TorrentFormatHelper.FormatDuration(s.UptimeSecs);
        RefreshCharts();
    }

    private void RefreshRssPage()
    {
        if (!_engineReady || !_rssPageLoaded) return;
        var state = CoreBridge.GetRssState();
        RssFeedsList.Children.Clear();
        foreach (var feed in state.Feeds)
        {
            bool sel = _selectedRssFeedId == feed.Id || (_selectedRssFeedId is null && state.Feeds[0].Id == feed.Id);
            if (_selectedRssFeedId is null) _selectedRssFeedId = feed.Id;

            var row = new Grid { ColumnSpacing = 6 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = sel ? GetCachedAccentFeedBg() : _brushTransparent,
                BorderThickness = new Thickness(0),
                Content = new TextBlock { Text = $"{feed.Title} ({feed.Items.Count})", FontSize = 12, Foreground = ThemeTextPrimaryBrush, TextTrimming = TextTrimming.CharacterEllipsis }
            };
            var fid = feed.Id;
            btn.Click += (_, _) => { _selectedRssFeedId = fid; RefreshRssPage(); };

            var del = new Button { Width = 26, Height = 26, Padding = new Thickness(0), Background = _brushTransparent, BorderThickness = new Thickness(0), Content = new FontIcon { Glyph = "\uE74D", FontSize = 11 } };
            del.Click += (_, _) => { CoreBridge.RemoveRssFeed(fid); if (_selectedRssFeedId == fid) _selectedRssFeedId = null; RefreshRssPage(); };

            Grid.SetColumn(btn, 0);
            Grid.SetColumn(del, 1);
            row.Children.Add(btn);
            row.Children.Add(del);
            RssFeedsList.Children.Add(row);
        }

        if (state.Feeds.Count == 0)
            RssFeedsList.Children.Add(new TextBlock { Text = L10n.Get("rss_no_feeds"), FontSize = 12, Foreground = ThemeTextSecondaryBrush });

        RssRulesList.Children.Clear();
        foreach (var rule in state.Rules)
        {
            var row = new Grid { ColumnSpacing = 6 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = $"{rule.Name} ({rule.MustContain})", FontSize = 12, Foreground = ThemeTextPrimaryBrush, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            var del = new Button { Width = 26, Height = 26, Padding = new Thickness(0), Background = _brushTransparent, BorderThickness = new Thickness(0), Content = new FontIcon { Glyph = "\uE74D", FontSize = 11 } };
            var rid = rule.Id;
            del.Click += (_, _) => { CoreBridge.RemoveRssRule(rid); RefreshRssPage(); };
            Grid.SetColumn(del, 1);
            row.Children.Add(del);
            RssRulesList.Children.Add(row);
        }
        if (state.Rules.Count == 0)
            RssRulesList.Children.Add(new TextBlock { Text = L10n.Get("rss_no_rules"), FontSize = 12, Foreground = ThemeTextSecondaryBrush });

        RssArticlesList.Children.Clear();
        var activeFeed = state.Feeds.FirstOrDefault(f => f.Id == _selectedRssFeedId) ?? state.Feeds.FirstOrDefault();
        if (activeFeed is not null)
        {
            foreach (var item in activeFeed.Items.Take(80))
            {
                var card = new Grid { ColumnSpacing = 10, Padding = new Thickness(8, 6, 8, 6) };
                card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                card.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var meta = new StackPanel { Spacing = 2 };
                meta.Children.Add(new TextBlock { Text = item.Title, FontSize = 12.5, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = ThemeTextPrimaryBrush, TextTrimming = TextTrimming.CharacterEllipsis });
                string sub = item.SizeBytes.HasValue ? $"{TorrentFormatHelper.FormatBytes(item.SizeBytes.Value)} · {item.Published}" : item.Published;
                meta.Children.Add(new TextBlock { Text = sub, FontSize = 11, Foreground = ThemeTextSecondaryBrush });

                var dlBtn = new Button { Content = L10n.Get("btn_download"), Height = 28, Padding = new Thickness(10, 0, 10, 0) };
                var url = item.TorrentUrl;
                dlBtn.Click += async (_, _) => await ShowAddTorrentDialogAsync(url, false);

                Grid.SetColumn(meta, 0);
                Grid.SetColumn(dlBtn, 1);
                card.Children.Add(meta);
                card.Children.Add(dlBtn);
                RssArticlesList.Children.Add(card);
            }
        }
        if (RssArticlesList.Children.Count == 0)
            RssArticlesList.Children.Add(new TextBlock { Text = L10n.Get("rss_no_articles"), FontSize = 12.5, Foreground = ThemeTextSecondaryBrush });
    }

    private void RefreshLogPage()
    {
        if (!_engineReady || !_logPageLoaded) return;
        var logs = CoreBridge.GetLogs();
        ulong lastTs = logs.Count > 0 ? logs[^1].TimestampUnixMs : 0;
        string sig = $"{logs.Count}|{lastTs}|{IsDarkTheme}";
        if (sig == _lastLogSig) return;
        _lastLogSig = sig;

        LogEntriesList.Children.Clear();
        foreach (var entry in logs.AsEnumerable().Reverse().Take(150))
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            row.Children.Add(new TextBlock
            {
                Text = TorrentFormatHelper.FormatTimestamp(entry.TimestampUnixMs),
                FontSize = 11.5,
                Foreground = ThemeTextTertiaryBrush
            });
            row.Children.Add(new TextBlock
            {
                Text = entry.Level.ToUpperInvariant(),
                FontSize = 11,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Width = 44,
                Foreground = entry.Level == "warn" ? ThemeAmberBrush : (entry.Level == "error" ? ThemeRedBrush : ThemeSkyBrush)
            });
            row.Children.Add(new TextBlock { Text = entry.Message, FontSize = 12, Foreground = ThemeTextPrimaryBrush, TextWrapping = TextWrapping.Wrap });
            LogEntriesList.Children.Add(row);
        }
    }

    // ==================== NAVIGATION & FLUENT COMPOSITION MOTION ====================

    private void SwitchPage(string page)
    {
        if (_activePage == page) return;
        _activePage = page;

        // Realize target x:Load="False" page lazily on first visit
        if (page == "rss") EnsureRssPageLoaded();
        else if (page == "speed") EnsureSpeedPageLoaded();
        else if (page == "log") EnsureLogPageLoaded();
        else if (page == "settings") EnsureSettingsPageLoaded();

        TransfersPage.Visibility = page == "transfers" ? Visibility.Visible : Visibility.Collapsed;
        if (_rssPageLoaded) RssPage.Visibility = page == "rss" ? Visibility.Visible : Visibility.Collapsed;
        if (_speedPageLoaded) SpeedPage.Visibility = page == "speed" ? Visibility.Visible : Visibility.Collapsed;
        if (_logPageLoaded) LogPage.Visibility = page == "log" ? Visibility.Visible : Visibility.Collapsed;
        if (_settingsPageLoaded) SettingsPage.Visibility = page == "settings" ? Visibility.Visible : Visibility.Collapsed;

        UIElement activeEl = page switch
        {
            "rss" => RssPage,
            "speed" => SpeedPage,
            "log" => LogPage,
            "settings" => SettingsPage,
            _ => TransfersPage
        };
        AnimateFluentReveal(activeEl);

        UpdateNavButtonStyles();
        _lastSidebarSig = string.Empty;
        if (_snapshot is not null) UpdateSidebarFilters(_snapshot);

        if (page == "rss" && _engineReady) RefreshRssPage();
        else if (page == "speed" && _snapshot is not null) UpdateSpeedPage(_snapshot);
        else if (page == "log" && _engineReady) RefreshLogPage();
        else if (page == "settings") EnsureSettingsPagePopulated();
    }

    private void UpdateNavButtonStyles()
    {
        bool dark = IsDarkTheme;
        var activeBg = dark ? _brushNavActiveDark : _brushNavActiveLight;
        NavRssBtn.Background = _activePage == "rss" ? activeBg : _brushTransparent;
        NavSpeedBtn.Background = _activePage == "speed" ? activeBg : _brushTransparent;
        NavLogBtn.Background = _activePage == "log" ? activeBg : _brushTransparent;
        NavSettingsBtn.Background = _activePage == "settings" ? activeBg : _brushTransparent;
    }

    private static void AnimateFluentReveal(UIElement target)
    {
        try
        {
            ElementCompositionPreview.SetIsTranslationEnabled(target, true);
            var visual = ElementCompositionPreview.GetElementVisual(target);
            var comp = visual.Compositor;

            var ease = comp.CreateCubicBezierEasingFunction(new Vector2(0.1f, 0.9f), new Vector2(0.2f, 1.0f));

            var fade = comp.CreateScalarKeyFrameAnimation();
            fade.InsertKeyFrame(0.0f, 0.0f);
            fade.InsertKeyFrame(1.0f, 1.0f, ease);
            fade.Duration = TimeSpan.FromMilliseconds(160);
            visual.StartAnimation("Opacity", fade);

            var slide = comp.CreateVector3KeyFrameAnimation();
            slide.InsertKeyFrame(0.0f, new Vector3(0, 8, 0));
            slide.InsertKeyFrame(1.0f, Vector3.Zero, ease);
            slide.Duration = TimeSpan.FromMilliseconds(180);
            visual.StartAnimation("Translation", slide);
        }
        catch { }
    }

    // ==================== SETTINGS BINDING ====================

    private void PopulateLanguageComboBox()
    {
        _isLoadingSettings = true;
        SetLanguageBox.Items.Clear();
        int selIdx = 0;
        for (int i = 0; i < L10n.SupportedLanguages.Count; i++)
        {
            var lang = L10n.SupportedLanguages[i];
            SetLanguageBox.Items.Add(new ComboBoxItem { Content = lang.NativeName, Tag = lang.Code });
            if (lang.Code == L10n.Lang) selIdx = i;
        }
        SetLanguageBox.SelectedIndex = selIdx;
        _isLoadingSettings = false;
    }

    private void LoadSettingsIntoControls()
    {
        _isLoadingSettings = true;
        SetSavePathBox.Text = _settings.DefaultSavePath;
        SetWatchFolderBox.Text = _settings.WatchFolder;
        SetWatchEnabledToggle.IsOn = _settings.WatchFolderEnabled;
        SetStartPausedToggle.IsOn = _settings.StartPaused;
        SetMaxRatioBox.Value = _settings.MaxRatio;
        SetMaxSeedMinsBox.Value = _settings.MaxSeedingMinutes;

        SetGlobalDownBox.Value = _settings.GlobalDownLimitKib;
        SetGlobalUpBox.Value = _settings.GlobalUpLimitKib;
        SetAltDownBox.Value = _settings.AltDownLimitKib;
        SetAltUpBox.Value = _settings.AltUpLimitKib;
        SetAltSchedToggle.IsOn = _settings.AltScheduleEnabled;

        SetPortBox.Value = _settings.ListenPort;
        SetMaxPeersBox.Value = _settings.MaxPeersPerTorrent;
        SetUpnpToggle.IsOn = _settings.EnableUpnp;
        SetDhtToggle.IsOn = _settings.EnableDht;
        SetUtpToggle.IsOn = _settings.EnableUtp;
        SetLsdToggle.IsOn = _settings.EnableLsd;
        SetProxyBox.Text = _settings.SocksProxyUrl;
        SetBlocklistBox.Text = _settings.BlocklistUrl;
        SetRssAutoToggle.IsOn = _settings.RssAutoDownload;
        SetDefaultTrackersBox.Text = string.Join(Environment.NewLine, _settings.DefaultTrackers ?? new List<string>());

        SetCloseToTrayToggle.IsOn = _settings.CloseToTray;
        SetConfirmDeleteToggle.IsOn = _settings.ConfirmOnDelete;
        SetNotifyToggle.IsOn = _settings.NotifyOnComplete;
        _isLoadingSettings = false;
    }

    private async Task RefreshStartupToggleAsync()
    {
        var st = await StartupManager.GetStatusAsync();
        _isLoadingSettings = true;
        SetStartupToggle.IsOn = st.IsEnabled;
        _isLoadingSettings = false;
    }

    // ==================== EVENT HANDLERS ====================

    private void NavPage_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is string page)
            SwitchPage(page);
    }

    private async void AddMagnetBtn_Click(object sender, RoutedEventArgs e)
    {
        await EnsureEngineReadyAsync();
        await ShowAddTorrentDialogAsync(null, false);
    }

    private async void AddFileBtn_Click(object sender, RoutedEventArgs e)
    {
        await EnsureEngineReadyAsync();
        var path = await PickTorrentFileAsync();
        if (!string.IsNullOrEmpty(path))
            await ShowAddTorrentDialogAsync(path, true);
    }

    private async void CreateTorrentBtn_Click(object sender, RoutedEventArgs e)
    {
        await EnsureEngineReadyAsync();
        await ShowCreateTorrentDialogAsync();
    }

    private async void ResumeSelected_Click(object sender, RoutedEventArgs e)
    {
        if (!_selectedTorrentId.HasValue) return;
        await CoreBridge.ResumeTorrentAsync(_selectedTorrentId.Value);
        await PollEngineAsync();
    }

    private async void PauseSelected_Click(object sender, RoutedEventArgs e)
    {
        if (!_selectedTorrentId.HasValue) return;
        await CoreBridge.PauseTorrentAsync(_selectedTorrentId.Value);
        await PollEngineAsync();
    }

    private async void RemoveSelected_Click(object sender, RoutedEventArgs e)
    {
        if (!_selectedTorrentId.HasValue) return;
        var t = _snapshot?.Torrents.FirstOrDefault(x => x.Id == _selectedTorrentId.Value);
        if (t is not null)
            await ShowRemoveTorrentDialogAsync(t);
    }

    private void OpenFolderSelected_Click(object sender, RoutedEventArgs e)
    {
        if (!_selectedTorrentId.HasValue) return;
        var t = _snapshot?.Torrents.FirstOrDefault(x => x.Id == _selectedTorrentId.Value);
        if (t is not null && Directory.Exists(t.SavePath))
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{t.SavePath}\"") { UseShellExecute = true }); }
            catch { }
        }
    }

    private async void QueueUpSelected_Click(object sender, RoutedEventArgs e)
    {
        if (!_selectedTorrentId.HasValue) return;
        await CoreBridge.MoveQueueAsync(_selectedTorrentId.Value, "up");
        await PollEngineAsync();
    }

    private async void QueueDownSelected_Click(object sender, RoutedEventArgs e)
    {
        if (!_selectedTorrentId.HasValue) return;
        await CoreBridge.MoveQueueAsync(_selectedTorrentId.Value, "down");
        await PollEngineAsync();
    }

    private async void ResumeAllBtn_Click(object sender, RoutedEventArgs e)
    {
        await CoreBridge.ResumeAllAsync();
        await PollEngineAsync();
    }

    private async void PauseAllBtn_Click(object sender, RoutedEventArgs e)
    {
        await CoreBridge.PauseAllAsync();
        await PollEngineAsync();
    }

    private void SetLoadPublicTrackersBtn_Click(object sender, RoutedEventArgs e)
    {
        var recommended = new[]
        {
            "udp://tracker.opentrackr.org:1337/announce",
            "udp://open.stealth.si:80/announce",
            "udp://tracker.torrent.eu.org:451/announce",
            "udp://exodus.desync.com:6969/announce",
            "udp://tracker.tiny-vps.com:6969/announce",
            "udp://tracker.moeking.me:6969/announce",
            "https://tracker.tamersunion.org:443/announce"
        };
        var existing = SetDefaultTrackersBox.Text
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        foreach (var tr in recommended)
            if (!existing.Contains(tr, StringComparer.OrdinalIgnoreCase))
                existing.Add(tr);
        SetDefaultTrackersBox.Text = string.Join(Environment.NewLine, existing);
    }

    private async void SetApplyTrackersAllBtn_Click(object sender, RoutedEventArgs e)
    {
        SaveSettingsBtn_Click(sender, e);
        var (count, err) = await CoreBridge.ApplyDefaultTrackersToAllAsync();
        if (!string.IsNullOrWhiteSpace(err))
        {
            await ShowMessageDialogAsync(L10n.Get("dlg_error_title"), err);
            return;
        }
        SetTrackersFeedback.Text = $"{L10n.Get("set_trackers_applied")} ({count})";
        SetTrackersFeedback.Visibility = Visibility.Visible;
        await PollEngineAsync();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _searchQuery = SearchBox.Text;
        RenderTransfers(forceRebuild: false);
    }

    private void SortHeader_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not string field) return;
        if (_sortField == field) _sortAsc = !_sortAsc;
        else { _sortField = field; _sortAsc = field is "name" or "state"; }
        RenderTransfers(forceRebuild: false);
    }

    private void ToggleInspectorBtn_Click(object sender, RoutedEventArgs e)
    {
        _inspectorVisible = !_inspectorVisible;
        InspectorPane.Visibility = _inspectorVisible ? Visibility.Visible : Visibility.Collapsed;
        if (_inspectorVisible)
        {
            AnimateFluentReveal(InspectorPane);
            _ = RefreshSelectedDetailAsync();
        }
        _settings = CoreBridge.SaveSettings(_settings with { ShowInspector = _inspectorVisible });
    }

    private void InspectorTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is string tab && _inspectorTab != tab)
        {
            _inspectorTab = tab;
            UpdateInspectorUi();
            AnimateInspectorActiveView();
        }
    }

    private void AnimateInspectorActiveView()
    {
        UIElement? view = _inspectorTab switch
        {
            "trackers" => _inspectorTrackersLoaded ? InspectorTrackersView : null,
            "peers" => _inspectorPeersLoaded ? InspectorPeersView : null,
            "content" => _inspectorContentLoaded ? InspectorContentView : null,
            "speed" => _inspectorSpeedLoaded ? InspectorSpeedView : null,
            _ => _inspectorGeneralLoaded ? InspectorGeneralView : null
        };
        if (view is not null && view.Visibility == Visibility.Visible)
            AnimateFluentReveal(view);
    }

    private async void AddTrackerInlineBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedTorrentId.HasValue)
            await ShowAddTrackerDialogAsync(_selectedTorrentId.Value);
    }

    private void CopyMagnetInlineBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedDetail is not null)
            CopyTextToClipboard(_selectedDetail.MagnetUri);
    }

    private void FilesSelectAllBtn_Click(object sender, RoutedEventArgs e)
    {
        foreach (var f in _inspectorFileRows) f.Box.IsChecked = true;
    }

    private void FilesSelectNoneBtn_Click(object sender, RoutedEventArgs e)
    {
        foreach (var f in _inspectorFileRows) f.Box.IsChecked = false;
    }

    private async void FilesApplyBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!_selectedTorrentId.HasValue) return;
        var selectedIndices = _inspectorFileRows.Where(f => f.Box.IsChecked == true).Select(f => f.Index).ToList();
        if (selectedIndices.Count == 0) return;
        await CoreBridge.UpdateOnlyFilesAsync(_selectedTorrentId.Value, selectedIndices);
        await RefreshSelectedDetailAsync();
    }

    private async void AddCategoryBtn_Click(object sender, RoutedEventArgs e) =>
        await ShowAddCategoryDialogAsync();

    private async void AddTagBtn_Click(object sender, RoutedEventArgs e) =>
        await ShowAddTagDialogAsync();

    private void StatusAltSpeedBtn_Click(object sender, RoutedEventArgs e) =>
        ToggleAltSpeed();

    private void ToggleAltSpeed()
    {
        _settings = CoreBridge.ToggleAltSpeed();
        _ = PollEngineAsync();
    }

    private async void StatusSpeedLimit_Click(object sender, RoutedEventArgs e) =>
        await ShowGlobalSpeedLimitDialogAsync();

    private async void RssAddFeedBtn_Click(object sender, RoutedEventArgs e) =>
        await ShowAddRssFeedDialogAsync();

    private async void RssRefreshAllBtn_Click(object sender, RoutedEventArgs e)
    {
        await CoreBridge.RefreshAllRssAsync();
        RefreshRssPage();
    }

    private async void RssAddRuleBtn_Click(object sender, RoutedEventArgs e) =>
        await ShowAddRssRuleDialogAsync();

    private void ClearLogsBtn_Click(object sender, RoutedEventArgs e)
    {
        CoreBridge.ClearLogs();
        _lastLogSig = string.Empty;
        RefreshLogPage();
    }

    private async void SetBrowseSaveBtn_Click(object sender, RoutedEventArgs e)
    {
        var p = await PickFolderAsync();
        if (!string.IsNullOrEmpty(p)) SetSavePathBox.Text = p;
    }

    private async void SetBrowseWatchBtn_Click(object sender, RoutedEventArgs e)
    {
        var p = await PickFolderAsync();
        if (!string.IsNullOrEmpty(p)) SetWatchFolderBox.Text = p;
    }

    private void SetLanguageBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingSettings) return;
        if (SetLanguageBox.SelectedItem is ComboBoxItem ci && ci.Tag is string code)
        {
            L10n.Lang = code;
            _settings = CoreBridge.SaveSettings(_settings with { Language = code });
            ApplyLocalization();
            ScheduleRebuildSettingsAppearance();
            _lastSidebarSig = string.Empty;
            if (_snapshot is not null) UpdateSidebarFilters(_snapshot);
            RenderTransfers(forceRebuild: true);
        }
    }

    private async void SetStartupToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isLoadingSettings) return;
        await StartupManager.SetEnabledAsync(SetStartupToggle.IsOn);
    }

    private async void RegisterAssocBtn_Click(object sender, RoutedEventArgs e)
    {
        bool ok = ProtocolRegistration.RegisterForCurrentUser();
        await ShowMessageDialogAsync(
            "Sator",
            ok ? L10n.Get("set_assoc_ok") : L10n.Get("set_assoc_fail"));
    }

    private void SaveSettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        static uint ToU32(double v) => (uint)Math.Max(0, double.IsNaN(v) ? 0 : v);
        static ushort ToU16(double v) => (ushort)Math.Clamp(double.IsNaN(v) ? 6881 : v, 0, 65535);

        var next = _settings with
        {
            DefaultSavePath = SetSavePathBox.Text.Trim(),
            WatchFolder = SetWatchFolderBox.Text.Trim(),
            WatchFolderEnabled = SetWatchEnabledToggle.IsOn,
            StartPaused = SetStartPausedToggle.IsOn,
            MaxRatio = double.IsNaN(SetMaxRatioBox.Value) ? 0.0 : Math.Max(0.0, SetMaxRatioBox.Value),
            MaxSeedingMinutes = ToU32(SetMaxSeedMinsBox.Value),
            GlobalDownLimitKib = ToU32(SetGlobalDownBox.Value),
            GlobalUpLimitKib = ToU32(SetGlobalUpBox.Value),
            AltDownLimitKib = ToU32(SetAltDownBox.Value),
            AltUpLimitKib = ToU32(SetAltUpBox.Value),
            AltScheduleEnabled = SetAltSchedToggle.IsOn,
            ListenPort = ToU16(SetPortBox.Value),
            MaxPeersPerTorrent = Math.Clamp(ToU32(SetMaxPeersBox.Value), 8u, 2000u),
            EnableUpnp = SetUpnpToggle.IsOn,
            EnableDht = SetDhtToggle.IsOn,
            EnableUtp = SetUtpToggle.IsOn,
            EnableLsd = SetLsdToggle.IsOn,
            SocksProxyUrl = SetProxyBox.Text.Trim(),
            BlocklistUrl = SetBlocklistBox.Text.Trim(),
            DefaultTrackers = SetDefaultTrackersBox.Text
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList(),
            RssAutoDownload = SetRssAutoToggle.IsOn,
            CloseToTray = SetCloseToTrayToggle.IsOn,
            ConfirmOnDelete = SetConfirmDeleteToggle.IsOn,
            NotifyOnComplete = SetNotifyToggle.IsOn
        };

        _settings = CoreBridge.SaveSettings(next);
        SettingsSavedHint.Text = L10n.Get("set_saved");
        SettingsSavedHint.Visibility = Visibility.Visible;
        _ = PollEngineAsync();
    }

    // ==================== DRAG & DROP + KEYBOARD SHORTCUTS ====================

    private void RootGrid_DragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems) || e.DataView.Contains(StandardDataFormats.Text))
            e.AcceptedOperation = DataPackageOperation.Copy;
    }

    private async void RootGrid_Drop(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            var items = await e.DataView.GetStorageItemsAsync();
            foreach (var item in items)
            {
                if (item is StorageFile sf && sf.Path.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase))
                {
                    await ShowAddTorrentDialogAsync(sf.Path, true);
                    break;
                }
            }
        }
        else if (e.DataView.Contains(StandardDataFormats.Text))
        {
            var text = (await e.DataView.GetTextAsync()).Trim();
            if (TorrentFormatHelper.IsMagnetOrTorrentSource(text))
                await ShowAddTorrentDialogAsync(text, false);
        }
    }

    private async void RootGrid_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var ctrl = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        var shift = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

        if (ctrl && e.Key == VirtualKey.O)
        {
            e.Handled = true;
            if (shift) await ShowAddTorrentDialogAsync(null, false);
            else
            {
                var p = await PickTorrentFileAsync();
                if (!string.IsNullOrEmpty(p)) await ShowAddTorrentDialogAsync(p, true);
            }
        }
        else if (ctrl && e.Key == VirtualKey.F)
        {
            e.Handled = true;
            SwitchPage("transfers");
            SearchBox.Focus(FocusState.Programmatic);
        }
        else if (e.Key == VirtualKey.F4)
        {
            e.Handled = true;
            ToggleInspectorBtn_Click(this, new RoutedEventArgs());
        }
        else if (e.Key == VirtualKey.Delete && _activePage == "transfers" && _selectedTorrentId.HasValue && SearchBox.FocusState == FocusState.Unfocused)
        {
            e.Handled = true;
            var t = _snapshot?.Torrents.FirstOrDefault(x => x.Id == _selectedTorrentId.Value);
            if (t is not null) await ShowRemoveTorrentDialogAsync(t);
        }
    }

    // ==================== LOCALIZATION APPLICATION ====================

    private void ApplyToolbarTooltips()
    {
        _tooltipsApplied = true;
        ToolTipService.SetToolTip(ResumeBtn, L10n.Get("ctx_resume"));
        ToolTipService.SetToolTip(PauseBtn, L10n.Get("ctx_pause"));
        ToolTipService.SetToolTip(RemoveBtn, L10n.Get("ctx_remove"));
        ToolTipService.SetToolTip(OpenFolderBtn, L10n.Get("ctx_open_folder"));
        ToolTipService.SetToolTip(QueueUpBtn, L10n.Get("ctx_q_up"));
        ToolTipService.SetToolTip(QueueDownBtn, L10n.Get("ctx_q_down"));
        ToolTipService.SetToolTip(ResumeAllBtn, L10n.Get("tray_resume_all"));
        ToolTipService.SetToolTip(PauseAllBtn, L10n.Get("tray_pause_all"));
        ToolTipService.SetToolTip(ToggleInspectorBtn, L10n.Get("btn_toggle_inspector"));
    }

    private void ApplyLocalization()
    {
        _hasAppliedNonEnglish = _hasAppliedNonEnglish || L10n.Lang != "en";
        _lastStatusBarSig = string.Empty;
        _lastPollIdleSig = string.Empty;
        RootGrid.FlowDirection = L10n.IsRtl() ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        SideStatusHeader.Text = L10n.Get("side_status");
        SideCategoriesHeader.Text = L10n.Get("side_categories");
        SideTagsHeader.Text = L10n.Get("side_tags");
        NavRssText.Text = L10n.Get("nav_rss");
        NavSpeedText.Text = L10n.Get("nav_speed");
        NavLogText.Text = L10n.Get("nav_log");
        NavSettingsText.Text = L10n.Get("nav_settings");

        AddMagnetText.Text = L10n.Get("btn_add_magnet");
        AddFileText.Text = L10n.Get("btn_open_torrent");
        CreateTorrentText.Text = L10n.Get("btn_create");
        SearchBox.PlaceholderText = L10n.Get("search_placeholder");
        if (_tooltipsApplied)
            ApplyToolbarTooltips();

        ColNameHeader.Text = L10n.Get("col_name");
        ColSizeHeader.Text = L10n.Get("col_size");
        ColProgressHeader.Text = L10n.Get("col_progress");
        ColStatusHeader.Text = L10n.Get("col_status");
        ColDownHeader.Text = L10n.Get("col_down");
        ColUpHeader.Text = L10n.Get("col_up");
        ColEtaHeader.Text = L10n.Get("col_eta");
        ColRatioHeader.Text = L10n.Get("col_ratio");
        ColPeersHeader.Text = L10n.Get("col_peers");

        if (_emptyStateLoaded) ApplyEmptyStateLocalization();

        TabGeneralText.Text = L10n.Get("tab_general");
        TabTrackersText.Text = L10n.Get("tab_trackers");
        TabPeersText.Text = L10n.Get("tab_peers");
        TabContentText.Text = L10n.Get("tab_content");
        TabSpeedText.Text = L10n.Get("tab_speed");
        InspectorEmptyHint.Text = L10n.Get("insp_empty");
        _generalKvThemeDirty = true;
        _lastTrackersRenderSig = string.Empty;
        _lastPeersRenderSig = string.Empty;

        if (_inspectorGeneralLoaded) PiecesLabel.Text = L10n.Get("gen_pieces");
        if (_inspectorTrackersLoaded)
        {
            AddTrackerInlineBtn.Content = L10n.Get("btn_add_tracker");
            CopyMagnetInlineBtn.Content = L10n.Get("ctx_copy_magnet");
        }
        if (_inspectorContentLoaded)
        {
            FilesSelectAllBtn.Content = L10n.Get("btn_select_all");
            FilesSelectNoneBtn.Content = L10n.Get("btn_select_none");
            FilesApplyBtn.Content = L10n.Get("btn_apply_selection");
        }

        if (_rssPageLoaded) ApplyRssPageLocalization();
        if (_speedPageLoaded) ApplySpeedPageLocalization();
        if (_logPageLoaded) ApplyLogPageLocalization();
        if (_settingsPageLoaded) ApplySettingsPageLocalization();
    }

    private void ApplyEmptyStateLocalization()
    {
        EmptyTitleText.Text = L10n.Get("empty_title");
        EmptySubtitleText.Text = L10n.Get("empty_subtitle");
        EmptyAddMagnetBtn.Content = L10n.Get("btn_add_magnet");
        EmptyAddFileBtn.Content = L10n.Get("btn_open_torrent");
    }

    private void ApplyRssPageLocalization()
    {
        RssPageTitle.Text = L10n.Get("rss_title");
        RssPageSubtitle.Text = L10n.Get("rss_subtitle");
        RssAddFeedBtn.Content = L10n.Get("rss_add_feed");
        RssRefreshAllBtn.Content = L10n.Get("rss_refresh_all");
        RssAddRuleBtn.Content = L10n.Get("rss_add_rule");
        RssFeedsHeader.Text = L10n.Get("rss_feeds");
        RssRulesHeader.Text = L10n.Get("rss_rules");
    }

    private void ApplySpeedPageLocalization()
    {
        SpeedPageTitle.Text = L10n.Get("speed_title");
        SpeedPageSubtitle.Text = L10n.Get("speed_subtitle");
        SpeedCardDownLabel.Text = L10n.Get("col_down");
        SpeedCardUpLabel.Text = L10n.Get("col_up");
        SpeedCardPeersLabel.Text = L10n.Get("speed_peers");
        SpeedCardDhtLabel.Text = L10n.Get("speed_dht_uptime");
    }

    private void ApplyLogPageLocalization()
    {
        LogPageTitle.Text = L10n.Get("nav_log");
        LogPageSubtitle.Text = L10n.Get("log_subtitle");
        ClearLogsBtn.Content = L10n.Get("btn_clear_log");
    }

    private void ApplySettingsPageLocalization()
    {
        SettingsPageTitle.Text = L10n.Get("nav_settings");
        SettingsPageSubtitle.Text = L10n.Get("set_subtitle");
        SetDownloadsHeader.Text = L10n.Get("set_downloads_hdr");
        SetSavePathLabel.Text = L10n.Get("set_save_path");
        SetBrowseSaveBtn.Content = L10n.Get("btn_browse");
        SetWatchFolderLabel.Text = L10n.Get("set_watch_folder");
        SetBrowseWatchBtn.Content = L10n.Get("btn_browse");
        SetWatchEnabledLabel.Text = L10n.Get("set_watch_enabled");
        SetStartPausedLabel.Text = L10n.Get("set_start_paused");
        SetMaxRatioLabel.Text = L10n.Get("set_max_ratio");
        SetMaxSeedMinsLabel.Text = L10n.Get("set_max_seed_mins");
        SetSpeedHeader.Text = L10n.Get("set_speed_hdr");
        SetGlobalDownLabel.Text = L10n.Get("set_global_down");
        SetGlobalUpLabel.Text = L10n.Get("set_global_up");
        SetAltDownLabel.Text = L10n.Get("set_alt_down");
        SetAltUpLabel.Text = L10n.Get("set_alt_up");
        SetAltSchedLabel.Text = L10n.Get("set_alt_sched");
        SetConnectionHeader.Text = L10n.Get("set_conn_hdr");
        SetPortLabel.Text = L10n.Get("set_port");
        SetMaxPeersLabel.Text = L10n.Get("set_max_peers");
        SetUpnpLabel.Text = L10n.Get("set_upnp");
        SetDhtLabel.Text = L10n.Get("set_dht");
        SetUtpLabel.Text = L10n.Get("set_utp");
        SetLsdLabel.Text = L10n.Get("set_lsd");
        SetProxyLabel.Text = L10n.Get("set_proxy");
        SetBlocklistLabel.Text = L10n.Get("set_blocklist");
        SetRssAutoLabel.Text = L10n.Get("set_rss_auto");
        SetTrackersHeader.Text = L10n.Get("set_trackers_hdr");
        SetTrackersDesc.Text = L10n.Get("set_trackers_desc");
        SetLoadPublicTrackersBtn.Content = L10n.Get("set_load_public_trackers");
        SetApplyTrackersAllBtn.Content = L10n.Get("set_apply_trackers_all");
        SetBehaviorHeader.Text = L10n.Get("set_behavior_hdr");
        SetLanguageLabel.Text = L10n.Get("set_language");
        SetStartupLabel.Text = L10n.Get("set_startup");
        SetCloseToTrayLabel.Text = L10n.Get("set_close_tray");
        SetConfirmDeleteLabel.Text = L10n.Get("set_confirm_del");
        SetNotifyLabel.Text = L10n.Get("set_notify");
        RegisterAssocBtn.Content = L10n.Get("set_assoc_btn");
        SaveSettingsBtn.Content = L10n.Get("btn_save");
    }
}

internal static class TrackerDtoExtensions
{
    public static string statusLabel(this TrackerDto tr) => tr.Status switch
    {
        "working" => L10n.Get("tr_working"),
        "custom" => L10n.Get("tr_custom"),
        _ => L10n.Get("tr_idle")
    };
}

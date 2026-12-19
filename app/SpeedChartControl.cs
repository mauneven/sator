using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace Sator;

/// Ultra-lightweight pure WinUI 3 Composition vector Download/Upload Speed Chart (zero Win2D / zero WebView2).
/// Reuses all grid lines, axis labels, series polygons/polylines, tooltip rows, and brushes in-place (zero per-tick churn).
public sealed class SpeedChartControl : Grid
{
    private const int GridLines = 3;
    private const double PadLeft = 74.0;
    private const double PadRight = 14.0;
    private const double PadTop = 12.0;
    private const double PadBottom = 16.0;

    private static readonly SolidColorBrush BrushTransparent = new(Colors.Transparent);
    private static readonly SolidColorBrush BrushGridDark = new(Color.FromArgb(24, 255, 255, 255));
    private static readonly SolidColorBrush BrushGridLight = new(Color.FromArgb(22, 0, 0, 0));
    private static readonly SolidColorBrush BrushLabelDark = new(Color.FromArgb(150, 255, 255, 255));
    private static readonly SolidColorBrush BrushLabelLight = new(Color.FromArgb(114, 0, 0, 0));
    private static readonly SolidColorBrush BrushEmptyDark = new(Color.FromArgb(140, 255, 255, 255));
    private static readonly SolidColorBrush BrushEmptyLight = new(Color.FromArgb(114, 0, 0, 0));
    private static readonly SolidColorBrush BrushCrosshairDark = new(Color.FromArgb(110, 255, 255, 255));
    private static readonly SolidColorBrush BrushCrosshairLight = new(Color.FromArgb(84, 0, 0, 0));
    private static readonly SolidColorBrush BrushTooltipBgDark = new(Color.FromArgb(238, 18, 22, 28));
    private static readonly SolidColorBrush BrushTooltipBgLight = new(Color.FromArgb(247, 255, 255, 255));
    private static readonly SolidColorBrush BrushTooltipBorderDark = new(Color.FromArgb(56, 255, 255, 255));
    private static readonly SolidColorBrush BrushTooltipBorderLight = new(Color.FromArgb(34, 0, 0, 0));
    private static readonly SolidColorBrush BrushTooltipTextDark = new(Color.FromArgb(242, 255, 255, 255));
    private static readonly SolidColorBrush BrushTooltipTextLight = new(Color.FromArgb(228, 0, 0, 0));

    private readonly Canvas _canvas;
    private readonly Line[] _gridLines = new Line[GridLines + 1];
    private readonly TextBlock[] _gridLabels = new TextBlock[GridLines + 1];
    private readonly Polygon _downArea;
    private readonly Polyline _downLine;
    private readonly Polygon _upArea;
    private readonly Polyline _upLine;
    private readonly Line _crosshair;
    private readonly Border _tooltipBox;
    private readonly Ellipse _tooltipDownDot;
    private readonly TextBlock _tooltipDownText;
    private readonly Ellipse _tooltipUpDot;
    private readonly TextBlock _tooltipUpText;
    private readonly TextBlock _emptyLabel;

    private IReadOnlyList<SpeedSampleDto> _samples = Array.Empty<SpeedSampleDto>();
    private Color _downColor = Color.FromArgb(255, 56, 189, 248);
    private Color _upColor = Color.FromArgb(255, 52, 211, 153);
    private bool _isDark = true;
    private double? _hoverX;
    private string _lastRenderSig = string.Empty;
    private Color _styledDownColor;
    private Color _styledUpColor;
    private bool? _styledIsDark;

    public SpeedChartControl()
    {
        Background = BrushTransparent;

        _canvas = new Canvas
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            IsHitTestVisible = false
        };
        Children.Add(_canvas);

        for (int g = 0; g <= GridLines; g++)
        {
            var line = new Line { StrokeThickness = 1, Visibility = Visibility.Collapsed };
            var tb = new TextBlock
            {
                FontSize = 10.5,
                Width = PadLeft - 8,
                TextAlignment = TextAlignment.Right,
                Visibility = Visibility.Collapsed
            };
            _gridLines[g] = line;
            _gridLabels[g] = tb;
            _canvas.Children.Add(line);
            _canvas.Children.Add(tb);
        }

        _downArea = new Polygon { Visibility = Visibility.Collapsed };
        _downLine = new Polyline { StrokeThickness = 2.0, StrokeLineJoin = PenLineJoin.Round, Visibility = Visibility.Collapsed };
        _upArea = new Polygon { Visibility = Visibility.Collapsed };
        _upLine = new Polyline { StrokeThickness = 2.0, StrokeLineJoin = PenLineJoin.Round, Visibility = Visibility.Collapsed };
        _canvas.Children.Add(_downArea);
        _canvas.Children.Add(_downLine);
        _canvas.Children.Add(_upArea);
        _canvas.Children.Add(_upLine);

        _crosshair = new Line
        {
            StrokeThickness = 1,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };
        _canvas.Children.Add(_crosshair);

        _tooltipDownDot = new Ellipse { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center };
        _tooltipDownText = new TextBlock { FontSize = 11.5 };
        var downRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        downRow.Children.Add(_tooltipDownDot);
        downRow.Children.Add(_tooltipDownText);

        _tooltipUpDot = new Ellipse { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center };
        _tooltipUpText = new TextBlock { FontSize = 11.5 };
        var upRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        upRow.Children.Add(_tooltipUpDot);
        upRow.Children.Add(_tooltipUpText);

        var tooltipStack = new StackPanel { Spacing = 3 };
        tooltipStack.Children.Add(downRow);
        tooltipStack.Children.Add(upRow);

        _tooltipBox = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 6, 10, 6),
            BorderThickness = new Thickness(1),
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            Child = tooltipStack
        };
        _canvas.Children.Add(_tooltipBox);

        _emptyLabel = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 12.5,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };
        Children.Add(_emptyLabel);

        SizeChanged += (_, _) => Redraw();
        PointerMoved += (_, e) => { _hoverX = e.GetCurrentPoint(this).Position.X; UpdateCrosshair(); };
        PointerExited += (_, _) =>
        {
            _hoverX = null;
            _crosshair.Visibility = Visibility.Collapsed;
            _tooltipBox.Visibility = Visibility.Collapsed;
        };
        ActualThemeChanged += (_, _) =>
        {
            DispatcherQueue?.TryEnqueue(() =>
            {
                bool nextDark = ActualTheme == ElementTheme.Dark;
                if (nextDark != _isDark)
                {
                    _isDark = nextDark;
                    Redraw();
                }
            });
        };
    }

    public void UpdateData(IReadOnlyList<SpeedSampleDto> samples, Color downColor, Color upColor, bool isDark)
    {
        _samples = samples;
        _downColor = downColor;
        _upColor = upColor;
        _isDark = isDark;
        Redraw();
    }

    private void SyncBrushesIfNeeded()
    {
        if (_styledIsDark == _isDark && _styledDownColor == _downColor && _styledUpColor == _upColor)
            return;

        _styledIsDark = _isDark;
        _styledDownColor = _downColor;
        _styledUpColor = _upColor;

        var gridBrush = _isDark ? BrushGridDark : BrushGridLight;
        var labelBrush = _isDark ? BrushLabelDark : BrushLabelLight;
        for (int g = 0; g <= GridLines; g++)
        {
            _gridLines[g].Stroke = gridBrush;
            _gridLabels[g].Foreground = labelBrush;
        }

        _emptyLabel.Foreground = _isDark ? BrushEmptyDark : BrushEmptyLight;
        _crosshair.Stroke = _isDark ? BrushCrosshairDark : BrushCrosshairLight;
        _tooltipBox.Background = _isDark ? BrushTooltipBgDark : BrushTooltipBgLight;
        _tooltipBox.BorderBrush = _isDark ? BrushTooltipBorderDark : BrushTooltipBorderLight;
        var tipFg = _isDark ? BrushTooltipTextDark : BrushTooltipTextLight;
        _tooltipDownText.Foreground = tipFg;
        _tooltipUpText.Foreground = tipFg;

        var downStroke = new SolidColorBrush(_downColor);
        var upStroke = new SolidColorBrush(_upColor);
        _downLine.Stroke = downStroke;
        _upLine.Stroke = upStroke;
        _tooltipDownDot.Fill = downStroke;
        _tooltipUpDot.Fill = upStroke;
        _downArea.Fill = CreateAreaGradient(_downColor, _isDark);
        _upArea.Fill = CreateAreaGradient(_upColor, _isDark);
    }

    private static LinearGradientBrush CreateAreaGradient(Color color, bool isDark)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        brush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(isDark ? (byte)46 : (byte)54, color.R, color.G, color.B), Offset = 0 });
        brush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0, color.R, color.G, color.B), Offset = 1 });
        return brush;
    }

    private void SetPlotVisibility(Visibility vis)
    {
        for (int g = 0; g <= GridLines; g++)
        {
            _gridLines[g].Visibility = vis;
            _gridLabels[g].Visibility = vis;
        }
        _downArea.Visibility = vis;
        _downLine.Visibility = vis;
        _upArea.Visibility = vis;
        _upLine.Visibility = vis;
    }

    private void Redraw()
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 60 || h < 40) return;

        ulong lastTs = _samples.Count > 0 ? _samples[^1].TimestampUnixMs : 0;
        ulong lastDown = _samples.Count > 0 ? _samples[^1].DownBps : 0;
        ulong lastUp = _samples.Count > 0 ? _samples[^1].UpBps : 0;
        string sig = $"{_samples.Count}|{lastTs}|{lastDown}|{lastUp}|{_downColor}|{_upColor}|{_isDark}|{(int)w}x{(int)h}";
        if (sig == _lastRenderSig) return;
        _lastRenderSig = sig;

        SyncBrushesIfNeeded();

        if (_samples.Count < 2)
        {
            SetPlotVisibility(Visibility.Collapsed);
            _crosshair.Visibility = Visibility.Collapsed;
            _tooltipBox.Visibility = Visibility.Collapsed;
            _emptyLabel.Text = L10n.Get("speed_graph_empty");
            _emptyLabel.Visibility = Visibility.Visible;
            return;
        }

        _emptyLabel.Visibility = Visibility.Collapsed;
        SetPlotVisibility(Visibility.Visible);

        double plotW = Math.Max(1.0, w - PadLeft - PadRight);
        double plotH = Math.Max(1.0, h - PadTop - PadBottom);

        ulong peak = 1024;
        for (int i = 0; i < _samples.Count; i++)
        {
            if (_samples[i].DownBps > peak) peak = _samples[i].DownBps;
            if (_samples[i].UpBps > peak) peak = _samples[i].UpBps;
        }
        double maxY = peak * 1.15;

        for (int g = 0; g <= GridLines; g++)
        {
            double gy = PadTop + plotH * (g / (double)GridLines);
            var line = _gridLines[g];
            line.X1 = PadLeft;
            line.Y1 = gy;
            line.X2 = PadLeft + plotW;
            line.Y2 = gy;

            double yVal = maxY * (1.0 - g / (double)GridLines);
            var tb = _gridLabels[g];
            tb.Text = TorrentFormatHelper.FormatSpeed((ulong)Math.Max(0, yVal));
            Canvas.SetLeft(tb, 0);
            Canvas.SetTop(tb, gy - 7);
        }

        UpdateSeriesPoints(_downArea, _downLine, plotW, plotH, maxY, isDownload: true);
        UpdateSeriesPoints(_upArea, _upLine, plotW, plotH, maxY, isDownload: false);
        UpdateCrosshair();
    }

    private void UpdateSeriesPoints(Polygon area, Polyline line, double plotW, double plotH, double maxY, bool isDownload)
    {
        int n = _samples.Count;
        var linePts = new PointCollection();
        var fillPts = new PointCollection { new Point(PadLeft, PadTop + plotH) };

        double invDenom = 1.0 / (n - 1);
        double invMaxY = 1.0 / maxY;
        double lastX = PadLeft + plotW;
        for (int i = 0; i < n; i++)
        {
            ulong val = isDownload ? _samples[i].DownBps : _samples[i].UpBps;
            double nx = i * invDenom;
            double ny = Math.Clamp(val * invMaxY, 0.0, 1.0);
            double px = PadLeft + nx * plotW;
            double py = PadTop + (1.0 - ny) * plotH;
            var pt = new Point(px, py);
            linePts.Add(pt);
            fillPts.Add(pt);
            lastX = px;
        }
        fillPts.Add(new Point(lastX, PadTop + plotH));

        area.Points = fillPts;
        line.Points = linePts;
    }

    private void UpdateCrosshair()
    {
        double w = ActualWidth;
        double h = ActualHeight;
        double plotW = Math.Max(1.0, w - PadLeft - PadRight);
        double plotH = Math.Max(1.0, h - PadTop - PadBottom);

        if (!_hoverX.HasValue || _samples.Count < 2 || _hoverX.Value < PadLeft || _hoverX.Value > PadLeft + plotW)
        {
            _crosshair.Visibility = Visibility.Collapsed;
            _tooltipBox.Visibility = Visibility.Collapsed;
            return;
        }

        double hx = _hoverX.Value;
        double norm = (hx - PadLeft) / plotW;
        int idx = Math.Clamp((int)Math.Round(norm * (_samples.Count - 1)), 0, _samples.Count - 1);
        var sample = _samples[idx];

        _crosshair.X1 = hx;
        _crosshair.X2 = hx;
        _crosshair.Y1 = PadTop;
        _crosshair.Y2 = PadTop + plotH;
        _crosshair.Visibility = Visibility.Visible;

        _tooltipDownText.Text = $"{L10n.Get("col_down")}: {TorrentFormatHelper.FormatSpeed(sample.DownBps)}";
        _tooltipUpText.Text = $"{L10n.Get("col_up")}: {TorrentFormatHelper.FormatSpeed(sample.UpBps)}";
        _tooltipBox.Visibility = Visibility.Visible;

        double bx = hx + 12 + 190 <= w ? hx + 12 : Math.Max(PadLeft + 4, hx - 200);
        Canvas.SetLeft(_tooltipBox, bx);
        Canvas.SetTop(_tooltipBox, PadTop + 4);
    }
}

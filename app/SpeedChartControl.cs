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
public sealed class SpeedChartControl : Grid
{
    private readonly Canvas _canvas;
    private readonly Line _crosshair;
    private readonly Border _tooltipBox;
    private readonly StackPanel _tooltipStack;
    private readonly TextBlock _emptyLabel;

    private IReadOnlyList<SpeedSampleDto> _samples = Array.Empty<SpeedSampleDto>();
    private Color _downColor = Color.FromArgb(255, 56, 189, 248);
    private Color _upColor = Color.FromArgb(255, 52, 211, 153);
    private bool _isDark = true;
    private double? _hoverX;
    private string _lastRenderSig = string.Empty;

    private const double PadLeft = 74.0;
    private const double PadRight = 14.0;
    private const double PadTop = 12.0;
    private const double PadBottom = 16.0;

    public SpeedChartControl()
    {
        Background = new SolidColorBrush(Colors.Transparent);

        _canvas = new Canvas
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            IsHitTestVisible = false
        };
        Children.Add(_canvas);

        _crosshair = new Line
        {
            StrokeThickness = 1,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };

        _tooltipStack = new StackPanel { Spacing = 3 };
        _tooltipBox = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 6, 10, 6),
            BorderThickness = new Thickness(1),
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            Child = _tooltipStack
        };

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

        _canvas.Children.Clear();

        double plotW = Math.Max(1.0, w - PadLeft - PadRight);
        double plotH = Math.Max(1.0, h - PadTop - PadBottom);

        if (_samples.Count < 2)
        {
            _emptyLabel.Text = L10n.Get("speed_graph_empty");
            _emptyLabel.Foreground = new SolidColorBrush(_isDark
                ? Color.FromArgb(140, 255, 255, 255)
                : Color.FromArgb(114, 0, 0, 0));
            _emptyLabel.Visibility = Visibility.Visible;
            return;
        }
        _emptyLabel.Visibility = Visibility.Collapsed;

        ulong peak = 1024;
        for (int i = 0; i < _samples.Count; i++)
        {
            if (_samples[i].DownBps > peak) peak = _samples[i].DownBps;
            if (_samples[i].UpBps > peak) peak = _samples[i].UpBps;
        }
        double maxY = peak * 1.15;

        var gridBrush = new SolidColorBrush(_isDark ? Color.FromArgb(24, 255, 255, 255) : Color.FromArgb(22, 0, 0, 0));
        var labelBrush = new SolidColorBrush(_isDark ? Color.FromArgb(150, 255, 255, 255) : Color.FromArgb(114, 0, 0, 0));

        const int gridLines = 3;
        for (int g = 0; g <= gridLines; g++)
        {
            double gy = PadTop + plotH * (g / (double)gridLines);
            _canvas.Children.Add(new Line { X1 = PadLeft, Y1 = gy, X2 = PadLeft + plotW, Y2 = gy, Stroke = gridBrush, StrokeThickness = 1 });
            double yVal = maxY * (1.0 - g / (double)gridLines);
            var tb = new TextBlock
            {
                Text = TorrentFormatHelper.FormatSpeed((ulong)Math.Max(0, yVal)),
                FontSize = 10.5,
                Width = PadLeft - 8,
                TextAlignment = TextAlignment.Right,
                Foreground = labelBrush
            };
            Canvas.SetLeft(tb, 0);
            Canvas.SetTop(tb, gy - 7);
            _canvas.Children.Add(tb);
        }

        DrawSeries(plotW, plotH, maxY, s => s.DownBps, _downColor);
        DrawSeries(plotW, plotH, maxY, s => s.UpBps, _upColor);

        _canvas.Children.Add(_crosshair);
        _canvas.Children.Add(_tooltipBox);
        UpdateCrosshair();
    }

    private void DrawSeries(double plotW, double plotH, double maxY, Func<SpeedSampleDto, ulong> selector, Color color)
    {
        int n = _samples.Count;
        var linePts = new PointCollection();
        var fillPts = new PointCollection { new Point(PadLeft, PadTop + plotH) };

        double lastX = PadLeft + plotW;
        for (int i = 0; i < n; i++)
        {
            double nx = i / (double)(n - 1);
            double ny = Math.Clamp(selector(_samples[i]) / maxY, 0.0, 1.0);
            double px = PadLeft + nx * plotW;
            double py = PadTop + (1.0 - ny) * plotH;
            var pt = new Point(px, py);
            linePts.Add(pt);
            fillPts.Add(pt);
            lastX = px;
        }
        fillPts.Add(new Point(lastX, PadTop + plotH));

        var areaBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        areaBrush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(_isDark ? (byte)46 : (byte)54, color.R, color.G, color.B), Offset = 0 });
        areaBrush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0, color.R, color.G, color.B), Offset = 1 });

        _canvas.Children.Add(new Polygon { Points = fillPts, Fill = areaBrush });
        _canvas.Children.Add(new Polyline
        {
            Points = linePts,
            Stroke = new SolidColorBrush(color),
            StrokeThickness = 2.0,
            StrokeLineJoin = PenLineJoin.Round
        });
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
        _crosshair.Stroke = new SolidColorBrush(_isDark ? Color.FromArgb(110, 255, 255, 255) : Color.FromArgb(84, 0, 0, 0));
        _crosshair.Visibility = Visibility.Visible;

        _tooltipStack.Children.Clear();
        _tooltipStack.Children.Add(MakeTooltipRow(_downColor, $"{L10n.Get("col_down")}: {TorrentFormatHelper.FormatSpeed(sample.DownBps)}"));
        _tooltipStack.Children.Add(MakeTooltipRow(_upColor, $"{L10n.Get("col_up")}: {TorrentFormatHelper.FormatSpeed(sample.UpBps)}"));

        _tooltipBox.Background = new SolidColorBrush(_isDark ? Color.FromArgb(238, 18, 22, 28) : Color.FromArgb(247, 255, 255, 255));
        _tooltipBox.BorderBrush = new SolidColorBrush(_isDark ? Color.FromArgb(56, 255, 255, 255) : Color.FromArgb(34, 0, 0, 0));
        _tooltipBox.Visibility = Visibility.Visible;

        double bx = hx + 12 + 190 <= w ? hx + 12 : Math.Max(PadLeft + 4, hx - 200);
        Canvas.SetLeft(_tooltipBox, bx);
        Canvas.SetTop(_tooltipBox, PadTop + 4);
    }

    private StackPanel MakeTooltipRow(Color dotColor, string text)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        row.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = new SolidColorBrush(dotColor), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 11.5,
            Foreground = new SolidColorBrush(_isDark ? Color.FromArgb(242, 255, 255, 255) : Color.FromArgb(228, 0, 0, 0))
        });
        return row;
    }
}

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Sator;

/// Pixel-exact BitTorrent Pieces Matrix Grid:
/// Clean 1:1 rounded squares with smooth Height-based bottom-up fill (zero Scale distortion, zero clipped-border artifacts).
public sealed class PiecesMapControl : Grid
{
    private sealed class PieceCell
    {
        public required Border BaseRect { get; init; }
        public required Border FillRect { get; init; }
        public required Border HoverFrame { get; init; }
        public double LastFraction { get; set; } = -1.0;
    }

    private readonly Border _frame;
    private readonly Canvas _canvas;
    private readonly Border _hoverBadgePill;
    private readonly TextBlock _hoverBadge;
    private readonly SmoothNumberAnimator _cellAnim = new();

    private IReadOnlyList<byte> _buckets = Array.Empty<byte>();
    private uint _totalPieces;
    private string _currentTorrentHash = string.Empty;
    private Color _fillColor = Color.FromArgb(255, 56, 189, 248);
    private bool _isDark = true;

    private int _cols;
    private int _rows;
    private double _cellSize;
    private double _cellPitch;
    private double _originX;
    private double _originY;
    private int _hoverIndex = -1;

    private PieceCell[] _cells = Array.Empty<PieceCell>();
    private double _lastLayoutW;
    private double _lastLayoutH;

    // Cached reusable brushes (zero per-tick / per-hover allocations)
    private static readonly SolidColorBrush BrushFrameBgDark = new(Color.FromArgb(18, 255, 255, 255));
    private static readonly SolidColorBrush BrushFrameBgLight = new(Color.FromArgb(255, 246, 248, 251));
    private static readonly SolidColorBrush BrushFrameBorderDark = new(Color.FromArgb(24, 255, 255, 255));
    private static readonly SolidColorBrush BrushFrameBorderLight = new(Color.FromArgb(20, 0, 0, 0));
    private static readonly SolidColorBrush BrushTrackDark = new(Color.FromArgb(30, 255, 255, 255));
    private static readonly SolidColorBrush BrushTrackLight = new(Color.FromArgb(255, 226, 230, 238));
    private static readonly SolidColorBrush BrushHoverTextDark = new(Color.FromArgb(242, 255, 255, 255));
    private static readonly SolidColorBrush BrushHoverTextLight = new(Color.FromArgb(228, 0, 0, 0));
    private static readonly SolidColorBrush BrushHoverBgDark = new(Color.FromArgb(224, 18, 20, 26));
    private static readonly SolidColorBrush BrushHoverBgLight = new(Color.FromArgb(240, 255, 255, 255));
    private static readonly SolidColorBrush BrushHoverBorderDark = new(Color.FromArgb(46, 255, 255, 255));
    private static readonly SolidColorBrush BrushHoverBorderLight = new(Color.FromArgb(28, 0, 0, 0));
    private static readonly SolidColorBrush BrushHoverFrameDark = new(Color.FromArgb(220, 255, 255, 255));
    private static readonly SolidColorBrush BrushHoverFrameLight = new(Color.FromArgb(200, 24, 24, 27));
    private SolidColorBrush _cachedFillBrush = new(Color.FromArgb(255, 56, 189, 248));
    private Color _cachedFillBrushColor = Color.FromArgb(255, 56, 189, 248);

    public PiecesMapControl()
    {
        Height = 62;
        _canvas = new Canvas
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            IsHitTestVisible = false
        };

        _hoverBadge = new TextBlock
        {
            FontSize = 10.5,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            IsHitTestVisible = false
        };

        _hoverBadgePill = new Border
        {
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 1, 6, 2),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 3, 5, 0),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
            Child = _hoverBadge
        };

        var inner = new Grid();
        inner.Children.Add(_canvas);
        inner.Children.Add(_hoverBadgePill);

        _frame = new Border
        {
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            Child = inner
        };
        Children.Add(_frame);

        SizeChanged += (_, _) => RebuildLayoutIfNeeded(forcePatch: true);
        Unloaded += (_, _) => _cellAnim.Clear();
        PointerMoved += OnPointerMoved;
        PointerExited += (_, _) =>
        {
            if (_hoverIndex != -1)
            {
                int prev = _hoverIndex;
                _hoverIndex = -1;
                _hoverBadgePill.Visibility = Visibility.Collapsed;
                UpdateHoverHighlight(prev, -1);
            }
        };
    }

    public void UpdatePieces(string torrentHash, IReadOnlyList<byte> buckets, uint totalPieces, bool isComplete, Color accent, bool isDark)
    {
        bool switchedTorrent = !string.Equals(torrentHash, _currentTorrentHash, StringComparison.OrdinalIgnoreCase);
        _currentTorrentHash = torrentHash;
        _buckets = buckets;
        _totalPieces = totalPieces;
        _isDark = isDark;
        _fillColor = isComplete
            ? (isDark ? Color.FromArgb(255, 52, 211, 153) : Color.FromArgb(255, 5, 150, 105))
            : Color.FromArgb(245, accent.R, accent.G, accent.B);

        if (_cachedFillBrushColor != _fillColor)
        {
            _cachedFillBrushColor = _fillColor;
            _cachedFillBrush = new SolidColorBrush(_fillColor);
        }

        _frame.Background = isDark ? BrushFrameBgDark : BrushFrameBgLight;
        _frame.BorderBrush = isDark ? BrushFrameBorderDark : BrushFrameBorderLight;

        if (switchedTorrent)
        {
            _cellAnim.Clear();
            for (int i = 0; i < _cells.Length; i++)
                _cells[i].LastFraction = -1.0;
        }

        if (!RebuildLayoutIfNeeded(forcePatch: false))
            PatchCells(animateTransitions: !switchedTorrent);
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_buckets.Count == 0 || _cols <= 0 || _rows <= 0) return;
        var pos = e.GetCurrentPoint(this).Position;
        int col = (int)Math.Floor((pos.X - _originX) / _cellPitch);
        int row = (int)Math.Floor((pos.Y - _originY) / _cellPitch);
        if (col < 0 || col >= _cols || row < 0 || row >= _rows)
        {
            if (_hoverIndex != -1)
            {
                int prev = _hoverIndex;
                _hoverIndex = -1;
                _hoverBadgePill.Visibility = Visibility.Collapsed;
                UpdateHoverHighlight(prev, -1);
            }
            return;
        }

        int cellIdx = row * _cols + col;
        int totalCells = _cols * _rows;
        int bucketIdx = Math.Clamp((int)((long)cellIdx * _buckets.Count / Math.Max(1, totalCells)), 0, _buckets.Count - 1);
        if (cellIdx != _hoverIndex)
        {
            int prev = _hoverIndex;
            _hoverIndex = cellIdx;
            int pct = (int)Math.Round(_buckets[bucketIdx] / 255.0 * 100.0);
            if (_totalPieces > 0)
            {
                long pStart = (long)cellIdx * _totalPieces / Math.Max(1, totalCells);
                long pEnd = Math.Max(pStart, ((long)(cellIdx + 1) * _totalPieces / Math.Max(1, totalCells)) - 1);
                _hoverBadge.Text = pStart == pEnd
                    ? $"#{pStart} · {pct}%"
                    : $"#{pStart}–{pEnd} · {pct}%";
            }
            else
            {
                _hoverBadge.Text = $"{pct}%";
            }
            _hoverBadge.Foreground = _isDark ? BrushHoverTextDark : BrushHoverTextLight;
            _hoverBadgePill.Background = _isDark ? BrushHoverBgDark : BrushHoverBgLight;
            _hoverBadgePill.BorderBrush = _isDark ? BrushHoverBorderDark : BrushHoverBorderLight;
            _hoverBadgePill.Visibility = Visibility.Visible;
            UpdateHoverHighlight(prev, cellIdx);
        }
    }

    private void UpdateHoverHighlight(int prevIdx, int nextIdx)
    {
        if (prevIdx >= 0 && prevIdx < _cells.Length)
            _cells[prevIdx].HoverFrame.Opacity = 0;

        if (nextIdx >= 0 && nextIdx < _cells.Length)
        {
            _cells[nextIdx].HoverFrame.BorderBrush = _isDark ? BrushHoverFrameDark : BrushHoverFrameLight;
            _cells[nextIdx].HoverFrame.Opacity = 1;
        }
    }

    private bool RebuildLayoutIfNeeded(bool forcePatch)
    {
        double w = ActualWidth - 2;
        double h = ActualHeight - 2;
        if (w < 40 || h < 24) return false;

        if (!forcePatch && _cells.Length > 0 && Math.Abs(w - _lastLayoutW) < 2.0 && Math.Abs(h - _lastLayoutH) < 2.0)
            return false;

        _lastLayoutW = w;
        _lastLayoutH = h;
        _cellAnim.Clear();

        const double padX = 7.0;
        const double padY = 6.0;
        const double gap = 3.0;
        const int targetRows = 4;

        double innerW = Math.Max(12, w - padX * 2);
        double innerH = Math.Max(12, h - padY * 2);

        double sq = Math.Max(8.0, Math.Floor((innerH - gap * (targetRows - 1)) / targetRows));
        double pitch = sq + gap;
        int cols = Math.Max(8, (int)Math.Floor((innerW + gap) / pitch));

        double gridW = cols * sq + (cols - 1) * gap;
        double gridH = targetRows * sq + (targetRows - 1) * gap;
        _originX = Math.Floor((w - gridW) * 0.5);
        _originY = Math.Floor((h - gridH) * 0.5);

        _cols = cols;
        _rows = targetRows;
        _cellSize = sq;
        _cellPitch = pitch;

        int totalCells = _cols * _rows;
        _canvas.Children.Clear();
        _cells = new PieceCell[totalCells];

        var radius = new CornerRadius(2.0);
        for (int r = 0; r < _rows; r++)
        {
            double y = _originY + r * _cellPitch;
            for (int c = 0; c < _cols; c++)
            {
                int idx = r * _cols + c;

                var baseRect = new Border
                {
                    Width = _cellSize,
                    Height = _cellSize,
                    CornerRadius = radius
                };

                var fillRect = new Border
                {
                    Width = _cellSize,
                    Height = 0,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    CornerRadius = radius
                };

                var hoverFrame = new Border
                {
                    Width = _cellSize,
                    Height = _cellSize,
                    CornerRadius = radius,
                    BorderThickness = new Thickness(1),
                    Opacity = 0
                };

                var cellHost = new Grid
                {
                    Width = _cellSize,
                    Height = _cellSize
                };
                cellHost.Children.Add(baseRect);
                cellHost.Children.Add(fillRect);
                cellHost.Children.Add(hoverFrame);

                Canvas.SetLeft(cellHost, _originX + c * _cellPitch);
                Canvas.SetTop(cellHost, y);

                _cells[idx] = new PieceCell
                {
                    BaseRect = baseRect,
                    FillRect = fillRect,
                    HoverFrame = hoverFrame,
                    LastFraction = -1.0
                };
                _canvas.Children.Add(cellHost);
            }
        }

        PatchCells(animateTransitions: false);
        return true;
    }

    private void PatchCells(bool animateTransitions)
    {
        if (_cells.Length == 0) return;

        int totalCells = _cells.Length;
        var trackBrush = _isDark ? BrushTrackDark : BrushTrackLight;
        var fillBrush = _cachedFillBrush;

        for (int idx = 0; idx < totalCells; idx++)
        {
            byte val = 0;
            if (_buckets.Count > 0)
            {
                int bIdx = Math.Clamp((int)((long)idx * _buckets.Count / Math.Max(1, totalCells)), 0, _buckets.Count - 1);
                val = _buckets[bIdx];
            }

            double targetFrac = Math.Clamp(val / 255.0, 0.0, 1.0);
            var cell = _cells[idx];
            cell.BaseRect.Background = trackBrush;
            cell.FillRect.Background = fillBrush;

            if (!animateTransitions || cell.LastFraction < 0.0)
            {
                cell.FillRect.Height = Math.Round(_cellSize * targetFrac, 1);
                cell.LastFraction = targetFrac;
            }
            else if (Math.Abs(cell.LastFraction - targetFrac) > 0.004)
            {
                var capturedCell = cell;
                double cellH = _cellSize;
                _cellAnim.AnimateTo($"c_{idx}", targetFrac, f =>
                {
                    capturedCell.FillRect.Height = Math.Round(cellH * Math.Clamp(f, 0.0, 1.0), 1);
                }, durationMs: 400, epsilon: 0.002);
                cell.LastFraction = targetFrac;
            }
        }

        if (_hoverIndex >= 0 && _hoverIndex < _cells.Length)
            UpdateHoverHighlight(-1, _hoverIndex);
    }
}

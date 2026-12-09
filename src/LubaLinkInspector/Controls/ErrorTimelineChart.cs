using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using LubaLinkInspector.Models;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using WpfPoint = System.Windows.Point;
using WpfPen = System.Windows.Media.Pen;
using WpfCursors = System.Windows.Input.Cursors;

namespace LubaLinkInspector.Controls;

public sealed record ErrorTimelinePoint(RobotErrorOccurrence Occurrence, string Node, string Severity);

/// <summary>
/// Lightweight categorical error timeline with a real time X-axis. Dense or equal-time events are
/// clustered visually without changing the underlying history/table.
/// </summary>
public sealed class ErrorTimelineChart : FrameworkElement
{
    private sealed record HitTarget(Rect Hit, IReadOnlyList<ErrorTimelinePoint> Points);

    private readonly Typeface _typeface = new("Segoe UI");
    private IReadOnlyList<ErrorTimelinePoint> _items = Array.Empty<ErrorTimelinePoint>();
    private IReadOnlyList<string> _nodes = Array.Empty<string>();
    private DateTimeOffset? _minimum;
    private DateTimeOffset? _maximum;
    private double _zoom = 1;
    private double _center = .5;
    private int _level; // 0 = month, 1 = day, 2 = hour
    private DateTimeOffset? _selectedMonth;
    private DateTimeOffset? _selectedDay;
    private readonly List<HitTarget> _hits = [];
    private readonly List<Rect> _axisLabelHits = [];
    private Rect _backHit;
    private string CurrentLevelLabel => _level switch
    {
        0 => "ГОД / МЕСЯЦ",
        1 => "МЕСЯЦ / ДЕНЬ",
        _ => "ДЕНЬ / ЧАС"
    };
    private HitTarget? _hovered;
    private readonly Popup _hoverPopup;

    private const double PlotLeft = 205;
    private const double PlotRight = 22;
    public int MaximumVisiblePoints { get; set; } = 1800;
    public event Action<RobotErrorOccurrence>? OccurrenceSelected;
    public event Action<IReadOnlyList<RobotErrorOccurrence>>? ClusterSelected;

    public ErrorTimelineChart()
    {
        MinHeight = 330;
        Focusable = true;
        _hoverPopup = new Popup
        {
            PlacementTarget = this,
            Placement = PlacementMode.Relative,
            AllowsTransparency = true,
            StaysOpen = true,
            IsHitTestVisible = false
        };
        MouseWheel += OnMouseWheel;
        MouseMove += OnMouseMove;
        MouseLeave += (_, _) =>
        {
            CloseHoverPopup();
            Cursor = WpfCursors.Arrow;
            _hovered = null;
            InvalidateVisual();
        };
        MouseLeftButtonDown += OnMouseLeftButtonDown;
    }

    public void SetSnapshot(IEnumerable<ErrorTimelinePoint> items)
    {
        _items = items.Where(item => item.Occurrence.Time is not null)
            .OrderBy(item => item.Occurrence.Time).ToArray();
        _nodes = _items.Select(item => item.Node).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        _minimum = _items.Count == 0 ? null : _items[0].Occurrence.Time;
        _maximum = _items.Count == 0 ? null : _items[^1].Occurrence.Time;
        _zoom = 1;
        _center = .5;
        _selectedMonth = null;
        _selectedDay = null;
        var months = _items.Select(item => new DateTimeOffset(item.Occurrence.Time!.Value.Year, item.Occurrence.Time.Value.Month, 1, 0, 0, 0, item.Occurrence.Time.Value.Offset)).Distinct().Count();
        _level = months <= 1 ? 1 : 0;
        if (_level == 1) _selectedMonth = new DateTimeOffset(_items[0].Occurrence.Time!.Value.Year, _items[0].Occurrence.Time.Value.Month, 1, 0, 0, 0, _items[0].Occurrence.Time.Value.Offset);
        _hovered = null;
        CloseHoverPopup();
        InvalidateVisual();
    }

    public void ResetView()
    {
        _zoom = 1;
        _center = .5;
        _selectedMonth = null;
        _selectedDay = null;
        var months = _items.Select(item => new DateTimeOffset(item.Occurrence.Time!.Value.Year, item.Occurrence.Time.Value.Month, 1, 0, 0, 0, item.Occurrence.Time.Value.Offset)).Distinct().Count();
        _level = months <= 1 ? 1 : 0;
        if (_level == 1) _selectedMonth = new DateTimeOffset(_items[0].Occurrence.Time!.Value.Year, _items[0].Occurrence.Time.Value.Month, 1, 0, 0, 0, _items[0].Occurrence.Time.Value.Offset);
        _hovered = null;
        CloseHoverPopup();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRoundedRectangle(new SolidColorBrush(MediaColor.FromRgb(13, 27, 46)),
            new WpfPen(new SolidColorBrush(MediaColor.FromRgb(42, 66, 97)), 1),
            new Rect(0, 0, Math.Max(0, ActualWidth), Math.Max(0, ActualHeight)), 8, 8);
        _hits.Clear();
        _axisLabelHits.Clear();
        _backHit = Rect.Empty;

        if (_items.Count == 0 || _minimum is null || _maximum is null || _nodes.Count == 0)
        {
            DrawText(dc, "Нет событий с распознанным временем", 13, new WpfPoint(18, 18),
                MediaColor.FromRgb(130, 148, 170), 420);
            return;
        }

        DrawText(dc, $"Уровень: {CurrentLevelLabel}", 12, new WpfPoint(14, 10), MediaColor.FromRgb(221, 237, 252), 160);
        if (_level > 0)
        {
            _backHit = new Rect(170, 6, 28, 24);
            DrawText(dc, "←", 20, new WpfPoint(174, 5), MediaColor.FromRgb(69, 212, 157), 24);
        }

        const double top = 34;
        const double bottom = 94;
        var plot = new Rect(PlotLeft, top, Math.Max(20, ActualWidth - PlotLeft - PlotRight),
            Math.Max(40, ActualHeight - top - bottom));
        var (start, end) = GetLevelRange();
        var division = _level switch
        {
            0 => end - end.AddMonths(-1),
            1 => TimeSpan.FromDays(1),
            _ => TimeSpan.FromHours(1)
        };
        // Keep one complete grid division of empty scale on both sides. The same
        // padded domain is used by ticks and points, so the last point cannot
        // collapse onto the right boundary.
        var scaleStart = start - division;
        var scaleEnd = end + division;
        var scaleSeconds = Math.Max(1, (scaleEnd - scaleStart).TotalSeconds);

        var gridPen = new WpfPen(new SolidColorBrush(MediaColor.FromRgb(31, 49, 73)), 1);
        var rowHeight = plot.Height / Math.Max(1, _nodes.Count);
        for (var i = 0; i < _nodes.Count; i++)
        {
            var y = plot.Top + rowHeight * (i + .5);
            dc.DrawLine(gridPen, new WpfPoint(plot.Left, y), new WpfPoint(plot.Right, y));
            DrawText(dc, _nodes[i], 11.5, new WpfPoint(14, y - 9), MediaColor.FromRgb(190, 207, 226), PlotLeft - 28);
        }

        var axisPen = new WpfPen(new SolidColorBrush(MediaColor.FromRgb(92, 122, 154)), 1.4);
        dc.DrawLine(axisPen, new WpfPoint(plot.Left, plot.Bottom), new WpfPoint(plot.Right, plot.Bottom));
        var ticks = BuildAxisTicks(start, end);
        dc.DrawLine(gridPen, new WpfPoint(plot.Left, plot.Top), new WpfPoint(plot.Left, plot.Bottom));
        dc.DrawLine(gridPen, new WpfPoint(plot.Right, plot.Top), new WpfPoint(plot.Right, plot.Bottom));
        foreach (var tick in ticks)
        {
            var fraction = Math.Clamp(AxisSeconds(tick.Time, scaleStart) / scaleSeconds, 0, 1);
            var x = plot.Left + plot.Width * fraction;
            dc.DrawLine(gridPen, new WpfPoint(x, plot.Top), new WpfPoint(x, plot.Bottom));
            dc.DrawLine(axisPen, new WpfPoint(x, plot.Bottom), new WpfPoint(x, plot.Bottom + 7));

            var tickIndex = ticks.TakeWhile(candidate => !candidate.Equals(tick)).Count();
            var previousX = tickIndex > 0
                ? plot.Left + plot.Width * Math.Clamp((ticks[tickIndex - 1].Time - scaleStart).TotalSeconds /
                    scaleSeconds, 0, 1)
                : plot.Left;
            var nextX = tickIndex + 1 < ticks.Count
                ? plot.Left + plot.Width * Math.Clamp((ticks[tickIndex + 1].Time - scaleStart).TotalSeconds /
                    scaleSeconds, 0, 1)
                : plot.Right;
            // Keep a visible gap between neighbouring boxes at every zoom level.
            var estimatedTextWidth = Math.Max(
                EstimateLabelWidth(tick.Primary, labelWidth: 0),
                EstimateLabelWidth(tick.Secondary, labelWidth: 0));
            var availableWidth = Math.Max(12, (nextX - previousX) * .82);
            // Never let an axis label box extend into its neighbours.
            // Text is clipped/wrapped inside the available cell width instead.
            var labelWidth = Math.Max(12, Math.Min(availableWidth, estimatedTextWidth));
            var labelHit = new Rect(Math.Clamp(x - labelWidth / 2, plot.Left, Math.Max(plot.Left, plot.Right - labelWidth)),
                plot.Bottom + 5, labelWidth, 48);
            _axisLabelHits.Add(labelHit);
            var periodEnd = _level switch
            {
                0 => tick.Time.AddMonths(1),
                1 => tick.Time.AddDays(1),
                _ => tick.Time.AddHours(1)
            };
            var hasErrors = _items.Any(item => item.Occurrence.Time is { } eventTime &&
                                               eventTime >= tick.Time && eventTime < periodEnd);
            var labelFill = hasErrors
                ? MediaColor.FromArgb(210, 150, 43, 52)
                : MediaColor.FromArgb(150, 92, 99, 108);
            var labelBorder = hasErrors
                ? MediaColor.FromRgb(255, 104, 112)
                : MediaColor.FromRgb(165, 176, 188);
            dc.DrawRoundedRectangle(
                new SolidColorBrush(labelFill),
                new WpfPen(new SolidColorBrush(labelBorder), hasErrors ? 1.4 : 1),
                labelHit, 5, 5);
            DrawCenteredText(dc, tick.Primary, labelWidth < 58 ? 9.2 : 10.6, x, plot.Bottom + 10,
                MediaColor.FromRgb(221, 237, 252), labelWidth - 6);
            if (!string.IsNullOrWhiteSpace(tick.Secondary))
                DrawCenteredText(dc, tick.Secondary, labelWidth < 58 ? 8.6 : 9.6, x, plot.Bottom + 27,
                    MediaColor.FromRgb(221, 237, 252), labelWidth - 6);
        }
        DrawCenteredText(dc, CurrentLevelLabel, 10.5, plot.Left + plot.Width / 2, plot.Bottom + 59,
            MediaColor.FromRgb(120, 151, 185), 140);

        // The end boundary belongs to the next period; including it creates a
        // duplicate first label (for example 01 at both sides of the month).
        var visible = _items.Where(item => item.Occurrence.Time >= start && item.Occurrence.Time < end).ToArray();
        var gridTicks = ticks.ToArray();
        var clustered = visible.GroupBy(item =>
        {
            var eventTime = item.Occurrence.Time!.Value;
            var bucket = _level switch
            {
                0 => (eventTime.Year - start.Year) * 12 + eventTime.Month - start.Month,
                1 => (int)(eventTime.Date - start.Date).TotalDays,
                _ => (int)(eventTime - start).TotalHours
            };
            return (Node: IndexOfNode(item.Node), Bucket: Math.Max(0, bucket));
        }).Select(group => group.OrderBy(item => item.Occurrence.Time).ToArray())
          .Take(MaximumVisiblePoints).ToArray();

        foreach (var points in clustered)
        {
            if (points.Length == 0) continue;
            var representative = points.OrderByDescending(item => SeverityRank(item.Severity))
                .ThenByDescending(item => item.Occurrence.Time).First();
            var nodeIndex = IndexOfNode(representative.Node);
            if (nodeIndex < 0) continue;

            var eventTime = representative.Occurrence.Time!.Value;
            var bucket = _level switch
            {
                0 => (eventTime.Year - start.Year) * 12 + eventTime.Month - start.Month,
                1 => (int)(eventTime.Date - start.Date).TotalDays,
                _ => (int)(eventTime - start).TotalHours
            };
            // Keep clustering, but place the representative by its actual timestamp.
            var fraction = Math.Clamp(AxisSeconds(eventTime, scaleStart) / scaleSeconds, 0, 1);
            var x = plot.Left + plot.Width * fraction;
            var y = plot.Top + rowHeight * (nodeIndex + .5);
            var color = NodeColor(representative.Node, representative.Severity);
            var radius = Math.Clamp(6.0 + 4.0 * Math.Sqrt(points.Length), 6.0, 34.0);
            var hovered = _hovered is not null && ReferenceEquals(_hovered.Points, points);
            if (hovered) radius += 2.5;
            dc.DrawEllipse(new SolidColorBrush(color), new WpfPen(MediaBrushes.White, hovered ? 2.0 : 1.15),
                new WpfPoint(x, y), radius, radius);
            if (points.Length > 1)
                DrawCenteredText(dc, points.Length.ToString(CultureInfo.InvariantCulture), 9.2, x, y - 6.2,
                    MediaColor.FromRgb(255, 255, 255), radius * 1.7);
            var hit = new HitTarget(new Rect(x - radius - 6, y - radius - 6, (radius + 6) * 2, (radius + 6) * 2), points);
            _hits.Add(hit);
        }

        DrawLegend(dc, plot);
    }

    private void DrawLegend(DrawingContext dc, Rect plot)
    {
        var x = plot.Left;
        foreach (var node in _nodes.Take(8))
        {
            var color = NodeColor(node, "info");
            dc.DrawEllipse(new SolidColorBrush(color), null, new WpfPoint(x + 5, 16), 4.5, 4.5);
            DrawText(dc, node, 10.5, new WpfPoint(x + 14, 7), color, 160);
            x += Math.Min(190, node.Length * 6.5 + 34);
        }
    }

    private void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_items.Count == 0) return;
        var position = e.GetPosition(this);
        var fraction = Math.Clamp((position.X - PlotLeft) / Math.Max(1, ActualWidth - PlotLeft - PlotRight), 0, 1);
        _center = Math.Clamp((_center - .5) + (fraction - .5) / _zoom + .5, 0, 1);
        _zoom = Math.Clamp(_zoom * (e.Delta > 0 ? 1.35 : 1 / 1.35), 1, 64);
        InvalidateVisual();
        e.Handled = true;
    }

    private void OnMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        var hit = _hits.FirstOrDefault(item => item.Hit.Contains(p));
        if (hit is null && _axisLabelHits.Any(label => label.Contains(p)))
        {
            CloseHoverPopup();
            Cursor = WpfCursors.Hand;
            return;
        }
        if (hit is null)
        {
            CloseHoverPopup();
            Cursor = WpfCursors.Arrow;
            if (_hovered is not null)
            {
                _hovered = null;
                InvalidateVisual();
            }
            return;
        }

        if (!ReferenceEquals(_hovered, hit))
        {
            _hovered = hit;
            _hoverPopup.Child = BuildHoverPopup(hit.Points);
            InvalidateVisual();
        }

        // Open the popup explicitly. Assigning FrameworkElement.ToolTip during MouseMove does
        // not reliably trigger WPF's ToolTipService, which is why the previous implementation
        // could highlight a point without ever showing its details.
        _hoverPopup.HorizontalOffset = Math.Clamp(p.X + 16, 8, Math.Max(8, ActualWidth - 360));
        _hoverPopup.VerticalOffset = Math.Clamp(p.Y + 18, 8, Math.Max(8, ActualHeight - 180));
        if (!_hoverPopup.IsOpen) _hoverPopup.IsOpen = true;
        Cursor = WpfCursors.Hand;
    }

    private FrameworkElement BuildHoverPopup(IReadOnlyList<ErrorTimelinePoint> points)
    {
        return new System.Windows.Controls.Border
        {
            Background = new SolidColorBrush(MediaColor.FromArgb(248, 10, 20, 35)),
            BorderBrush = new SolidColorBrush(MediaColor.FromRgb(72, 104, 140)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(11, 9, 11, 9),
            Child = BuildToolTip(points),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 12, ShadowDepth = 3, Opacity = .45, Color = MediaColor.FromRgb(0, 0, 0)
            }
        };
    }

    private void CloseHoverPopup()
    {
        if (_hoverPopup.IsOpen) _hoverPopup.IsOpen = false;
        _hoverPopup.Child = null;
    }

    private System.Windows.Controls.StackPanel BuildToolTip(IReadOnlyList<ErrorTimelinePoint> points)
    {
        var panel = new System.Windows.Controls.StackPanel { MaxWidth = 520 };
        if (points.Count > 1)
            panel.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = $"Событий в группе: {points.Count}", FontWeight = FontWeights.Bold, FontSize = 13,
                Margin = new Thickness(0, 0, 0, 5)
            });
        foreach (var point in points.Take(8))
        {
            var occurrence = point.Occurrence;
            var line = new System.Windows.Controls.TextBlock
            {
                Text = $"{occurrence.Name}\n{occurrence.Time?.ToLocalTime():dd.MM.yyyy HH:mm:ss} · Код {occurrence.Code} · {point.Node}",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 5)
            };
            line.Foreground = new SolidColorBrush(SeverityColor(point.Severity));
            panel.Children.Add(line);
        }
        if (points.Count > 8)
            panel.Children.Add(new System.Windows.Controls.TextBlock { Text = $"…ещё {points.Count - 8}", Foreground = MediaBrushes.Gray });
        return panel;
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var p = e.GetPosition(this);
        if (_backHit.Contains(p) && _level > 0)
        {
            if (_level == 2) { _level = 1; _selectedDay = null; }
            else { _level = 0; _selectedMonth = null; }
            _zoom = 1; _center = .5; _hovered = null; CloseHoverPopup(); InvalidateVisual();
            e.Handled = true;
            return;
        }
        var plotTop = 34.0;
        var plotBottom = Math.Max(plotTop + 40, ActualHeight - 94);
        if (_backHit.Contains(p))
        {
            Cursor = WpfCursors.Hand;
            return;
        }
        if (_axisLabelHits.Any(label => label.Contains(p)) ||
            (p.X >= PlotLeft && p.X <= ActualWidth - PlotRight && p.Y >= plotBottom && p.Y <= ActualHeight - 4))
        {
            DrillDownAt(p.X);
            e.Handled = true;
            return;
        }
        var hit = _hits.FirstOrDefault(item => item.Hit.Contains(p));
        if (hit is null || hit.Points.Count == 0) return;
        ClusterSelected?.Invoke(hit.Points.Select(point => point.Occurrence).ToArray());
        OccurrenceSelected?.Invoke(hit.Points[^1].Occurrence);
        e.Handled = true;
    }

    private (DateTimeOffset Start, DateTimeOffset End) GetLevelRange()
    {
        if (_items.Count == 0 || _minimum is null || _maximum is null) return (DateTimeOffset.Now, DateTimeOffset.Now.AddHours(1));
        var offset = _minimum.Value.Offset;
        if (_level == 0)
        {
            var monthStart = new DateTimeOffset(_minimum.Value.Year, _minimum.Value.Month, 1, 0, 0, 0, offset);
            var lastEventMonthStart = new DateTimeOffset(_maximum.Value.Year, _maximum.Value.Month, 1, 0, 0, 0, offset);
            var currentMonthStart = new DateTimeOffset(DateTimeOffset.Now.Year, DateTimeOffset.Now.Month, 1, 0, 0, 0, offset);
            var lastVisibleMonth = lastEventMonthStart > currentMonthStart ? lastEventMonthStart : currentMonthStart;
            return (monthStart, lastVisibleMonth.AddMonths(1));
        }
        if (_level == 1 && _selectedMonth is not null)
        {
            var start = _selectedMonth.Value;
            return (start, start.AddMonths(1));
        }
        if (_level >= 2 && _selectedDay is not null)
        {
            var start = _selectedDay.Value;
            return (start, start.AddDays(1));
        }
        return (_minimum.Value, _maximum.Value.AddTicks(1));
    }

    private void DrillDownAt(double x)
    {
        if (_items.Count == 0) return;
        var (start, end) = GetLevelRange();
        var division = _level switch
        {
            0 => end - end.AddMonths(-1),
            1 => TimeSpan.FromDays(1),
            _ => TimeSpan.FromHours(1)
        };
        var scaleStart = start - division;
        var scaleEnd = end + division;
        var fraction = Math.Clamp((x - PlotLeft) / Math.Max(1, ActualWidth - PlotLeft - PlotRight), 0, 1);
        var target = scaleStart + TimeSpan.FromTicks((long)((scaleEnd - scaleStart).Ticks * fraction));
        if (_level == 0)
        {
            _selectedMonth = new DateTimeOffset(target.Year, target.Month, 1, 0, 0, 0, target.Offset);
            _level = 1;
        }
        else if (_level == 1)
        {
            _selectedDay = new DateTimeOffset(target.Year, target.Month, target.Day, 0, 0, 0, target.Offset);
            _level = 2;
        }
        else return;
        _zoom = 1;
        _center = .5;
        _hovered = null;
        CloseHoverPopup();
        InvalidateVisual();
    }

    private IReadOnlyList<(DateTimeOffset Time, string Primary, string Secondary)> BuildAxisTicks(
        DateTimeOffset start, DateTimeOffset end)
    {
        var ticks = new List<(DateTimeOffset, string, string)>();
        var offset = start.Offset;
        if (_level == 0)
        {
            var cursor = new DateTimeOffset(start.Year, start.Month, 1, 0, 0, 0, offset);
            while (cursor < end)
            {
                var local = cursor;
                ticks.Add((cursor, MonthLabel(local.Month),
                    local.ToString("yyyy", CultureInfo.InvariantCulture)));
                cursor = cursor.AddMonths(1);
            }
        }
        else if (_level == 1)
        {
            var cursor = new DateTimeOffset(start.Year, start.Month, start.Day, 0, 0, 0, offset);
            while (cursor < end)
            {
                var local = cursor;
                ticks.Add((cursor, local.ToString("dd", CultureInfo.InvariantCulture),
                    string.Empty));
                cursor = cursor.AddDays(1);
            }
        }
        else
        {
            var cursor = new DateTimeOffset(start.Year, start.Month, start.Day, start.Hour, 0, 0, offset);
            while (cursor < end)
            {
                var local = cursor.ToLocalTime();
                ticks.Add((cursor, local.ToString("HH", CultureInfo.InvariantCulture),
                    string.Empty));
                cursor = cursor.AddHours(1);
            }
        }
        return ticks;
    }

    private static double AxisSeconds(DateTimeOffset value, DateTimeOffset origin)
    {
        // Plot calendar time in one consistent local wall-clock domain. Using
        // DateTimeOffset subtraction here would apply UTC offsets/DST and can
        // shift a point into the neighbouring month.
        return (value.ToLocalTime().DateTime - origin.ToLocalTime().DateTime).TotalSeconds;
    }

    private static string MonthLabel(int month) => new[] { "", "ЯНВ", "ФЕВ", "МАР", "АПР", "МАЙ", "ИЮН", "ИЮЛ", "АВГ", "СЕН", "ОКТ", "НОЯ", "ДЕК" }[month];

    private static MediaColor NodeColor(string node, string severity)
    {
        var palette = new[]
        {
            MediaColor.FromRgb(64, 190, 255), MediaColor.FromRgb(255, 142, 72),
            MediaColor.FromRgb(184, 128, 255), MediaColor.FromRgb(69, 212, 157),
            MediaColor.FromRgb(255, 202, 84), MediaColor.FromRgb(255, 105, 180),
            MediaColor.FromRgb(120, 220, 190), MediaColor.FromRgb(155, 175, 255)
        };
        var hash = Math.Abs(StringComparer.OrdinalIgnoreCase.GetHashCode(node)) % palette.Length;
        var color = palette[hash];
        return severity.ToLowerInvariant() switch
        {
            "critical" => Blend(color, MediaColor.FromRgb(255, 74, 91), .45),
            "error" => Blend(color, MediaColor.FromRgb(255, 107, 119), .20),
            "warning" => Blend(color, MediaColor.FromRgb(255, 182, 72), .18),
            _ => color
        };
    }

    private static MediaColor Blend(MediaColor a, MediaColor b, double amount) =>
        MediaColor.FromRgb((byte)(a.R + (b.R - a.R) * amount), (byte)(a.G + (b.G - a.G) * amount), (byte)(a.B + (b.B - a.B) * amount));

    private int IndexOfNode(string node)
    {
        for (var i = 0; i < _nodes.Count; i++)
            if (string.Equals(_nodes[i], node, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    private static int SeverityRank(string severity) => severity.ToLowerInvariant() switch
    {
        "critical" => 4, "error" => 3, "warning" => 2, _ => 1
    };

    private static MediaColor SeverityColor(string severity) => severity.ToLowerInvariant() switch
    {
        "critical" => MediaColor.FromRgb(255, 74, 91),
        "error" => MediaColor.FromRgb(255, 107, 119),
        "warning" => MediaColor.FromRgb(255, 182, 72),
        _ => MediaColor.FromRgb(92, 169, 255)
    };

    private static string SeverityLabel(string severity) => severity.ToLowerInvariant() switch
    {
        "critical" => "Критическая", "error" => "Ошибка", "warning" => "Предупреждение", _ => "Информация"
    };


    private double EstimateLabelWidth(string text, double labelWidth)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;

        // WPF FormattedText rejects NaN and Infinity for MaxTextWidth.
        // Axis labels are measured before the first finite arrange width exists,
        // so use a large finite measurement width instead of PositiveInfinity.
        var safeMinimum = double.IsFinite(labelWidth) && labelWidth > 0 ? labelWidth : 0;
        var formatted = CreateText(text, 10.6, MediaColor.FromRgb(221, 237, 252), 10000);
        var measured = double.IsFinite(formatted.Width) ? formatted.Width : 0;
        return Math.Max(safeMinimum, measured + 14);
    }

    private void DrawCenteredText(DrawingContext dc, string text, double size, double centerX, double y,
        MediaColor color, double maxWidth)
    {
        var formatted = CreateText(text, size, color, maxWidth);
        dc.DrawText(formatted, new WpfPoint(centerX - formatted.Width / 2, y));
    }

    private void DrawText(DrawingContext dc, string text, double size, WpfPoint origin, MediaColor color, double maxWidth)
    {
        dc.DrawText(CreateText(text, size, color, maxWidth), origin);
    }

    private FormattedText CreateText(string text, double size, MediaColor color, double maxWidth)
    {
        var safeMaxWidth = double.IsFinite(maxWidth) && maxWidth > 0 ? maxWidth : 10000;
        var safeSize = double.IsFinite(size) && size > 0 ? size : 10;
        return new FormattedText(text, CultureInfo.CurrentCulture, System.Windows.FlowDirection.LeftToRight,
            _typeface, safeSize, new SolidColorBrush(color), VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = safeMaxWidth,
            Trimming = TextTrimming.CharacterEllipsis
        };
    }
}

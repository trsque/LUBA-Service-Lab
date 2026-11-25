using System.Buffers;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MediaColor = System.Windows.Media.Color;
using WpfPen = System.Windows.Media.Pen;
using WpfPoint = System.Windows.Point;
using WpfFlowDirection = System.Windows.FlowDirection;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfMouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;
using WpfMouseWheelEventArgs = System.Windows.Input.MouseWheelEventArgs;
using MediaBrushes = System.Windows.Media.Brushes;

namespace LubaLinkInspector.Controls;

public enum ChartSeriesRenderMode { Line, Area, Step, Column }

public sealed record RealtimeSeriesDefinition(
    string Key,
    string Label,
    MediaColor Color,
    string? Unit = null,
    bool UseRightAxis = false,
    ChartSeriesRenderMode RenderMode = ChartSeriesRenderMode.Line,
    bool IsState = false,
    string? ScaleGroup = null,
    double? ScaleMinimum = null,
    double? ScaleMaximum = null,
    double? CriticalBelow = null,
    double? CriticalAbove = null,
    double? CriticalAbsoluteAbove = null,
    string? CriticalSource = null,
    double? NormalStateValue = null,
    bool HighlightUnexpectedZero = false,
    double? ActiveThreshold = null,
    double? ZeroThreshold = null,
    bool PlotAbsoluteValue = false,
    string? TrackLabel = null,
    double? GapOverrideSeconds = null,
    bool ExcludeFromTimeRange = false);

public sealed record RealtimeChartOperation(
    string Key,
    string Label,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    MediaColor Color,
    string Status = "RUNNING",
    string Details = "");

/// <summary>Full-history telemetry chart with dual axes, adaptive time labels, zoom and shared hover.</summary>
public sealed class RealtimeChart : FrameworkElement
{
    private const int DefaultMaximumStoredSamples = 6_000;
    private const int DefaultRenderIntervalMilliseconds = 600;
    private const double CompactionTriggerFactor = 1.20;
    private static event Action<RealtimeChart, string, DateTimeOffset?>? SharedCursorChanged;
    private static event Action<RealtimeChart, string, DateTimeOffset, DateTimeOffset>? SharedViewChanged;
    private sealed record Sample(DateTimeOffset Time, double Value);
    private readonly record struct AxisScale(double Minimum, double Maximum, double Step);
    private readonly record struct SampleStatistics(double Minimum, double Maximum, double Average);
    private readonly record struct PenKey(MediaColor Color, double Thickness, bool Dashed = false);

    /// <summary>
    /// Reusable non-copying window over a series. A view is only consumed synchronously
    /// during one render pass; AddSample never mutates a list while OnRender is running.
    /// </summary>
    private sealed class SampleView : IReadOnlyList<Sample>
    {
        private List<Sample> _source = [];
        private int _start;

        public int Count { get; private set; }
        public Sample this[int index] => index >= 0 && index < Count
            ? _source[_start + index]
            : throw new ArgumentOutOfRangeException(nameof(index));

        public void Reset(List<Sample> source, int start, int count)
        {
            _source = source;
            _start = start;
            Count = count;
        }

        public IEnumerator<Sample> GetEnumerator()
        {
            for (var index = 0; index < Count; index++) yield return _source[_start + index];
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private readonly Dictionary<string, List<Sample>> _samples = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SampleView> _visibleSampleViews = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Sample>> _renderSampleBuffers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _visibility = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Rect> _legendHitAreas = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AxisScale> _groupScales = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Rect> _groupPlotAreas = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<RealtimeSeriesDefinition> _series = [];
    private readonly List<RealtimeChartOperation> _operations = [];
    private readonly List<DateTimeOffset> _explicitGaps = [];
    private readonly Typeface _typeface = new("Segoe UI");
    private readonly Dictionary<MediaColor, SolidColorBrush> _frameBrushes = [];
    private readonly Dictionary<PenKey, WpfPen> _framePens = [];
    private Rect _plotArea;
    private Rect _clearButtonArea;
    private DateTimeOffset _dataStart;
    private DateTimeOffset _dataEnd;
    private DateTimeOffset _viewStart;
    private DateTimeOffset _viewEnd;
    private double _viewSeconds = 1;
    private AxisScale _leftScale;
    private AxisScale _rightScale;
    private WpfPoint? _hoverPosition;
    private DateTimeOffset? _hoverTime;
    private double _zoom = 1;
    private double _zoomCenter = 0.5;
    private bool _renderQueued;
    private readonly DispatcherTimer _renderTimer;

    public string Unit { get; set; } = string.Empty;
    public string CursorGroup { get; set; } = "robot-telemetry";
    /// <summary>Optional visible forecast time beyond the latest measured point.</summary>
    public double FutureHorizonSeconds { get; set; }
    /// <summary>When set, label the horizontal axis as elapsed time from this instant.</summary>
    public DateTimeOffset? TimeAxisOrigin { get; set; }
    public string RightUnit { get; set; } = string.Empty;
    public int WindowSeconds { get; set; } = 120; // compatibility; history is never truncated
    public double MinimumSpan { get; set; } = 1;
    public double? FixedMinimum { get; set; }
    public double? FixedMaximum { get; set; }
    public double? RightFixedMinimum { get; set; }
    public double? RightFixedMaximum { get; set; }
    public double RightMinimumSpan { get; set; } = 1;
    public int TickCount { get; set; } = 5;
    public int RightTickCount { get; set; } = 5;
    public int TimeTickCount { get; set; } = 6;
    public int TimeTickMinutes { get; set; } = 1;
    public int TimeTickSeconds { get; set; } = 60;
    public int PreferredTimeLabelMinutes { get; set; } = 5;
    public int PreferredTimeLabelSeconds { get; set; } = 300;
    public bool AdaptiveTimeLabels { get; set; } = true;
    public bool ShowStatistics { get; set; } = true;
    /// <summary>Compact RX-only sparkline for dashboard cards; suppress full chart axes and interaction.</summary>
    public bool CompactMode { get; set; }
    public bool ShowHiddenSeriesInLegend { get; set; } = true;
    /// <summary>Places the interactive series legend below the plot instead of above it.</summary>
    public bool LegendAtBottom { get; set; }
    public bool LegendAtSide { get; set; }
    public bool HoverOnlyControls { get; set; }
    public bool AlwaysShowLegend { get; set; }
    public bool FixedSeriesColors { get; set; }
    public bool UseSustainedScale { get; set; }
    public int DisplayDecimalPlaces { get; set; } = 1;
    public bool HideScaleBoundaryLabels { get; set; }
    /// <summary>Draws each scale group as a separate horizontal track on one common time axis.</summary>
    public bool MultiTrackMode { get; set; }
    /// <summary>Writes values beside samples aligned with visible time-label marks.</summary>
    public bool ShowPointValueLabels { get; set; }
    /// <summary>Shows the newest received value for every visible series directly on the chart.</summary>
    public bool ShowLatestValueLabels { get; set; } = true;
    /// <summary>Marks confirmed critical ranges and statistically obvious transient peaks.</summary>
    public bool ShowPeakValueLabels { get; set; }
    public double PreferredStandardHeight { get; set; } = 380;
    public double PreferredTrackHeight { get; set; } = 165;
    /// <summary>Breaks a curve when telemetry was absent longer than this interval.</summary>
    public double BreakLineAfterSeconds { get; set; } = 15;
    /// <summary>Legacy chart-wide limits are ignored unless explicitly enabled.</summary>
    public bool UseLegacyWarningThresholds { get; set; }
    /// <summary>
    /// Maximum number of display samples retained per series. The diagnostic test model and
    /// JSONL capture keep their full-resolution data; this limit protects only the WPF visual.
    /// Old display points are compacted with first/min/max/last preservation.
    /// </summary>
    public int MaximumStoredSamplesPerSeries { get; set; } = DefaultMaximumStoredSamples;
    public double? MinorTickStep { get; set; }
    public double? WarningAbove { get; set; }
    public double? WarningBelow { get; set; }
    public double? WarningAbsoluteAbove { get; set; }
    /// <summary>Minimum horizontal distance between permanent value labels.</summary>
    public double MinimumValueLabelSpacing { get; set; } = 105;

    public IReadOnlyList<RealtimeSeriesDefinition> Series => _series;
    public IReadOnlyList<RealtimeChartOperation> Operations => _operations;
    public int SeriesPointCount(string key) => _samples.TryGetValue(key, out var points) ? points.Count : 0;

    public RealtimeChart()
    {
        MinHeight = PreferredStandardHeight;
        Focusable = true;
        SnapsToDevicePixels = true;
        MouseMove += OnMouseMove;
        MouseEnter += (_, _) => { if (HoverOnlyControls) InvalidateVisual(); };
        MouseWheel += OnMouseWheel;
        MouseLeftButtonDown += OnMouseLeftButtonDown;
        MouseLeave += (_, _) =>
        {
            _hoverPosition = null;
            _hoverTime = null;
            InvalidateVisual();
            SharedCursorChanged?.Invoke(this, CursorGroup, null);
        };
        SharedCursorChanged += OnSharedCursorChanged;
        SharedViewChanged += OnSharedViewChanged;
        // Telemetry may arrive several times per second for many charts at once.  A
        // bounded ~1.7-Hz telemetry refresh keeps controls responsive while every raw
        // packet continues to be written to the diagnostic run/log model.  Decorative
        // gauges use their own 10–15 FPS cap; charts do not need screen-refresh cadence.
        // Rendering hundreds/thousands of plot points at Render priority can delay
        // input/ScrollViewer processing. The capture and samples still run at full rate.
        _renderTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(DefaultRenderIntervalMilliseconds)
        };
        _renderTimer.Tick += (_, _) =>
        {
            _renderTimer.Stop();
            if (!_renderQueued) return;
            _renderQueued = false;
            if (IsVisible && IsInsideScrollViewport()) InvalidateVisual();
        };
    }

    public void Configure(params RealtimeSeriesDefinition[] series)
    {
        _series.Clear();
        _series.AddRange(series);
        _samples.Clear();
        _visibleSampleViews.Clear();
        _renderSampleBuffers.Clear();
        _visibility.Clear();
        foreach (var item in series)
        {
            _samples[item.Key] = [];
            _visibleSampleViews[item.Key] = new SampleView();
            _renderSampleBuffers[item.Key] = new List<Sample>();
            _visibility[item.Key] = true;
        }
        var trackCount = Math.Max(1, series.Where(item => IsSeriesVisible(item.Key))
            .Select(ScaleGroupFor).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        MinHeight = MultiTrackMode
            ? Math.Max(PreferredStandardHeight, 112 + trackCount * PreferredTrackHeight)
            : PreferredStandardHeight;
        ResetZoom();
    }

    public void SetSeriesVisible(string key, bool visible)
    {
        if (!_visibility.ContainsKey(key)) return;
        _visibility[key] = visible;
        if (MultiTrackMode)
        {
            var trackCount = Math.Max(1, _series.Where(item => IsSeriesVisible(item.Key))
                .Select(ScaleGroupFor).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            MinHeight = Math.Max(PreferredStandardHeight, 112 + trackCount * PreferredTrackHeight);
        }
        InvalidateVisual();
    }

    public bool IsSeriesVisible(string key) => !_visibility.TryGetValue(key, out var visible) || visible;

    public void SetOperations(IEnumerable<RealtimeChartOperation> operations)
    {
        _operations.Clear();
        _operations.AddRange(operations.OrderBy(item => item.StartedAt));
        InvalidateVisual();
    }

    public void UpsertOperation(RealtimeChartOperation operation)
    {
        var index = _operations.FindIndex(item =>
            string.Equals(item.Key, operation.Key, StringComparison.OrdinalIgnoreCase));
        if (index >= 0) _operations[index] = operation;
        else _operations.Add(operation);
        _operations.Sort((left, right) => left.StartedAt.CompareTo(right.StartedAt));
        InvalidateVisual();
    }

    public void MarkTelemetryGap(DateTimeOffset time)
    {
        var index = _explicitGaps.BinarySearch(time);
        if (index < 0) index = ~index;
        if (index > 0 && Math.Abs((_explicitGaps[index - 1] - time).TotalSeconds) <= 1 ||
            index < _explicitGaps.Count && Math.Abs((_explicitGaps[index] - time).TotalSeconds) <= 1)
            return;
        _explicitGaps.Insert(index, time);
        InvalidateVisual();
    }

    public void AddSample(DateTimeOffset time, IReadOnlyDictionary<string, double> values)
    {
        var changed = false;
        foreach (var item in _series)
        {
            if (!values.TryGetValue(item.Key, out var value) || !double.IsFinite(value)) continue;
            var points = _samples[item.Key];
            if (points.Count > 0 && points[^1].Time == time) points[^1] = new Sample(time, value);
            else points.Add(new Sample(time, value));
            CompactIfNeeded(points);
            changed = true;
        }
        // A collapsed tab can continue collecting its bounded history without forcing WPF
        // to schedule a render that the user cannot see.
        // WPF IsVisible is true even for a chart far outside a scrolled viewport.
        // Updating those off-screen visual trees was delaying scroll and input.
        if (changed && IsVisible && IsInsideScrollViewport()) RequestRender();
    }

    public void ReplaceSeriesSamples(string key, IReadOnlyList<(DateTimeOffset Time, double Value)> values)
    {
        if (!_samples.TryGetValue(key, out var points)) return;
        points.Clear();
        foreach (var (time, value) in values.OrderBy(item => item.Time))
            if (double.IsFinite(value)) points.Add(new Sample(time, value));
        CompactIfNeeded(points);
        if (IsVisible && IsInsideScrollViewport()) RequestRender();
    }

    private bool IsInsideScrollViewport()
    {
        // Reuse the closest scrolled viewport. The chart's samples are still stored
        // even if it currently sits above/below the visible page.
        try
        {
            System.Windows.DependencyObject? parent = this;
            while ((parent = VisualTreeHelper.GetParent(parent)) is not null)
            {
                if (parent is not System.Windows.Controls.ScrollContentPresenter viewport) continue;
                if (viewport.ActualWidth <= 0 || viewport.ActualHeight <= 0) return false;
                var bounds = TransformToAncestor(viewport).TransformBounds(
                    new Rect(new WpfPoint(0, 0), RenderSize));
                var visibleBounds = new Rect(0, 0, viewport.ActualWidth, viewport.ActualHeight);
                return bounds.IntersectsWith(visibleBounds);
            }
        }
        catch (InvalidOperationException)
        {
            // A chart can temporarily be moved between a service tab and its host
            // while WPF rearranges the visual tree; defer until the next sample.
            return false;
        }
        return true;
    }

    private void RequestRender()
    {
        if (_renderQueued) return;
        _renderQueued = true;
        if (!_renderTimer.IsEnabled) _renderTimer.Start();
    }

    private void CompactIfNeeded(List<Sample> points)
    {
        var limit = Math.Max(1_000, MaximumStoredSamplesPerSeries);
        if (points.Count <= limit * CompactionTriggerFactor) return;

        // Keep the newest portion unmodified for precise live inspection.  Only the
        // older visual history is compacted; every bucket preserves first/min/max/last
        // so narrow current and temperature peaks cannot disappear.
        var recentCount = Math.Min(1_500, Math.Max(250, limit / 4));
        var sourceCount = points.Count;
        var oldCount = Math.Max(0, sourceCount - recentCount);
        var oldTarget = Math.Max(4, limit - recentCount);
        var bucketCount = Math.Max(2, oldTarget / 4);
        var bucketSize = Math.Max(1, (int)Math.Ceiling(oldCount / (double)bucketCount));
        var compacted = new List<Sample>(limit);
        for (var start = 0; start < oldCount; start += bucketSize)
        {
            var end = Math.Min(oldCount, start + bucketSize);
            var minIndex = start;
            var maxIndex = start;
            for (var index = start + 1; index < end; index++)
            {
                if (points[index].Value < points[minIndex].Value) minIndex = index;
                if (points[index].Value > points[maxIndex].Value) maxIndex = index;
            }
            AddBucketExtrema(compacted, points, start, minIndex, maxIndex, end - 1);
        }
        for (var index = oldCount; index < sourceCount; index++) compacted.Add(points[index]);
        points.Clear();
        points.AddRange(compacted);
    }

    private static void AddBucketExtrema(List<Sample> target, IReadOnlyList<Sample> source,
        int first, int minimum, int maximum, int last)
    {
        Span<int> indexes = stackalloc int[4] { first, minimum, maximum, last };
        // Four-item insertion sort is cheaper than allocating Distinct/OrderBy iterators.
        for (var index = 1; index < indexes.Length; index++)
        {
            var value = indexes[index];
            var position = index - 1;
            while (position >= 0 && indexes[position] > value)
            {
                indexes[position + 1] = indexes[position];
                position--;
            }
            indexes[position + 1] = value;
        }
        var previous = -1;
        foreach (var index in indexes)
        {
            if (index == previous) continue;
            target.Add(source[index]);
            previous = index;
        }
    }

    public void Clear()
    {
        _renderTimer.Stop();
        _renderQueued = false;
        foreach (var points in _samples.Values) points.Clear();
        _operations.Clear();
        _explicitGaps.Clear();
        _hoverPosition = null;
        _hoverTime = null;
        ResetZoom();
    }

    public void ResetZoom()
    {
        _zoom = 1;
        _zoomCenter = 0.5;
        InvalidateVisual();
        if (_dataEnd > _dataStart)
            SharedViewChanged?.Invoke(this, CursorGroup, _dataStart, _dataEnd);
    }

    public void FocusTime(DateTimeOffset time, double windowSeconds = 30)
    {
        var nonEmptySeries = _samples.Values.Where(points => points.Count > 0).ToArray();
        if (nonEmptySeries.Length == 0) return;
        var rangeSeries = _series.Where(item => !item.ExcludeFromTimeRange)
            .Select(item => _samples[item.Key]).Where(points => points.Count > 0).ToArray();
        if (rangeSeries.Length == 0) rangeSeries = nonEmptySeries;
        _dataStart = rangeSeries.Min(points => points[0].Time);
        _dataEnd = rangeSeries.Max(points => points[^1].Time)
            .AddSeconds(Math.Max(0, FutureHorizonSeconds));
        var total = Math.Max(1, (_dataEnd - _dataStart).TotalSeconds);
        var visible = Math.Clamp(windowSeconds, 1, total);
        _zoom = Math.Clamp(total / visible, 1, 200);
        _zoomCenter = Math.Clamp((time - _dataStart).TotalSeconds / total, 0, 1);
        BuildView();
        InvalidateVisual();
        SharedViewChanged?.Invoke(this, CursorGroup, _viewStart, _viewEnd);
        SharedCursorChanged?.Invoke(this, CursorGroup, time);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        _frameBrushes.Clear();
        _framePens.Clear();
        var width = Math.Max(ActualWidth, 1);
        var height = Math.Max(ActualHeight, 1);
        dc.DrawRoundedRectangle(new SolidColorBrush(MediaColor.FromRgb(10, 20, 36)),
            new WpfPen(new SolidColorBrush(MediaColor.FromRgb(42, 66, 97)), 1),
            new Rect(0.5, 0.5, width - 1, height - 1), 8, 8);

        _legendHitAreas.Clear();
        if (CompactMode)
        {
            DrawCompactSparkline(dc, width, height);
            return;
        }
        var visibleSeries = _series.Where(item => IsSeriesVisible(item.Key)).ToArray();
        var legendSeries = ShowHiddenSeriesInLegend ? _series.ToArray() : visibleSeries;
        var hasRightAxis = !MultiTrackMode && visibleSeries.Any(item => item.UseRightAxis);
        var stateLegendRows = legendSeries.Any(item => item.IsState)
            ? 1 + (legendSeries.Any(item => item.Key.Contains("rtk_status", StringComparison.OrdinalIgnoreCase)) &&
                    legendSeries.Any(item => item.IsState && !item.Key.Contains("rtk_status", StringComparison.OrdinalIgnoreCase)) ? 1 : 0)
            : 0;
        var legendHeight = Math.Max(35, 14 + EstimateLegendRows(legendSeries, width) * 19 + stateLegendRows * 18);
        var plotTop = LegendAtBottom ? 12 : legendHeight;
        var plotBottomReserve = LegendAtBottom ? legendHeight + 38 : 38;
        var sideReserve = LegendAtSide ? Math.Min(165, width * 0.32) : 0;
        if (LegendAtSide)
        {
            plotTop = 12;
            plotBottomReserve = 29;
        }
        _plotArea = new Rect(98, plotTop, Math.Max(width - (hasRightAxis ? 170 : 120) - sideReserve, 1),
            Math.Max(height - plotTop - plotBottomReserve, 1));
        var nonEmptySeries = _series.Select(item => _samples[item.Key]).Where(points => points.Count > 0).ToArray();
        if (nonEmptySeries.Length == 0)
        {
            DrawLegend(dc, legendSeries);
            DrawText(dc, "Ожидание телеметрии…", 18, new WpfPoint(18, 18), MediaColor.FromRgb(156, 176, 201));
            DrawClearButton(dc, false);
            return;
        }

        var rangeSeries = _series.Where(item => !item.ExcludeFromTimeRange)
            .Select(item => _samples[item.Key]).Where(points => points.Count > 0).ToArray();
        if (rangeSeries.Length == 0) rangeSeries = nonEmptySeries;
        _dataStart = rangeSeries.Min(points => points[0].Time);
        _dataEnd = rangeSeries.Max(points => points[^1].Time)
            .AddSeconds(Math.Max(0, FutureHorizonSeconds));
        BuildView();
        _groupScales.Clear();
        _groupPlotAreas.Clear();
        if (MultiTrackMode && visibleSeries.Length > 0)
        {
            BuildMultiTrackLayout(visibleSeries);
            DrawMultiTrackGrid(dc, visibleSeries);
        }
        else
        {
            var leftStateOnly = visibleSeries.Where(item => !item.UseRightAxis).All(item => item.IsState);
            var rightStateOnly = visibleSeries.Where(item => item.UseRightAxis).All(item => item.IsState);
            _leftScale = BuildAxisScale(visibleSeries, false, FixedMinimum, FixedMaximum,
                MinimumSpan, TickCount, leftStateOnly);
            _rightScale = BuildAxisScale(visibleSeries, true, RightFixedMinimum,
                RightFixedMaximum, RightMinimumSpan, RightTickCount, rightStateOnly);
            DrawGrid(dc, _leftScale, _rightScale, hasRightAxis);
        }
        DrawOperations(dc);
        DrawLegend(dc, legendSeries);
        foreach (var definition in visibleSeries) DrawSeries(dc, definition);
        if (ShowPointValueLabels) DrawPeriodicValueLabels(dc, visibleSeries);
        if (ShowPeakValueLabels) DrawPeakValueLabels(dc, visibleSeries);
        if (ShowLatestValueLabels) DrawLatestValueLabels(dc, visibleSeries);
        if (_zoom > 1.001)
            DrawLabel(dc, $"масштаб ×{_zoom:0.0} · двойной щелчок — весь тест",
                new WpfPoint(Math.Max(_plotArea.Left, _plotArea.Right - 238), _plotArea.Top + 6),
                MediaColor.FromRgb(92, 169, 255));
        if (_hoverPosition is not null && _hoverTime is not null)
            DrawHover(dc, _hoverPosition.Value, _hoverTime.Value, visibleSeries);
        DrawClearButton(dc, true);
    }

    // A 100–140 px card cannot fit the 98 px chart-axis margin, legends and time labels.
    // Draw a true-data-only sparkline instead; keep the full analyzer chart unchanged.
    private void DrawCompactSparkline(DrawingContext dc, double width, double height)
    {
        _clearButtonArea = Rect.Empty;
        _hoverPosition = null;
        _hoverTime = null;
        _plotArea = new Rect(7, 26, Math.Max(1, width - 14), Math.Max(1, height - 34));
        var definition = _series.FirstOrDefault(item => IsSeriesVisible(item.Key));
        if (definition is null) return;
        var samples = _samples[definition.Key];
        if (samples.Count == 0)
        {
            DrawText(dc, "NO DATA", 11, new WpfPoint(8, Math.Max(8, height / 2 - 7)),
                MediaColor.FromRgb(146, 161, 181));
            return;
        }

        // Only received samples are drawn. The window is bounded to avoid excessive
        // work on each WPF repaint, but no data are synthesized or repeated.
        var count = Math.Min(120, samples.Count);
        var first = samples.Count - count;
        var low = double.PositiveInfinity;
        var high = double.NegativeInfinity;
        for (var i = first; i < samples.Count; i++)
        {
            low = Math.Min(low, samples[i].Value);
            high = Math.Max(high, samples[i].Value);
        }
        var padding = Math.Max(0.25, (high - low) * 0.15);
        var fullSpan = high - low + 2 * padding;
        var color = definition.Color;
        var grid = PenFor(MediaColor.FromRgb(40, 72, 94), 0.7);
        var centerY = _plotArea.Top + _plotArea.Height / 2;
        dc.DrawLine(grid, new WpfPoint(_plotArea.Left, centerY),
            new WpfPoint(_plotArea.Right, centerY));
        WpfPoint Point(int index)
        {
            var sample = samples[first + index];
            var x = _plotArea.Left + (count == 1 ? _plotArea.Width / 2 :
                _plotArea.Width * index / (count - 1d));
            var y = _plotArea.Bottom - (sample.Value - low + padding) / fullSpan * _plotArea.Height;
            return new WpfPoint(x, y);
        }
        for (var index = 1; index < count; index++)
        {
            if ((samples[first + index].Time - samples[first + index - 1].Time).TotalSeconds >
                BreakLineAfterSeconds) continue;
            dc.DrawLine(PenFor(color, 1.8), Point(index - 1), Point(index));
        }
        var latest = samples[^1];
        var lastPoint = Point(count - 1);
        dc.DrawEllipse(BrushFor(color), new WpfPen(MediaBrushes.White, 0.7), lastPoint, 2.8, 2.8);
        var unit = definition.Unit ?? Unit;
        var valueLabel = $"{FormatNumeric(definition, latest.Value)}{(string.IsNullOrWhiteSpace(unit) ? "" : " " + unit)}";
        DrawText(dc, valueLabel, 11, new WpfPoint(8, 5), color);
    }

    private void DrawClearButton(DrawingContext dc, bool enabled)
    {
        if (HoverOnlyControls && !IsMouseOver)
        {
            _clearButtonArea = Rect.Empty;
            return;
        }
        const double width = 92;
        const double height = 26;
        _clearButtonArea = new Rect(Math.Max(8, ActualWidth - width - 10), 7, width, height);
        var border = enabled ? MediaColor.FromRgb(69, 212, 157) : MediaColor.FromRgb(74, 92, 116);
        var fill = enabled ? MediaColor.FromArgb(232, 19, 69, 71) : MediaColor.FromArgb(220, 31, 45, 64);
        dc.DrawRoundedRectangle(new SolidColorBrush(fill), new WpfPen(new SolidColorBrush(border), 1),
            _clearButtonArea, 6, 6);
        var text = CreateText("Очистить", 11, enabled
            ? MediaColor.FromRgb(245, 250, 252) : MediaColor.FromRgb(146, 161, 181));
        dc.DrawText(text, new WpfPoint(_clearButtonArea.Left + (_clearButtonArea.Width - text.Width) / 2,
            _clearButtonArea.Top + (_clearButtonArea.Height - text.Height) / 2));
    }

    private int EstimateLegendRows(IReadOnlyList<RealtimeSeriesDefinition> series, double width)
    {
        var rows = 1;
        var x = 14d;
        foreach (var definition in series)
        {
            var chars = definition.Label.Length + (ShowStatistics && !definition.IsState ? 30 : 13);
            var estimated = Math.Max(120, chars * 6.7);
            if (x + estimated > width - 18 && x > 14) { rows++; x = 14; }
            x += estimated;
        }
        return rows;
    }

    private void BuildView()
    {
        var total = Math.Max(1, (_dataEnd - _dataStart).TotalSeconds);
        var visible = total / Math.Max(1, _zoom);
        var center = _dataStart + TimeSpan.FromSeconds(total * Math.Clamp(_zoomCenter, 0, 1));
        var start = center - TimeSpan.FromSeconds(visible / 2);
        var end = center + TimeSpan.FromSeconds(visible / 2);
        if (start < _dataStart) { end += _dataStart - start; start = _dataStart; }
        if (end > _dataEnd) { start -= end - _dataEnd; end = _dataEnd; }
        _viewStart = start < _dataStart ? _dataStart : start;
        _viewEnd = end > _dataEnd ? _dataEnd : end;
        _viewSeconds = Math.Max(1, (_viewEnd - _viewStart).TotalSeconds);
    }

    private IReadOnlyList<Sample> VisibleSamples(string key)
    {
        var points = _samples[key];
        var view = _visibleSampleViews[key];
        if (points.Count == 0)
        {
            view.Reset(points, 0, 0);
            return view;
        }
        var low = 0;
        var high = points.Count;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (points[middle].Time < _viewStart) low = middle + 1;
            else high = middle;
        }
        var start = low;
        low = start;
        high = points.Count;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (points[middle].Time <= _viewEnd) low = middle + 1;
            else high = middle;
        }
        view.Reset(points, start, low - start);
        return view;
    }

    private IReadOnlyList<Sample> RenderSamples(string key)
    {
        var visible = VisibleSamples(key);
        // Drawing more points than horizontal pixels adds no information, but it makes
        // multi-hour WPF charts progressively slower. Preserve extrema in each bucket so
        // narrow current/temperature peaks remain visible.
        var maximum = Math.Max(240, (int)Math.Ceiling(_plotArea.Width * 1.35));
        if (visible.Count <= maximum) return visible;
        var bucketCount = Math.Max(2, maximum / 4);
        var bucketSize = Math.Max(1, (int)Math.Ceiling(visible.Count / (double)bucketCount));
        var rendered = _renderSampleBuffers[key];
        rendered.Clear();
        if (rendered.Capacity < maximum) rendered.Capacity = maximum;
        for (var start = 0; start < visible.Count; start += bucketSize)
        {
            var end = Math.Min(visible.Count, start + bucketSize);
            var minIndex = start;
            var maxIndex = start;
            for (var index = start + 1; index < end; index++)
            {
                if (visible[index].Value < visible[minIndex].Value) minIndex = index;
                if (visible[index].Value > visible[maxIndex].Value) maxIndex = index;
            }
            AddBucketExtrema(rendered, visible, start, minIndex, maxIndex, end - 1);
        }
        return rendered;
    }

    private void DrawSeries(DrawingContext dc, RealtimeSeriesDefinition definition)
    {
        var points = RenderSamples(definition.Key);
        if (points.Count == 0) return;
        var scale = ScaleFor(definition);
        var area = PlotAreaFor(definition);
        var peakMask = BuildPeakMask(definition, points);
        // Numerical telemetry is deliberately rendered as a curve. Area remains a
        // compatibility value for saved layouts, but no longer paints a fill.
        if (definition.RenderMode == ChartSeriesRenderMode.Column) DrawColumns(dc, definition, points, scale, area);
        else if (points.Count > 1)
        {
            var warningPen = PenFor(MediaColor.FromRgb(255, 74, 91), 3);
            var explicitGapIndex = FirstGapAfter(points[0].Time);
            for (var index = 1; index < points.Count; index++)
            {
                while (explicitGapIndex < _explicitGaps.Count &&
                       _explicitGaps[explicitGapIndex] <= points[index - 1].Time) explicitGapIndex++;
                var hasExplicitGap = explicitGapIndex < _explicitGaps.Count &&
                                     _explicitGaps[explicitGapIndex] <= points[index].Time;
                var sampleInterval = (points[index].Time - points[index - 1].Time).TotalSeconds;
                var gapSeconds = definition.GapOverrideSeconds ?? BreakLineAfterSeconds;
                var delayedSample = sampleInterval > gapSeconds;
                // Moderate pauses in real polling are visualized with dashed bridges,
                // not invented solid measurements. Confirmed disconnects and long
                // absences remain disconnected. State transitions are never guessed.
                if (hasExplicitGap || sampleInterval > Math.Max(45, gapSeconds * 3) ||
                    (definition.IsState && delayedSample)) continue;
                var displayValue = IsTemperatureSeries(definition)
                    ? Math.Max(points[index - 1].Value, points[index].Value)
                    : (points[index - 1].Value + points[index].Value) / 2d;
                var displayColor = ValueColor(definition, displayValue);
                var pen = delayedSample ? PenFor(definition.Color, 2, dashed: true)
                    : definition.IsState || IsTemperatureSeries(definition) || IsSignedSeries(definition) || IsSatelliteSeries(definition)
                        ? PenFor(displayColor, displayColor == definition.Color ? 2 : 3)
                        : peakMask[index - 1] || peakMask[index]
                            ? warningPen : PenFor(definition.Color, 2);
                var previous = Map(points[index - 1], definition, scale, area);
                var current = Map(points[index], definition, scale, area);
                if (definition.RenderMode == ChartSeriesRenderMode.Step)
                {
                    var corner = new WpfPoint(current.X, previous.Y);
                    dc.DrawLine(pen, previous, corner);
                    dc.DrawLine(pen, corner, current);
                }
                else dc.DrawLine(pen, previous, current);
            }
        }
        DrawPoint(dc, definition, points[^1], scale, area);
    }

    private int FirstGapAfter(DateTimeOffset time)
    {
        var low = 0;
        var high = _explicitGaps.Count;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (_explicitGaps[middle] <= time) low = middle + 1;
            else high = middle;
        }
        return low;
    }

    private SolidColorBrush BrushFor(MediaColor color)
    {
        if (_frameBrushes.TryGetValue(color, out var brush)) return brush;
        brush = new SolidColorBrush(color);
        brush.Freeze();
        _frameBrushes[color] = brush;
        return brush;
    }

    private WpfPen PenFor(MediaColor color, double thickness, bool dashed = false)
    {
        var key = new PenKey(color, thickness, dashed);
        if (_framePens.TryGetValue(key, out var pen)) return pen;
        pen = new WpfPen(BrushFor(color), thickness);
        if (dashed) pen.DashStyle = DashStyles.Dash;
        pen.Freeze();
        _framePens[key] = pen;
        return pen;
    }

    private bool[] BuildPeakMask(RealtimeSeriesDefinition definition, IReadOnlyList<Sample> points)
    {
        var mask = new bool[points.Count];
        for (var index = 0; index < points.Count; index++)
            mask[index] = IsWarning(definition, points[index].Value);
        if (definition.HighlightUnexpectedZero)
            ApplyUnexpectedZeroMask(definition, points, mask);
        if (definition.IsState || points.Count < 9) return mask;

        var pool = ArrayPool<double>.Shared;
        var values = pool.Rent(points.Count);
        var deviations = pool.Rent(points.Count);
        double median;
        double mad;
        double rawRange;
        try
        {
            for (var index = 0; index < points.Count; index++) values[index] = points[index].Value;
            Array.Sort(values, 0, points.Count);
            median = Median(values, points.Count);
            rawRange = values[points.Count - 1] - values[0];
            for (var index = 0; index < points.Count; index++)
                deviations[index] = Math.Abs(points[index].Value - median);
            Array.Sort(deviations, 0, points.Count);
            mad = Median(deviations, points.Count);
        }
        finally
        {
            pool.Return(values);
            pool.Return(deviations);
        }
        var range = Math.Max(rawRange, MinimumSpan);
        var threshold = Math.Max(Math.Max(mad * 6.0, range * 0.12), MinimumSpan * 0.10);
        var minimumProminence = MinimumSignificantProminence(definition, range);
        if (threshold <= 0 || !double.IsFinite(threshold)) return mask;

        for (var index = 2; index < points.Count - 2; index++)
        {
            var deviation = points[index].Value - median;
            if (Math.Abs(deviation) < threshold) continue;
            var neighbourAverage = (points[index - 2].Value + points[index - 1].Value +
                                    points[index + 1].Value + points[index + 2].Value) / 4;
            var prominence = Math.Abs(points[index].Value - neighbourAverage);
            // Red points are diagnostic markers, not decorations. A normal drift of a few
            // degrees or a small control correction must stay in the regular series colour.
            if (prominence < Math.Max(Math.Max(threshold * 0.65, range * 0.08), minimumProminence)) continue;
            var isMaximum = points[index].Value >= points[index - 1].Value &&
                            points[index].Value >= points[index + 1].Value;
            var isMinimum = points[index].Value <= points[index - 1].Value &&
                            points[index].Value <= points[index + 1].Value;
            if (!isMaximum && !isMinimum) continue;
            mask[index] = true;
            var sign = Math.Sign(deviation);
            for (var offset = 1; offset <= 3; offset++)
            {
                var left = index - offset;
                var right = index + offset;
                if (left >= 0)
                {
                    var neighbourDeviation = points[left].Value - median;
                    if (Math.Sign(neighbourDeviation) == sign &&
                        Math.Abs(neighbourDeviation) >= threshold * 0.42) mask[left] = true;
                }
                if (right < points.Count)
                {
                    var neighbourDeviation = points[right].Value - median;
                    if (Math.Sign(neighbourDeviation) == sign &&
                        Math.Abs(neighbourDeviation) >= threshold * 0.42) mask[right] = true;
                }
            }
        }
        return mask;
    }

    private double MinimumSignificantProminence(RealtimeSeriesDefinition definition, double range)
    {
        var unit = definition.Unit ?? (definition.UseRightAxis ? RightUnit : Unit);
        if (IsTemperatureSeries(definition)) return 5.0;
        if (unit.StartsWith("A", StringComparison.OrdinalIgnoreCase)) return 0.8;
        if (unit.StartsWith("V", StringComparison.OrdinalIgnoreCase)) return 0.8;
        if (unit.Contains("rpm", StringComparison.OrdinalIgnoreCase)) return 500;
        if (unit.Contains("м/с", StringComparison.OrdinalIgnoreCase)) return 0.25;
        if (unit.Contains("мм", StringComparison.OrdinalIgnoreCase)) return 4.0;
        if (unit.Contains('%')) return 10.0;
        if (unit.StartsWith("W", StringComparison.OrdinalIgnoreCase)) return 15.0;
        return Math.Max(MinimumSpan * 0.35, range * 0.10);
    }

    private static void ApplyUnexpectedZeroMask(RealtimeSeriesDefinition definition,
        IReadOnlyList<Sample> points, bool[] mask)
    {
        var activeThreshold = Math.Abs(definition.ActiveThreshold ?? 0.10);
        var zeroThreshold = Math.Abs(definition.ZeroThreshold ?? 0.05);
        var active = new bool[points.Count];
        var lastActiveIndex = -1;
        for (var sampleIndex = 0; sampleIndex < points.Count; sampleIndex++)
        {
            active[sampleIndex] = Math.Abs(points[sampleIndex].Value) >= activeThreshold;
            if (active[sampleIndex]) lastActiveIndex = sampleIndex;
        }
        var activeBefore = false;
        var index = 0;
        while (index < points.Count)
        {
            if (active[index])
            {
                activeBefore = true;
                index++;
                continue;
            }
            if (Math.Abs(points[index].Value) > zeroThreshold)
            {
                index++;
                continue;
            }
            var start = index;
            while (index + 1 < points.Count && Math.Abs(points[index + 1].Value) <= zeroThreshold) index++;
            var end = index;
            var activeAfter = lastActiveIndex > end;
            // A zero plateau is an interruption only when the signal was active before it
            // and becomes active again afterwards.  A normal final stop stays in the
            // regular series colour and is not misdiagnosed as a fault.
            if (activeBefore && activeAfter)
            {
                for (var sampleIndex = Math.Max(0, start - 1);
                     sampleIndex <= Math.Min(points.Count - 1, end + 1); sampleIndex++)
                    mask[sampleIndex] = true;
            }
            index++;
        }
    }

    private static double Median(double[] orderedValues, int count)
    {
        if (count == 0) return 0;
        var middle = count / 2;
        return count % 2 == 0
            ? (orderedValues[middle - 1] + orderedValues[middle]) / 2
            : orderedValues[middle];
    }

    private static double MedianValue(IReadOnlyList<Sample> points)
    {
        if (points.Count == 0) return 0;
        var values = ArrayPool<double>.Shared.Rent(points.Count);
        try
        {
            for (var index = 0; index < points.Count; index++) values[index] = points[index].Value;
            Array.Sort(values, 0, points.Count);
            return Median(values, points.Count);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(values);
        }
    }

    private void DrawColumns(DrawingContext dc, RealtimeSeriesDefinition definition, IReadOnlyList<Sample> points,
        AxisScale scale, Rect area)
    {
        var width = Math.Clamp(_plotArea.Width / Math.Max(points.Count, 1) * 0.72, 2, 22);
        foreach (var sample in points)
        {
            var point = Map(sample, definition, scale, area);
            var color = ValueColor(definition, sample.Value);
            dc.DrawRoundedRectangle(BrushFor(MediaColor.FromArgb(185, color.R, color.G, color.B)), null,
                new Rect(point.X - width / 2, point.Y, width, Math.Max(1, area.Bottom - point.Y)), 2, 2);
        }
    }

    private void DrawPoint(DrawingContext dc, RealtimeSeriesDefinition definition, Sample sample, AxisScale scale,
        Rect area)
    {
        var color = ValueColor(definition, sample.Value);
        dc.DrawEllipse(BrushFor(color), null, Map(sample, definition, scale, area), 3.5, 3.5);
    }

    private IReadOnlyList<IReadOnlyList<Sample>> SplitAtGaps(IReadOnlyList<Sample> points)
    {
        var sections = new List<IReadOnlyList<Sample>>();
        var current = new List<Sample>();
        foreach (var point in points)
        {
            if (current.Count > 0 && (point.Time - current[^1].Time).TotalSeconds > BreakLineAfterSeconds)
            {
                sections.Add(current);
                current = [];
            }
            current.Add(point);
        }
        if (current.Count > 0) sections.Add(current);
        return sections;
    }

    private string ScaleGroupFor(RealtimeSeriesDefinition definition) =>
        string.IsNullOrWhiteSpace(definition.ScaleGroup) ? definition.Key : definition.ScaleGroup;

    private AxisScale ScaleFor(RealtimeSeriesDefinition definition)
    {
        if (MultiTrackMode && _groupScales.TryGetValue(ScaleGroupFor(definition), out var scale)) return scale;
        return definition.UseRightAxis ? _rightScale : _leftScale;
    }

    private Rect PlotAreaFor(RealtimeSeriesDefinition definition)
    {
        if (MultiTrackMode && _groupPlotAreas.TryGetValue(ScaleGroupFor(definition), out var area)) return area;
        return _plotArea;
    }

    private void BuildMultiTrackLayout(IReadOnlyList<RealtimeSeriesDefinition> visibleSeries)
    {
        var groups = visibleSeries.GroupBy(ScaleGroupFor).ToArray();
        var gap = groups.Length > 1 ? 8d : 0d;
        var height = Math.Max(28, (_plotArea.Height - gap * (groups.Length - 1)) / groups.Length);
        for (var index = 0; index < groups.Length; index++)
        {
            var group = groups[index];
            var first = group.First();
            var area = new Rect(_plotArea.Left, _plotArea.Top + index * (height + gap), _plotArea.Width, height);
            var scale = BuildSeriesScale(group, first.ScaleMinimum, first.ScaleMaximum,
                Math.Max(MinimumSpan, 0.0001), Math.Clamp(TickCount, 2, 16),
                group.All(item => item.IsState));
            _groupPlotAreas[group.Key] = area;
            _groupScales[group.Key] = scale;
        }
    }

    private void DrawMultiTrackGrid(DrawingContext dc, IReadOnlyList<RealtimeSeriesDefinition> visibleSeries)
    {
        var gridPen = new WpfPen(new SolidColorBrush(MediaColor.FromRgb(31, 49, 73)), 1);
        foreach (var group in visibleSeries.GroupBy(ScaleGroupFor))
        {
            var first = group.First();
            var area = _groupPlotAreas[group.Key];
            var scale = _groupScales[group.Key];
            DrawConfirmedCriticalZone(dc, first, scale, area);
            var ticks = Math.Clamp((int)Math.Round((scale.Maximum - scale.Minimum) /
                Math.Max(scale.Step, 0.000001)), 2, 20);
            for (var index = 0; index <= ticks; index++)
            {
                var y = area.Top + area.Height * index / ticks;
                dc.DrawLine(gridPen, new WpfPoint(area.Left, y), new WpfPoint(area.Right, y));
                var value = scale.Maximum - (scale.Maximum - scale.Minimum) * index / ticks;
                DrawText(dc, first.IsState ? FormatStateValue(first, value) : FormatAxisValue(value, scale.Step),
                    10, new WpfPoint(first.IsState ? 8 : 48, y - 7), MediaColor.FromRgb(156, 176, 201));
            }
            var unit = first.Unit ?? Unit;
            var label = !string.IsNullOrWhiteSpace(first.TrackLabel) ? first.TrackLabel :
                group.Count() == 1 ? first.Label : string.Join(" / ", group.Select(item => item.Label));
            DrawVerticalAxisTitle(dc, string.IsNullOrWhiteSpace(unit) ? label : $"{label} · {unit}",
                area, MediaColor.FromArgb(215, first.Color.R, first.Color.G, first.Color.B));
            DrawScaleBoundaries(dc, scale, area);
        }
        DrawTimeGrid(dc, _plotArea, drawVerticalLines: true);
    }

    private void DrawConfirmedCriticalZone(DrawingContext dc, RealtimeSeriesDefinition definition,
        AxisScale scale, Rect area)
    {
        if (string.IsNullOrWhiteSpace(definition.CriticalSource)) return;
        var red = new SolidColorBrush(MediaColor.FromArgb(34, 255, 74, 91));
        var redPen = new WpfPen(new SolidColorBrush(MediaColor.FromArgb(210, 255, 74, 91)), 1);
        if (definition.CriticalAbove is double high)
        {
            var y = MapY(high, scale, area);
            dc.DrawRectangle(red, null, new Rect(area.Left, area.Top, area.Width, Math.Max(0, y - area.Top)));
            dc.DrawLine(redPen, new WpfPoint(area.Left, y), new WpfPoint(area.Right, y));
        }
        if (definition.CriticalBelow is double low)
        {
            var y = MapY(low, scale, area);
            dc.DrawRectangle(red, null, new Rect(area.Left, y, area.Width, Math.Max(0, area.Bottom - y)));
            dc.DrawLine(redPen, new WpfPoint(area.Left, y), new WpfPoint(area.Right, y));
        }
    }

    private void DrawGrid(DrawingContext dc, AxisScale left, AxisScale right, bool hasRightAxis)
    {
        if (MinorTickStep is > 0 && left.Maximum > left.Minimum)
        {
            var minorPen = new WpfPen(new SolidColorBrush(MediaColor.FromRgb(22, 37, 57)), 0.65);
            var first = Math.Ceiling(left.Minimum / MinorTickStep.Value) * MinorTickStep.Value;
            for (var value = first; value < left.Maximum && value - first < MinorTickStep.Value * 200;
                 value += MinorTickStep.Value)
            {
                var majorRatio = (value - left.Minimum) / Math.Max(left.Step, 0.000001);
                if (Math.Abs(majorRatio - Math.Round(majorRatio)) < 0.0001) continue;
                var y = MapY(value, left);
                dc.DrawLine(minorPen, new WpfPoint(_plotArea.Left, y), new WpfPoint(_plotArea.Right, y));
            }
        }

        var gridPen = new WpfPen(new SolidColorBrush(MediaColor.FromRgb(31, 49, 73)), 1);
        var ticks = Math.Clamp((int)Math.Round((left.Maximum - left.Minimum) /
            Math.Max(left.Step, 0.000001)), 2, 20);
        for (var index = 0; index <= ticks; index++)
        {
            var y = _plotArea.Top + _plotArea.Height * index / ticks;
            dc.DrawLine(gridPen, new WpfPoint(_plotArea.Left, y), new WpfPoint(_plotArea.Right, y));
            var value = left.Maximum - (left.Maximum - left.Minimum) * index / ticks;
            DrawText(dc, FormatAxisValue(value, left.Step), 11, new WpfPoint(48, y - 8),
                MediaColor.FromRgb(156, 176, 201));
        }
        if (hasRightAxis)
        {
            var rightTicks = Math.Clamp((int)Math.Round((right.Maximum - right.Minimum) /
                Math.Max(right.Step, 0.000001)), 2, 20);
            for (var index = 0; index <= rightTicks; index++)
            {
                var y = _plotArea.Top + _plotArea.Height * index / rightTicks;
                var value = right.Maximum - (right.Maximum - right.Minimum) * index / rightTicks;
                DrawText(dc, FormatAxisValue(value, right.Step), 11, new WpfPoint(_plotArea.Right + 8, y - 8),
                    MediaColor.FromRgb(156, 176, 201));
            }
        }

        DrawTimeGrid(dc, _plotArea, drawVerticalLines: true);
        var leftDefinitions = _series.Where(item => IsSeriesVisible(item.Key) && !item.UseRightAxis).ToArray();
        if (leftDefinitions.Length > 0)
        {
            var title = leftDefinitions.Length == 1 ? leftDefinitions[0].Label :
                string.Join(" / ", leftDefinitions.Take(2).Select(item => item.Label)) +
                (leftDefinitions.Length > 2 ? " / …" : string.Empty);
            var unitSuffix = string.IsNullOrWhiteSpace(Unit) ? string.Empty : $" · {Unit}";
            DrawVerticalAxisTitle(dc, title + unitSuffix, _plotArea, MediaColor.FromRgb(156, 176, 201));
        }
        if (hasRightAxis && !string.IsNullOrWhiteSpace(RightUnit))
            DrawText(dc, RightUnit, 11, new WpfPoint(_plotArea.Right + 8, _plotArea.Top - 18),
                MediaColor.FromRgb(156, 176, 201));
        DrawScaleBoundaries(dc, left, _plotArea);
    }

    private void DrawScaleBoundaries(DrawingContext dc, AxisScale scale, Rect area)
    {
        if (HideScaleBoundaryLabels) return;
        var color = MediaColor.FromArgb(145, 103, 126, 153);
        var pen = new WpfPen(new SolidColorBrush(color), 1) { DashStyle = DashStyles.Dash };
        dc.DrawLine(pen, new WpfPoint(area.Left, area.Top), new WpfPoint(area.Right, area.Top));
        dc.DrawLine(pen, new WpfPoint(area.Left, area.Bottom), new WpfPoint(area.Right, area.Bottom));
        DrawLabel(dc, $"MAX {FormatAxisValue(scale.Maximum, scale.Step)}",
            new WpfPoint(area.Left + 5, area.Top + 3), color);
        DrawLabel(dc, $"MIN {FormatAxisValue(scale.Minimum, scale.Step)}",
            new WpfPoint(area.Left + 5, Math.Max(area.Top + 3, area.Bottom - 22)), color);
    }

    private void DrawVerticalAxisTitle(DrawingContext dc, string text, Rect area, MediaColor color)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var compact = text.Length > 34 ? text[..33] + "…" : text;
        var formatted = CreateText(compact, 10.5, color);
        var center = new WpfPoint(15, area.Top + area.Height / 2);
        dc.PushTransform(new RotateTransform(-90, center.X, center.Y));
        dc.DrawText(formatted, new WpfPoint(center.X - formatted.Width / 2, center.Y - formatted.Height / 2));
        dc.Pop();
    }

    private void DrawPeakValueLabels(DrawingContext dc, IReadOnlyList<RealtimeSeriesDefinition> series)
    {
        var candidates = new List<(RealtimeSeriesDefinition Definition, Sample Sample, double Score)>();
        foreach (var definition in series.Where(item => !item.IsState))
        {
            var points = RenderSamples(definition.Key);
            if (points.Count < 2) continue;
            var mask = BuildPeakMask(definition, points);
            var median = MedianValue(points);
            var index = 0;
            while (index < mask.Length)
            {
                if (!mask[index]) { index++; continue; }
                var start = index;
                while (index + 1 < mask.Length && mask[index + 1]) index++;
                var end = index;
                var peak = Enumerable.Range(start, end - start + 1)
                    .Select(sampleIndex => points[sampleIndex])
                    .MaxBy(sample => Math.Abs(sample.Value - median));
                if (peak is not null)
                    candidates.Add((definition, peak, Math.Abs(peak.Value - median)));
                index++;
            }
        }

        foreach (var candidate in candidates.OrderByDescending(item => item.Score).Take(6))
        {
            var scale = ScaleFor(candidate.Definition);
            var area = PlotAreaFor(candidate.Definition);
            var point = Map(candidate.Sample, candidate.Definition, scale, area);
            var unit = candidate.Definition.Unit ?? (candidate.Definition.UseRightAxis ? RightUnit : Unit);
            var label = $"{FormatNumeric(candidate.Definition, candidate.Sample.Value)}{(string.IsNullOrWhiteSpace(unit) ? "" : " " + unit)}";
            var x = Math.Clamp(point.X + 8, area.Left, Math.Max(area.Left, area.Right - 125));
            var y = Math.Clamp(point.Y - 28, area.Top + 2, Math.Max(area.Top + 2, area.Bottom - 24));
            DrawLabel(dc, label, new WpfPoint(x, y), MediaColor.FromRgb(255, 74, 91));
            dc.DrawEllipse(new SolidColorBrush(MediaColor.FromRgb(255, 74, 91)),
                new WpfPen(MediaBrushes.White, 1), point, 4.5, 4.5);
        }
    }

    private void DrawTimeGrid(DrawingContext dc, Rect area, bool drawVerticalLines)
    {
        var gridPen = new WpfPen(new SolidColorBrush(MediaColor.FromRgb(31, 49, 73)), 1);
        var minorTimePen = new WpfPen(new SolidColorBrush(MediaColor.FromRgb(22, 37, 57)), 0.7);
        var intervalSeconds = Math.Max(1, TimeTickSeconds > 0 ? TimeTickSeconds : TimeTickMinutes * 60L);
        var labelSeconds = SelectLabelIntervalSeconds();
        var originUnix = TimeAxisOrigin?.ToUnixTimeSeconds() ?? 0;
        var firstTick = originUnix + (long)Math.Ceiling(
            (_viewStart.ToUnixTimeSeconds() - originUnix) / (double)intervalSeconds) * intervalSeconds;
        var drewLabel = false;
        for (var tickUnix = firstTick; tickUnix <= _viewEnd.ToUnixTimeSeconds();
             tickUnix += intervalSeconds)
        {
            var time = DateTimeOffset.FromUnixTimeSeconds(tickUnix);
            var x = area.Left + area.Width * Math.Clamp((time - _viewStart).TotalSeconds / _viewSeconds, 0, 1);
            var isLabel = (tickUnix - originUnix) % Math.Max(1, labelSeconds) == 0;
            if (drawVerticalLines)
                dc.DrawLine(isLabel ? gridPen : minorTimePen, new WpfPoint(x, area.Top), new WpfPoint(x, area.Bottom));
            if (!isLabel) continue;
            var label = TimeAxisOrigin is { } origin
                ? TimeSpan.FromSeconds(Math.Max(0, (time - origin).TotalSeconds)).ToString("hh\\:mm\\:ss")
                : time.ToLocalTime().ToString(labelSeconds < 60 ? "HH:mm:ss" : "HH:mm");
            DrawText(dc, label, 11,
                new WpfPoint(Math.Clamp(x - 18, area.Left, Math.Max(area.Left, area.Right - 36)), _plotArea.Bottom + 7),
                MediaColor.FromRgb(156, 176, 201));
            drewLabel = true;
        }
        if (!drewLabel)
            DrawText(dc, TimeAxisOrigin is { } start
                    ? TimeSpan.FromSeconds(Math.Max(0, (_viewStart - start).TotalSeconds)).ToString("hh\\:mm\\:ss")
                    : _viewStart.ToLocalTime().ToString("HH:mm"), 11,
                new WpfPoint(area.Left, _plotArea.Bottom + 7), MediaColor.FromRgb(156, 176, 201));
    }

    private static bool IsLabeledTime(DateTimeOffset time, int labelSeconds) =>
        time.ToUnixTimeSeconds() % Math.Max(1, labelSeconds) == 0;

    private int SelectLabelIntervalSeconds()
    {
        if (!AdaptiveTimeLabels) return Math.Max(1, PreferredTimeLabelSeconds);
        var preferred = PreferredTimeLabelSeconds > 0
            ? PreferredTimeLabelSeconds
            : Math.Max(1, PreferredTimeLabelMinutes) * 60;
        var needed = Math.Max(preferred,
            _viewSeconds / Math.Max(2, (int)(_plotArea.Width / 78)));
        return new[] { 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600, 7200, 10800, 21600, 43200, 86400 }
            .FirstOrDefault(value => value >= needed, 86400);
    }

    private int SelectLabelIntervalMinutes()
    {
        if (!AdaptiveTimeLabels) return Math.Max(1, PreferredTimeLabelMinutes);
        var needed = Math.Max(PreferredTimeLabelMinutes,
            Math.Max(1, _viewSeconds / 60d) / Math.Max(2, (int)(_plotArea.Width / 72)));
        return new[] { 5, 10, 15, 30, 60, 120, 180, 360, 720, 1440 }
            .FirstOrDefault(value => value >= needed, 1440);
    }

    private void DrawPeriodicValueLabels(DrawingContext dc, IReadOnlyList<RealtimeSeriesDefinition> series)
    {
        if (_viewEnd <= _viewStart) return;
        var maximumLabels = Math.Max(2, (int)(_plotArea.Width / Math.Max(70, MinimumValueLabelSpacing)));
        var intervalSeconds = SelectNiceValueIntervalSeconds(_viewSeconds / maximumLabels);
        var firstTick = (long)Math.Ceiling(_viewStart.ToUnixTimeSeconds() / (double)intervalSeconds) * intervalSeconds;
        var lastRects = new List<Rect>();
        for (var tickUnix = firstTick; tickUnix <= _viewEnd.ToUnixTimeSeconds(); tickUnix += intervalSeconds)
        {
            var time = DateTimeOffset.FromUnixTimeSeconds(tickUnix);
            foreach (var definition in series)
            {
                var nearest = FindNearest(_samples[definition.Key], time);
                if (nearest is null || Math.Abs((nearest.Time - time).TotalSeconds) > BreakLineAfterSeconds) continue;
                var scale = ScaleFor(definition);
                var area = PlotAreaFor(definition);
                var point = Map(nearest, definition, scale, area);
                var unit = definition.Unit ?? (definition.UseRightAxis ? RightUnit : Unit);
                var valueText = definition.IsState
                    ? FormatStateValue(definition, nearest.Value)
                    : $"{FormatNumeric(definition, nearest.Value)}{(string.IsNullOrWhiteSpace(unit) ? string.Empty : " " + unit)}";
                var formatted = CreateText(valueText, 9.5, MediaColor.FromRgb(238, 244, 252));
                var x = Math.Clamp(point.X + 4, area.Left, Math.Max(area.Left, area.Right - formatted.Width - 7));
                var y = Math.Clamp(point.Y - formatted.Height - 4, area.Top, Math.Max(area.Top, area.Bottom - formatted.Height));
                var rect = new Rect(x - 2, y - 1, formatted.Width + 4, formatted.Height + 2);
                var attempts = 0;
                while (lastRects.Any(existing => existing.IntersectsWith(rect)) && attempts++ < 4)
                {
                    y = Math.Clamp(y + formatted.Height + 2, area.Top, Math.Max(area.Top, area.Bottom - formatted.Height));
                    rect = new Rect(x - 2, y - 1, formatted.Width + 4, formatted.Height + 2);
                }
                dc.DrawRoundedRectangle(new SolidColorBrush(MediaColor.FromArgb(205, 14, 28, 47)), null, rect, 3, 3);
                dc.DrawText(formatted, new WpfPoint(x, y));
                lastRects.Add(rect);
            }
        }
    }

    private static long SelectNiceValueIntervalSeconds(double requiredSeconds) =>
        new long[] { 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600, 7200, 10800, 21600, 43200, 86400 }
            .FirstOrDefault(value => value >= requiredSeconds, 86400);

    private void DrawOperations(DrawingContext dc)
    {
        if (_operations.Count == 0 || _viewEnd <= _viewStart) return;
        var visible = _operations.Where(item => item.StartedAt <= _viewEnd &&
            (item.EndedAt ?? _viewEnd) >= _viewStart).ToArray();

        // Robot mode is one continuous timeline.  A dedicated single strip prevents
        // adjacent RTK captions from stacking into two or three overlapping rows.
        foreach (var operation in visible.Where(item =>
                     item.Key.StartsWith("robot-state-", StringComparison.OrdinalIgnoreCase)))
            DrawOperationSegment(dc, operation, _plotArea.Top + 3, true);

        var lanes = new DateTimeOffset[2];
        foreach (var operation in visible.Where(item =>
                     !item.Key.StartsWith("robot-state-", StringComparison.OrdinalIgnoreCase)))
        {
            var end = operation.EndedAt ?? _viewEnd;
            var lane = Array.FindIndex(lanes, available => available <= operation.StartedAt);
            if (lane < 0) lane = 0;
            lanes[lane] = end;
            DrawOperationSegment(dc, operation, _plotArea.Top + 21 + lane * 18, false);
        }
    }

    private void DrawOperationSegment(DrawingContext dc, RealtimeChartOperation operation, double y,
        bool robotState)
    {
        var end = operation.EndedAt ?? _viewEnd;
        var x1 = _plotArea.Left + Math.Clamp((operation.StartedAt - _viewStart).TotalSeconds /
            _viewSeconds, 0, 1) * _plotArea.Width;
        var x2 = _plotArea.Left + Math.Clamp((end - _viewStart).TotalSeconds /
            _viewSeconds, 0, 1) * _plotArea.Width;
        var color = operation.Status is "FAIL" or "ОТМЕНЁН"
            ? MediaColor.FromRgb(255, 74, 91) : operation.Color;
        var opacity = robotState ? (byte)72 : (byte)48;
        var brush = new SolidColorBrush(MediaColor.FromArgb(opacity, color.R, color.G, color.B));
        var pen = new WpfPen(new SolidColorBrush(MediaColor.FromArgb(215, color.R, color.G, color.B)), 1.3);
        if (x2 - x1 < 4)
        {
            dc.DrawEllipse(new SolidColorBrush(color), pen, new WpfPoint(x1, y + 6), 4, 4);
            return;
        }

        var width = Math.Max(3, x2 - x1);
        dc.DrawRoundedRectangle(brush, pen, new Rect(x1, y, width, 13), 3, 3);
        var maximumCharacters = Math.Max(0, (int)Math.Floor((width - 8) / 5.2));
        if (maximumCharacters < 5) return;
        var text = operation.Label.Length <= maximumCharacters
            ? operation.Label
            : operation.Label[..Math.Max(1, maximumCharacters - 1)] + "…";
        dc.PushClip(new RectangleGeometry(new Rect(x1 + 2, y, Math.Max(1, width - 4), 14)));
        DrawText(dc, text, 9, new WpfPoint(x1 + 4, y), color);
        dc.Pop();
    }

    private static string FormatStateValue(RealtimeSeriesDefinition definition, double value)
    {
        var state = (int)Math.Round(value);
        if (definition.Key.Contains("rtk_status", StringComparison.OrdinalIgnoreCase))
            return state switch
            {
                0 => "НЕТ ДАННЫХ",
                1 or 2 => "SINGLE",
                4 => "FIX",
                5 => "FLOAT",
                _ => "НЕИЗВЕСТНО"
            };
        if (definition.Key.Contains("vio_status", StringComparison.OrdinalIgnoreCase))
            return state switch
            {
                0 => "НЕТ ДАННЫХ",
                1 => "ИНИЦИАЛИЗАЦИЯ",
                2 => "НОРМА",
                3 => "ОШИБКА",
                _ => "НЕИЗВЕСТНО"
            };
        if (definition.Key.Contains("ins_status", StringComparison.OrdinalIgnoreCase) ||
            definition.Key.Contains("fusion", StringComparison.OrdinalIgnoreCase))
            return state switch
            {
                0 => "НЕТ ДАННЫХ",
                1 => "ИНИЦИАЛИЗАЦИЯ",
                2 => "НОРМА",
                3 => "ОШИБКА",
                _ => "НЕИЗВЕСТНО"
            };
        if (definition.NormalStateValue is double normal)
            return Math.Abs(value - normal) < 0.0001 ? "НОРМА" : "ОТКЛОНЕНИЕ";
        return state switch { 0 => "НЕТ ДАННЫХ", 1 => "НОРМА", _ => $"СОСТОЯНИЕ {state}" };
    }

    private void DrawLatestValueLabels(DrawingContext dc, IReadOnlyList<RealtimeSeriesDefinition> series)
    {
        if (_viewEnd <= _viewStart) return;
        var labels = new List<(RealtimeSeriesDefinition Definition, Sample Sample, WpfPoint Point,
            FormattedText Text, double DesiredY)>();
        foreach (var definition in series)
        {
            var sample = _samples[definition.Key].LastOrDefault();
            // While the operator inspects an older zoomed interval, do not place a current
            // value at a historical position. It returns automatically after zoom reset.
            if (sample is null || sample.Time < _viewStart || sample.Time > _viewEnd) continue;
            var scale = ScaleFor(definition);
            var area = PlotAreaFor(definition);
            var point = Map(sample, definition, scale, area);
            var unit = definition.Unit ?? (definition.UseRightAxis ? RightUnit : Unit);
            var displayValue = definition.IsState
                ? FormatStateValue(definition, sample.Value)
                : $"{FormatNumeric(definition, sample.Value)}{(string.IsNullOrWhiteSpace(unit) ? string.Empty : " " + unit)}";
            var shortLabel = definition.Label.Length <= 18
                ? definition.Label
                : definition.Label[..17] + "…";
            var text = CreateText($"{shortLabel}: {displayValue}", 10.5,
                MediaColor.FromRgb(248, 251, 255));
            labels.Add((definition, sample, point, text, point.Y - text.Height / 2));
        }

        var ordered = labels.OrderBy(item => item.DesiredY).ToArray();
        if (ordered.Length == 0) return;
        const double gap = 3;
        var maximumRowHeight = ordered.Max(item => item.Text.Height + 4 + gap);
        var rowsPerColumn = Math.Max(1, (int)Math.Floor(_plotArea.Height / maximumRowHeight));
        var columnCount = Math.Max(1, (int)Math.Ceiling(ordered.Length / (double)rowsPerColumn));
        var rightEdge = _plotArea.Right - 4;
        for (var column = 0; column < columnCount; column++)
        {
            var firstIndex = column * rowsPerColumn;
            var columnItems = ordered.Skip(firstIndex).Take(rowsPerColumn).ToArray();
            if (columnItems.Length == 0) break;
            var columnWidth = columnItems.Max(item => item.Text.Width) + 8;
            var columnLeft = Math.Max(_plotArea.Left + 3, rightEdge - columnWidth);
            var positions = new double[columnItems.Length];
            if (columnCount == 1)
            {
                for (var index = 0; index < columnItems.Length; index++)
                {
                    var minimum = index == 0
                        ? _plotArea.Top + 3
                        : positions[index - 1] + columnItems[index - 1].Text.Height + 4 + gap;
                    positions[index] = Math.Max(columnItems[index].DesiredY, minimum);
                }
                var overflow = positions[^1] + columnItems[^1].Text.Height + 4 - _plotArea.Bottom;
                if (overflow > 0)
                    for (var index = 0; index < positions.Length; index++) positions[index] -= overflow;
                var underflow = _plotArea.Top + 3 - positions[0];
                if (underflow > 0)
                    for (var index = 0; index < positions.Length; index++) positions[index] += underflow;
            }
            else
            {
                var cellHeight = _plotArea.Height / columnItems.Length;
                for (var index = 0; index < columnItems.Length; index++)
                    positions[index] = _plotArea.Top + cellHeight * (index + 0.5) -
                                       columnItems[index].Text.Height / 2;
            }

            for (var index = 0; index < columnItems.Length; index++)
            {
                var item = columnItems[index];
                var y = Math.Clamp(positions[index], _plotArea.Top + 2,
                    Math.Max(_plotArea.Top + 2, _plotArea.Bottom - item.Text.Height - 4));
                var x = rightEdge - item.Text.Width - 4;
                var rect = new Rect(x - 4, y - 2, item.Text.Width + 8, item.Text.Height + 4);
                var color = ValueColor(item.Definition, item.Sample.Value);
                var connectorEnd = new WpfPoint(rect.Right, y + item.Text.Height / 2);
                dc.DrawLine(new WpfPen(new SolidColorBrush(MediaColor.FromArgb(175, color.R, color.G, color.B)), 1),
                    item.Point, connectorEnd);
                dc.DrawRoundedRectangle(new SolidColorBrush(MediaColor.FromArgb(235, 12, 25, 43)),
                    new WpfPen(new SolidColorBrush(color), 1.2), rect, 5, 5);
                dc.DrawText(item.Text, new WpfPoint(x, y));
                dc.DrawEllipse(new SolidColorBrush(color), new WpfPen(MediaBrushes.White, 1), item.Point, 4.5, 4.5);
            }
            rightEdge = columnLeft - 8;
        }
    }

    private void DrawLegend(DrawingContext dc, IReadOnlyList<RealtimeSeriesDefinition> series)
    {
        if (HoverOnlyControls && !AlwaysShowLegend && !IsMouseOver) return;
        var x = 14d;
        var y = LegendAtBottom ? _plotArea.Bottom + 27 : 10d;
        if (LegendAtSide)
        {
            x = _plotArea.Right + (series.Any(item => item.UseRightAxis) ? 52 : 10);
            y = 42;
        }
        foreach (var definition in series)
        {
            var visible = VisibleSamples(definition.Key);
            var latest = visible.Count == 0 ? null : visible[^1];
            var unit = definition.Unit ?? (definition.UseRightAxis ? RightUnit : Unit);
            var suffix = string.IsNullOrWhiteSpace(unit) ? string.Empty : " " + unit;
            var value = latest is null ? "—" : $"{FormatNumeric(definition, latest.Value)}{suffix}";
            var sampleStatistics = latest is null || !ShowStatistics || definition.IsState
                ? default(SampleStatistics?)
                : ComputeStatistics(visible);
            var stats = sampleStatistics is null ? string.Empty :
                $" · min {FormatNumeric(definition, sampleStatistics.Value.Minimum)}" +
                $" · avg {FormatNumeric(definition, sampleStatistics.Value.Average)}" +
                $" · max {FormatNumeric(definition, sampleStatistics.Value.Maximum)}";
            var enabled = IsSeriesVisible(definition.Key);
            var text = $"{(enabled ? "●" : "○")} {definition.Label}: {(enabled ? value + stats : "скрыто")}";
            var estimatedWidth = Math.Max(120, text.Length * 6.7);
            if (!LegendAtSide && x + estimatedWidth > ActualWidth - 18 && x > 14) { x = 14; y += 19; }
            var color = !enabled ? MediaColor.FromRgb(105, 126, 151) :
                latest is not null ? ValueColor(definition, latest.Value) : definition.Color;
            if (LegendAtSide)
            {
                var available = Math.Max(0, ActualWidth - x - 5);
                var rowHeight = Math.Min(17, Math.Max(10, (ActualHeight - 47) / Math.Max(1, series.Count)));
                if (available == 0 || y + rowHeight > ActualHeight) break;
                dc.PushClip(new RectangleGeometry(new Rect(x, y, available, rowHeight)));
                DrawText(dc, text, Math.Min(rowHeight - 2, Math.Max(7, available / Math.Max(1, text.Length) * 1.7)), new WpfPoint(x, y), color);
                dc.Pop();
                _legendHitAreas[definition.Key] = new Rect(x, y, available, rowHeight);
                y += rowHeight;
            }
            else
            {
                DrawText(dc, text, 12, new WpfPoint(x, y), color);
                _legendHitAreas[definition.Key] = new Rect(x - 3, y - 3, estimatedWidth, 19);
                x += estimatedWidth;
            }
        }
        if (series.Any(item => item.IsState))
        {
            void DrawPalette(string prefix, (string Label, MediaColor Color)[] palette)
            {
                x = 14; y += 18;
                DrawText(dc, prefix, 10, new WpfPoint(x, y), MediaColor.FromRgb(190, 207, 226));
                x += prefix.Length * 6.2 + 12;
                foreach (var entry in palette)
                {
                    DrawText(dc, $"● {entry.Label}", 10, new WpfPoint(x, y), entry.Color);
                    x += entry.Label.Length * 6.2 + 28;
                }
            }
            if (series.Any(item => item.Key.Contains("rtk_status", StringComparison.OrdinalIgnoreCase)))
                DrawPalette("RTK:", new[]
                {
                    ("НЕТ ДАННЫХ", MediaColor.FromRgb(130,148,170)), ("SINGLE", MediaColor.FromRgb(255,74,91)),
                    ("FLOAT", MediaColor.FromRgb(255,138,61)), ("FIX", MediaColor.FromRgb(69,212,157))
                });
            if (series.Any(item => item.IsState && !item.Key.Contains("rtk_status", StringComparison.OrdinalIgnoreCase)))
                DrawPalette("VIO / INS:", new[]
                {
                    ("НЕТ ДАННЫХ", MediaColor.FromRgb(130,148,170)), ("ОШИБКА", MediaColor.FromRgb(255,74,91)),
                    ("ИНИЦИАЛИЗАЦИЯ", MediaColor.FromRgb(255,182,72)), ("НОРМА", MediaColor.FromRgb(69,212,157))
                });
        }
    }

    private static SampleStatistics ComputeStatistics(IReadOnlyList<Sample> samples)
    {
        if (samples.Count == 0) return default;
        var minimum = samples[0].Value;
        var maximum = samples[0].Value;
        if (samples.Count == 1) return new SampleStatistics(minimum, maximum, samples[0].Value);
        double totalSeconds = 0;
        double weighted = 0;
        for (var index = 1; index < samples.Count; index++)
        {
            minimum = Math.Min(minimum, samples[index].Value);
            maximum = Math.Max(maximum, samples[index].Value);
            var seconds = Math.Max(0, (samples[index].Time - samples[index - 1].Time).TotalSeconds);
            totalSeconds += seconds;
            weighted += (samples[index - 1].Value + samples[index].Value) / 2 * seconds;
        }
        return new SampleStatistics(minimum, maximum,
            totalSeconds <= 0 ? samples[^1].Value : weighted / totalSeconds);
    }

    private void OnMouseLeftButtonDown(object sender, WpfMouseButtonEventArgs args)
    {
        Focus();
        var position = args.GetPosition(this);
        if (_clearButtonArea.Contains(position))
        {
            Clear();
            args.Handled = true;
            return;
        }
        if (args.ClickCount == 2)
        {
            ResetZoom();
            args.Handled = true;
            return;
        }
        var legend = _legendHitAreas.FirstOrDefault(item => item.Value.Contains(position));
        if (string.IsNullOrWhiteSpace(legend.Key)) return;
        SetSeriesVisible(legend.Key, !IsSeriesVisible(legend.Key));
        args.Handled = true;
    }

    private void DrawHover(DrawingContext dc, WpfPoint pointer, DateTimeOffset time,
        IReadOnlyList<RealtimeSeriesDefinition> series)
    {
        var x = Math.Clamp(pointer.X, _plotArea.Left, _plotArea.Right);
        dc.DrawLine(new WpfPen(new SolidColorBrush(MediaColor.FromArgb(210, 210, 224, 242)), 1),
            new WpfPoint(x, _plotArea.Top), new WpfPoint(x, _plotArea.Bottom));
        DrawLabel(dc, time.ToLocalTime().ToString("HH:mm:ss"),
            new WpfPoint(Math.Clamp(x - 42, _plotArea.Left, Math.Max(_plotArea.Left, _plotArea.Right - 88)), _plotArea.Bottom + 3),
            MediaColor.FromRgb(210, 224, 242));
        var robotState = _operations.LastOrDefault(operation =>
            operation.Key.StartsWith("robot-state-", StringComparison.OrdinalIgnoreCase) &&
            operation.StartedAt <= time && (operation.EndedAt ?? _viewEnd) >= time);
        var hoverHeaderOffset = 0d;
        if (robotState is not null)
        {
            DrawLabel(dc, $"Статус робота: {robotState.Label}",
                new WpfPoint(_plotArea.Left + 7, _plotArea.Top + 5), robotState.Color);
            hoverHeaderOffset = 28;
        }
        var eventAtCursor = _operations
            .Where(operation => !operation.Key.StartsWith("robot-state-", StringComparison.OrdinalIgnoreCase))
            .Select(operation => new { Operation = operation, Distance = Math.Abs((operation.StartedAt - time).TotalSeconds) })
            .Where(item => item.Distance <= 1.5)
            .OrderBy(item => item.Distance)
            .FirstOrDefault()?.Operation;
        if (eventAtCursor is not null)
        {
            var details = string.IsNullOrWhiteSpace(eventAtCursor.Details) ? string.Empty :
                $" · {(eventAtCursor.Details.Length <= 100 ? eventAtCursor.Details : eventAtCursor.Details[..97] + "…")}";
            DrawLabel(dc, $"{eventAtCursor.StartedAt.ToLocalTime():HH:mm:ss.fff} · {eventAtCursor.Label}{details}",
                new WpfPoint(_plotArea.Left + 7, _plotArea.Top + 5 + hoverHeaderOffset), eventAtCursor.Color);
            hoverHeaderOffset += 28;
        }
        var labelOffset = 0d;
        foreach (var definition in series)
        {
            var nearest = FindNearest(_samples[definition.Key], time);
            if (nearest is null) continue;
            var scale = ScaleFor(definition);
            var area = PlotAreaFor(definition);
            var point = Map(nearest, definition, scale, area);
            var color = ValueColor(definition, nearest.Value);
            dc.DrawEllipse(new SolidColorBrush(color), new WpfPen(MediaBrushes.White, 1), point, 5, 5);
            var unit = definition.Unit ?? (definition.UseRightAxis ? RightUnit : Unit);
            var displayValue = definition.IsState ? FormatStateValue(definition, nearest.Value) :
                $"{FormatNumeric(definition, nearest.Value)}{(string.IsNullOrWhiteSpace(unit) ? "" : " " + unit)}";
            var text = $"{definition.Label}: {displayValue}";
            var labelX = point.X + 9;
            if (labelX > _plotArea.Right - Math.Min(210, text.Length * 7)) labelX = point.X - Math.Min(220, text.Length * 7.3);
            var labelY = Math.Clamp(point.Y - 13 + labelOffset,
                _plotArea.Top + hoverHeaderOffset, Math.Max(_plotArea.Top + hoverHeaderOffset, _plotArea.Bottom - 23));
            DrawLabel(dc, text, new WpfPoint(labelX, labelY), color);
            labelOffset = labelOffset == 0 ? 22 : -labelOffset;
        }
    }

    private static Sample? FindNearest(IReadOnlyList<Sample> points, DateTimeOffset target)
    {
        if (points.Count == 0) return null;
        var low = 0;
        var high = points.Count - 1;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (points[middle].Time < target) low = middle + 1;
            else high = middle;
        }
        if (low == 0) return points[0];
        var before = points[low - 1];
        var after = points[low];
        return Math.Abs((before.Time - target).Ticks) <= Math.Abs((after.Time - target).Ticks) ? before : after;
    }

    private AxisScale BuildAxisScale(IReadOnlyList<RealtimeSeriesDefinition> definitions, bool useRightAxis,
        double? fixedMinimum, double? fixedMaximum, double minimumSpan, int requestedTicks, bool stateOnly)
    {
        return BuildSeriesScale(definitions.Where(item => item.UseRightAxis == useRightAxis),
            fixedMinimum, fixedMaximum, minimumSpan, requestedTicks, stateOnly);
    }

    private AxisScale BuildSeriesScale(IEnumerable<RealtimeSeriesDefinition> definitions,
        double? fixedMinimum, double? fixedMaximum, double minimumSpan, int requestedTicks,
        bool stateOnly = false)
    {
        var hasValues = false;
        var rawMinimum = double.PositiveInfinity;
        var rawMaximum = double.NegativeInfinity;
        foreach (var definition in definitions)
        {
            var samples = VisibleSamples(definition.Key);
            if (UseSustainedScale && samples.Count > 0)
            {
                var recentEnd = samples[^1].Time;
                var recent = new List<Sample>();
                for (var index = samples.Count - 1; index >= 0 && samples[index].Time >= recentEnd.AddSeconds(-15); index--)
                    recent.Add(samples[index]);
                var stable = recent.GroupBy(sample => sample.Time.UtcTicks / TimeSpan.FromSeconds(3).Ticks)
                    .Select(group => group.OrderBy(sample => PlotValue(definition, sample.Value)).ToArray())
                    .Where(group => group.Length >= 3 &&
                        group.Max(sample => sample.Time) - group.Min(sample => sample.Time) >= TimeSpan.FromSeconds(2))
                    .Select(group => PlotValue(definition, group[group.Length / 2].Value)).ToArray();
                foreach (var value in stable)
                {
                    rawMinimum = Math.Min(rawMinimum, value);
                    rawMaximum = Math.Max(rawMaximum, value);
                    hasValues = true;
                }
                continue;
            }
            for (var index = 0; index < samples.Count; index++)
            {
                var value = PlotValue(definition, samples[index].Value);
                if (value < rawMinimum) rawMinimum = value;
                if (value > rawMaximum) rawMaximum = value;
                hasValues = true;
            }
        }
        if (UseSustainedScale && hasValues && rawMinimum > 0 && fixedMinimum is null)
            fixedMinimum = Math.Max(0, Math.Floor(rawMinimum - minimumSpan * 0.25));
        return BuildScale(hasValues, rawMinimum, rawMaximum, fixedMinimum, fixedMaximum,
            minimumSpan, requestedTicks, stateOnly);
    }

    private static AxisScale BuildScale(bool hasValues, double rawMinimum, double rawMaximum,
        double? fixedMinimum, double? fixedMaximum, double minimumSpan, int requestedTicks,
        bool stateOnly = false)
    {
        var ticks = Math.Clamp(requestedTicks, 2, 16);
        if (stateOnly && fixedMinimum is not null && fixedMaximum is not null)
            return new AxisScale(fixedMinimum.Value, fixedMaximum.Value,
                Math.Max((fixedMaximum.Value - fixedMinimum.Value) / ticks, 0.000001));

        if (!hasValues)
        {
            rawMinimum = fixedMinimum ?? 0;
            rawMaximum = fixedMaximum ?? rawMinimum + minimumSpan;
        }
        var preferredStep = fixedMinimum is not null && fixedMaximum is not null
            ? Math.Abs(fixedMaximum.Value - fixedMinimum.Value) / ticks
            : NiceNumber(Math.Max(rawMaximum - rawMinimum, minimumSpan) / ticks);
        var step = preferredStep > 0 && double.IsFinite(preferredStep) ? preferredStep : 1;
        var minimum = fixedMinimum ?? (rawMinimum >= 0
            ? 0
            : Math.Floor((rawMinimum - step * 0.45) / step) * step);
        var span = Math.Max(rawMaximum - minimum, minimumSpan);
        if (fixedMinimum is null && fixedMaximum is null)
            step = NiceNumber(span / ticks);
        var headroom = Math.Max(step * 0.45, span * 0.06);
        var adaptiveMaximum = Math.Ceiling((rawMaximum + headroom) / step) * step;
        // Configured maxima are the normal display ceiling, not a clipping boundary. Keep
        // familiar scales such as 18–26 V, 0–50 °C and 0–100 %, but expand above them when a
        // real sample exceeds the range so a 66 °C event can never disappear at the top edge.
        var maximum = fixedMaximum is not null && rawMaximum <= fixedMaximum.Value
            ? fixedMaximum.Value
            : adaptiveMaximum;
        if (maximum <= minimum) maximum = minimum + Math.Max(minimumSpan, 1);
        return new AxisScale(minimum, maximum, step);
    }

    private bool IsWarning(RealtimeSeriesDefinition definition, double value)
    {
        if (definition.NormalStateValue is double normal && Math.Abs(value - normal) > 0.0001) return true;
        if (!string.IsNullOrWhiteSpace(definition.CriticalSource))
            return definition.CriticalAbove is not null && value >= definition.CriticalAbove.Value ||
                   definition.CriticalBelow is not null && value <= definition.CriticalBelow.Value ||
                   definition.CriticalAbsoluteAbove is not null && Math.Abs(value) >= definition.CriticalAbsoluteAbove.Value;
        return UseLegacyWarningThresholds &&
               (WarningAbove is not null && value >= WarningAbove.Value ||
                WarningBelow is not null && value <= WarningBelow.Value ||
                WarningAbsoluteAbove is not null && Math.Abs(value) >= WarningAbsoluteAbove.Value);
    }

    private bool IsTemperatureSeries(RealtimeSeriesDefinition definition) =>
        string.Equals(definition.Unit, "°C", StringComparison.OrdinalIgnoreCase) ||
        definition.Unit is null && string.Equals(Unit, "°C", StringComparison.OrdinalIgnoreCase) ||
        definition.Key.Contains("temp", StringComparison.OrdinalIgnoreCase) ||
        definition.Label.Contains("°C", StringComparison.OrdinalIgnoreCase) ||
        definition.Label.Contains("темпера", StringComparison.OrdinalIgnoreCase);

    private string FormatNumeric(RealtimeSeriesDefinition definition, double value)
    {
        var effectiveUnit = definition.Unit ?? (definition.UseRightAxis ? RightUnit : Unit);
        return effectiveUnit.StartsWith("sat", StringComparison.OrdinalIgnoreCase)
            ? value.ToString("0", CultureInfo.InvariantCulture)
            : DisplayDecimalPlaces == 2 ? value.ToString("0.00", CultureInfo.InvariantCulture)
            : value.ToString("0.0", CultureInfo.InvariantCulture);
    }

    private MediaColor ValueColor(RealtimeSeriesDefinition definition, double value)
    {
        if (FixedSeriesColors) return definition.Color;
        if (definition.IsState)
        {
            var state = (int)Math.Round(value);
            if (definition.Key.Contains("rtk_status", StringComparison.OrdinalIgnoreCase))
                return state switch
                {
                    4 => MediaColor.FromRgb(69, 212, 157),
                    5 => MediaColor.FromRgb(255, 138, 61),
                    1 or 2 => MediaColor.FromRgb(255, 74, 91),
                    _ => MediaColor.FromRgb(130, 148, 170)
                };
            return state switch
            {
                2 => MediaColor.FromRgb(69, 212, 157),
                1 => MediaColor.FromRgb(255, 182, 72),
                3 => MediaColor.FromRgb(255, 74, 91),
                _ => MediaColor.FromRgb(130, 148, 170)
            };
        }
        if (IsTemperatureSeries(definition))
        {
            return value switch
            {
                >= 50 => MediaColor.FromRgb(255, 74, 91),
                >= 40 => MediaColor.FromRgb(255, 138, 61),
                >= 30 => MediaColor.FromRgb(255, 214, 92),
                _ => definition.Color
            };
        }
        if (IsSatelliteSeries(definition))
            return value < 10 ? MediaColor.FromRgb(224, 41, 61)
                : value <= 20 ? MediaColor.FromRgb(255, 138, 61)
                : MediaColor.FromRgb(22, 163, 111);
        if (IsSignedSeries(definition)) return SignedGradientColor(definition, value);
        return IsWarning(definition, value) ? MediaColor.FromRgb(255, 74, 91) : definition.Color;
    }

    private bool IsSatelliteSeries(RealtimeSeriesDefinition definition)
    {
        var unit = definition.Unit ?? (definition.UseRightAxis ? RightUnit : Unit);
        return unit.StartsWith("sat", StringComparison.OrdinalIgnoreCase) ||
               definition.Key.StartsWith("gnss_", StringComparison.OrdinalIgnoreCase);
    }

    private bool IsSignedSeries(RealtimeSeriesDefinition definition)
    {
        var unit = definition.Unit ?? (definition.UseRightAxis ? RightUnit : Unit);
        return unit.StartsWith("A", StringComparison.OrdinalIgnoreCase) ||
               unit.StartsWith("W", StringComparison.OrdinalIgnoreCase) ||
               unit.Contains("м/с", StringComparison.OrdinalIgnoreCase) ||
               unit.StartsWith("rpm", StringComparison.OrdinalIgnoreCase);
    }

    private MediaColor SignedGradientColor(RealtimeSeriesDefinition definition, double value)
    {
        if (Math.Abs(value) < 0.004) return MediaColor.FromRgb(130, 148, 170);
        var unit = definition.Unit ?? (definition.UseRightAxis ? RightUnit : Unit);
        var fullScale = unit.StartsWith("W", StringComparison.OrdinalIgnoreCase) ? 120d :
            unit.Contains("м/с", StringComparison.OrdinalIgnoreCase) ? 1.2d :
            unit.StartsWith("rpm", StringComparison.OrdinalIgnoreCase) ? 3000d : 5d;
        var amount = Math.Clamp(Math.Abs(value) / fullScale, 0, 1);
        var start = value > 0 ? MediaColor.FromRgb(184, 243, 217) : MediaColor.FromRgb(255, 193, 199);
        var end = value > 0 ? MediaColor.FromRgb(22, 163, 111) : MediaColor.FromRgb(224, 41, 61);
        byte Mix(byte left, byte right) => (byte)Math.Round(left + (right - left) * amount);
        return MediaColor.FromRgb(Mix(start.R, end.R), Mix(start.G, end.G), Mix(start.B, end.B));
    }

    private WpfPoint Map(Sample sample, RealtimeSeriesDefinition definition, AxisScale scale, Rect area)
    {
        var seconds = Math.Clamp((sample.Time - _viewStart).TotalSeconds, 0, _viewSeconds);
        return new WpfPoint(area.Left + seconds / _viewSeconds * area.Width,
            MapY(PlotValue(definition, sample.Value), scale, area));
    }

    private static double PlotValue(RealtimeSeriesDefinition definition, double value) =>
        definition.PlotAbsoluteValue ? Math.Abs(value) : value;

    private double MapY(double value, AxisScale scale) => MapY(value, scale, _plotArea);

    private static double MapY(double value, AxisScale scale, Rect area)
    {
        var normalized = Math.Clamp((value - scale.Minimum) /
            Math.Max(scale.Maximum - scale.Minimum, 0.000001), 0, 1);
        return area.Bottom - normalized * area.Height;
    }

    private void OnMouseMove(object sender, WpfMouseEventArgs args)
    {
        if (_plotArea.Width <= 0) return;
        var position = args.GetPosition(this);
        if (!_plotArea.Contains(position))
        {
            _hoverPosition = null;
            _hoverTime = null;
            InvalidateVisual();
            return;
        }
        var ratio = Math.Clamp((position.X - _plotArea.Left) / _plotArea.Width, 0, 1);
        _hoverPosition = position;
        _hoverTime = _viewStart + TimeSpan.FromSeconds(_viewSeconds * ratio);
        InvalidateVisual();
        SharedCursorChanged?.Invoke(this, CursorGroup, _hoverTime);
    }

    private void OnMouseWheel(object sender, WpfMouseWheelEventArgs args)
    {
        if (_dataEnd <= _dataStart || !_plotArea.Contains(args.GetPosition(this))) return;
        var pointer = args.GetPosition(this);
        var pointerRatio = Math.Clamp((pointer.X - _plotArea.Left) / _plotArea.Width, 0, 1);
        var anchorTime = _viewStart + TimeSpan.FromSeconds(_viewSeconds * pointerRatio);
        _zoom = Math.Clamp(_zoom * (args.Delta > 0 ? 1.45 : 1 / 1.45), 1, 200);
        _zoomCenter = Math.Clamp((anchorTime - _dataStart).TotalSeconds /
            Math.Max(1, (_dataEnd - _dataStart).TotalSeconds), 0, 1);
        BuildView();
        InvalidateVisual();
        SharedViewChanged?.Invoke(this, CursorGroup, _viewStart, _viewEnd);
        args.Handled = true;
    }

    private void OnSharedViewChanged(RealtimeChart source, string group, DateTimeOffset start, DateTimeOffset end)
    {
        if (ReferenceEquals(source, this) || !string.Equals(group, CursorGroup, StringComparison.Ordinal) ||
            _dataEnd <= _dataStart || end <= start) return;
        var total = Math.Max(1, (_dataEnd - _dataStart).TotalSeconds);
        var visible = Math.Clamp((end - start).TotalSeconds, 1, total);
        var center = start + TimeSpan.FromSeconds(visible / 2);
        _zoom = Math.Clamp(total / visible, 1, 200);
        _zoomCenter = Math.Clamp((center - _dataStart).TotalSeconds / total, 0, 1);
        InvalidateVisual();
    }

    private void OnSharedCursorChanged(RealtimeChart source, string group, DateTimeOffset? time)
    {
        if (ReferenceEquals(source, this) || !string.Equals(group, CursorGroup, StringComparison.Ordinal)) return;
        if (time is null || time < _viewStart || time > _viewEnd || _plotArea.Width <= 0)
        {
            _hoverPosition = null;
            _hoverTime = null;
        }
        else
        {
            var ratio = Math.Clamp((time.Value - _viewStart).TotalSeconds / Math.Max(_viewSeconds, 1), 0, 1);
            _hoverPosition = new WpfPoint(_plotArea.Left + ratio * _plotArea.Width, _plotArea.Top + _plotArea.Height / 2);
            _hoverTime = time;
        }
        InvalidateVisual();
    }

    private void DrawLabel(DrawingContext dc, string text, WpfPoint origin, MediaColor color)
    {
        var formatted = CreateText(text, 11, MediaColor.FromRgb(245, 248, 252));
        var rect = new Rect(origin.X - 4, origin.Y - 3, formatted.Width + 8, formatted.Height + 6);
        dc.DrawRoundedRectangle(new SolidColorBrush(MediaColor.FromArgb(238, 20, 36, 58)),
            new WpfPen(new SolidColorBrush(color), 1), rect, 5, 5);
        dc.DrawText(formatted, origin);
    }

    private void DrawText(DrawingContext dc, string text, double size, WpfPoint origin, MediaColor color) =>
        dc.DrawText(CreateText(text, size, color), origin);

    private FormattedText CreateText(string text, double size, MediaColor color) =>
        new(text, CultureInfo.CurrentCulture, WpfFlowDirection.LeftToRight, _typeface, size,
            new SolidColorBrush(color), VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private static double NiceNumber(double value)
    {
        if (!double.IsFinite(value) || value <= 0) return 1;
        var exponent = Math.Floor(Math.Log10(value));
        var fraction = value / Math.Pow(10, exponent);
        var niceFraction = fraction switch { <= 1 => 1, <= 2 => 2, <= 2.5 => 2.5, <= 5 => 5, _ => 10 };
        return niceFraction * Math.Pow(10, exponent);
    }

    private string FormatAxisValue(double value, double step)
    {
        if (DisplayDecimalPlaces == 2) return value.ToString("0.00", CultureInfo.InvariantCulture);
        var decimals = Math.Abs(step) switch { >= 10 => 0, >= 1 => 1, >= 0.1 => 2, _ => 3 };
        return value.ToString($"F{decimals}", CultureInfo.CurrentCulture);
    }
}

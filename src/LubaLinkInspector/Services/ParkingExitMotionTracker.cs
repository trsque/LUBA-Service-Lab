namespace LubaLinkInspector.Services;

/// <summary>
/// Integrates fresh robot-reported linear wheel speed during an OEM undock.
/// This is an estimate for diagnostics, not a navigation command or precise pose.
/// </summary>
public sealed class ParkingExitMotionTracker(DateTimeOffset commandAt)
{
    private DateTimeOffset? _lastAt;
    private double _lastSpeed;

    public double EstimatedMeters { get; private set; }
    public double PeakMetersPerSecond { get; private set; }
    public int Samples { get; private set; }

    public void Observe(DateTimeOffset? receivedAt, double? linearSpeed)
    {
        if (receivedAt is not { } at || at <= commandAt ||
            _lastAt is { } prior && at <= prior ||
            linearSpeed is not { } speed || !double.IsFinite(speed)) return;
        speed = Math.Abs(speed);
        if (_lastAt is { } previousAt)
        {
            var seconds = (at - previousAt).TotalSeconds;
            // Missing or delayed telemetry must not be extrapolated into travel.
            if (seconds is > 0 and <= 2)
                EstimatedMeters += Math.Min(_lastSpeed, speed) * seconds;
        }
        _lastAt = at;
        _lastSpeed = speed;
        PeakMetersPerSecond = Math.Max(PeakMetersPerSecond, speed);
        Samples++;
    }

    /// <summary>Estimate only the powered part of a bounded wheel pulse.</summary>
    public void ObservePulse(DateTimeOffset? receivedAt, double? linearSpeed, TimeSpan pulseDuration)
    {
        if (receivedAt is not { } at || at <= commandAt ||
            _lastAt is { } prior && at <= prior ||
            linearSpeed is not { } rawSpeed || !double.IsFinite(rawSpeed) ||
            pulseDuration <= TimeSpan.Zero) return;
        var speed = Math.Abs(rawSpeed);
        // A single velocity sample cannot describe acceleration or wheel slip.
        // Use a conservative powered-window estimate; do not count stopped gaps.
        EstimatedMeters += speed * Math.Min(pulseDuration.TotalSeconds, 0.3) * 0.75;
        PeakMetersPerSecond = Math.Max(PeakMetersPerSecond, speed);
        _lastAt = at;
        _lastSpeed = speed;
        Samples++;
    }
}

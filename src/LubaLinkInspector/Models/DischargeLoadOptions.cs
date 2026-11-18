namespace LubaLinkInspector.Models;

public sealed record DischargeLoadOptions(
    bool Wheels,
    bool CuttingMotors,
    bool LiftMechanism,
    double WheelSpeed,
    TimeSpan? MaximumDuration = null,
    double? MinimumSocPercent = null);

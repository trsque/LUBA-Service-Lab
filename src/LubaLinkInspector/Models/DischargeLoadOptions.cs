namespace LubaLinkInspector.Models;

public sealed record DischargeLoadOptions(
    bool Wheels,
    bool CuttingMotors,
    bool LiftMechanism,
    double WheelSpeed);

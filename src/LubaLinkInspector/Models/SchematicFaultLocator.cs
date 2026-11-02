namespace LubaLinkInspector.Models;

/// <summary>
/// Conservative localisation of *active* manufacturer error codes to an exact
/// part of the service drawing. It is NOT a diagnosis, and a general/system
/// warning must never be presented as an individual component failure.
/// Only explicit component-specific catalog entries are mapped.
/// </summary>
public static class SchematicFaultLocator
{
    public static string? NodeForCode(int code) => Math.Abs((long)code) switch
    {
        111 => "wheel:lf",
        131 => "wheel:lb",
        313 or 314 or 315 or 316 or 318 => "cutter:l",
        323 or 325 or 326 or 328 => "cutter:r",
        2705 or 2706 or 2707 or 2708 or 2709 or 2713 or 2714 or 2715 or 2716 => "bms",
        2711 or 2741 or 2742 or 2747 or 2748 => "lift",
        // 1028 = generic wheel-motor, 1202 = generic blocked cutting disc,
        // and 1005/1006 = low-charge conditions. NONE proves which
        // specific actuator or hardware module has failed.
        _ => null
    };
}

namespace LubaLinkInspector.Models;

public sealed class WarrantyRecord
{
    public string RobotName { get; set; } = "LUBA";
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;
}

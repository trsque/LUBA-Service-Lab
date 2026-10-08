namespace LubaLinkInspector.Models;

public sealed record AiWorkflowProgress(
    double Percent,
    string Stage,
    string Detail,
    bool IsIndeterminate = false)
{
    public double ClampedPercent => Math.Clamp(Percent, 0, 100);
}

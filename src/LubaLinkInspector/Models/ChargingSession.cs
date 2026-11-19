using System.Globalization;
using System.Text.Json.Serialization;

namespace LubaLinkInspector.Models;

public sealed record ChargingSample(
    DateTimeOffset Time,
    double Voltage,
    double Current,
    double StateOfCharge,
    string Phase,
    double? BatteryTemperature = null,
    double? StationTemperature = null,
    double? RawCurrent = null,
    double? BqTemperature = null,
    double? MosTemperature = null,
    double? StateOfHealth = null,
    int? CycleCount = null,
    string? StateOfHealthSource = null,
    double? DesignCapacityMah = null,
    double? MeasuredRemainingCapacityMah = null)
{
    public string LocalTimeText => Time.ToLocalTime().ToString("HH:mm:ss");
}

public sealed record ChargingInterruption(
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    double StateOfCharge,
    double? BatteryTemperature,
    double? StationTemperature)
{
    [JsonIgnore] public TimeSpan Duration => (EndedAt ?? DateTimeOffset.Now) - StartedAt;
}

public sealed class ChargingSessionRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string RobotName { get; set; } = "LUBA";
    public string RobotKey { get; set; } = string.Empty;
    public string ProductName { get; set; } = "Unknown product";
    public string HardwareProfile { get; set; } = "UNKNOWN";
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public string EndReason { get; set; } = "Идёт зарядка";
    public List<ChargingSample> Samples { get; set; } = [];
    public double NominalCapacityAh { get; set; } = 9.6;
    public double NominalEnergyWh { get; set; } = 207.36;

    [JsonIgnore]
    public bool IsActive => EndedAt is null;

    [JsonIgnore]
    public bool IsInterrupted => IsActive && Samples.Count > 0 && Samples[^1].Current <= 0.05 &&
                                 Samples.Any(sample => sample.Current > 0.10);

    [JsonIgnore]
    public string StartedText => StartedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");

    [JsonIgnore]
    public string EndedText => EndedAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "Идёт сейчас";

    [JsonIgnore]
    public string DurationText
    {
        get
        {
            var end = EndedAt ?? DateTimeOffset.Now;
            var duration = end - StartedAt;
            return DurationTextFormatter.Format(duration);
        }
    }

    [JsonIgnore]
    public string SocRangeText => Samples.Count == 0
        ? "—"
        : $"{Samples[0].StateOfCharge:0.0}% → {Samples[^1].StateOfCharge:0.0}%";

    [JsonIgnore]
    public string CurrentRangeText => Samples.Count == 0
        ? "—"
        : $"{Samples.Min(sample => sample.Current):0.0}…{Samples.Max(sample => sample.Current):0.0} A";

    [JsonIgnore]
    public int SampleCount => Samples.Count;

    [JsonIgnore]
    public string StartSocText => Samples.Count == 0 ? "—" : $"{Samples[0].StateOfCharge:0.0}%";

    [JsonIgnore]
    public string CurrentSocText => Samples.Count == 0 ? "—" : $"{Samples[^1].StateOfCharge:0.0}%";

    [JsonIgnore]
    public string FinalSocText => IsActive ? "—" : CurrentSocText;

    [JsonIgnore]
    public string AverageCurrentText => Samples.Count == 0 ? "—" : $"{TimeWeightedAverage(sample => Math.Max(0, sample.Current)):0.0} A";

    [JsonIgnore]
    public string MaximumCurrentText => Samples.Count == 0 ? "—" : $"{Samples.Max(sample => Math.Max(0, sample.Current)):0.0} A";

    [JsonIgnore]
    public string AverageVoltageText => Samples.Count == 0 ? "—" : $"{TimeWeightedAverage(sample => sample.Voltage):0.0} V";

    [JsonIgnore]
    public string MinimumVoltageText => Samples.Count == 0 ? "—" : $"{Samples.Min(sample => sample.Voltage):0.0} V";

    [JsonIgnore]
    public string CurrentPowerText => Samples.Count == 0 ? "—" :
        $"{Math.Max(0, Samples[^1].Current) * Samples[^1].Voltage:0.0} W";

    [JsonIgnore]
    public string EstimatedRemainingText
    {
        get
        {
            if (Samples.Count < 2 || Samples[^1].StateOfCharge >= 99.5) return "—";
            var hours = (Samples[^1].Time - Samples[0].Time).TotalHours;
            var gain = Samples[^1].StateOfCharge - Samples[0].StateOfCharge;
            if (hours <= 0 || gain <= 0.2) return "—";
            var minutes = (100 - Samples[^1].StateOfCharge) / (gain / hours) * 60;
            return minutes >= 60 ? $"{minutes / 60:0.0} ч" : $"{minutes:0} мин";
        }
    }

    [JsonIgnore]
    public string EstimatedEndTimeText
    {
        get
        {
            if (!TryGetChargeRate(out var percentPerHour) || Samples[^1].StateOfCharge >= 99.5) return "—";
            var remainingHours = (100 - Samples[^1].StateOfCharge) / percentPerHour;
            if (!double.IsFinite(remainingHours) || remainingHours < 0 || remainingHours > 168) return "—";
            return Samples[^1].Time.AddHours(remainingHours).ToLocalTime().ToString("HH:mm:ss");
        }
    }

    [JsonIgnore]
    public double EnergyWh => Integrate((sample) => Math.Max(0, sample.Current) * sample.Voltage);

    [JsonIgnore]
    public double CapacityAh => Integrate((sample) => Math.Max(0, sample.Current));

    [JsonIgnore]
    public string EnergyText => Samples.Count < 2 ? "—" : $"{EnergyWh:0.0} Wh";

    [JsonIgnore]
    public string CapacityText => Samples.Count < 2 ? "—" : $"{CapacityAh:0.0} Ah";

    [JsonIgnore]
    public string EstimatedFullCapacityText
    {
        get
        {
            if (Samples.Count < 2) return "—";
            return EstimatedCapacityAh is { } value ? $"{value:0.0} Ah" : "—";
        }
    }

    [JsonIgnore] public double? EstimatedCapacityAh => EstimateFullCapacity();
    [JsonIgnore] public double? EstimatedEnergyWh => EstimatedCapacityAh is { } capacity && NominalCapacityAh > 0
        ? capacity * (NominalEnergyWh / NominalCapacityAh)
        : null;
    [JsonIgnore] public double CapacityEstimateConfidence => CalculateEstimateConfidence();
    [JsonIgnore] public string CapacityEstimateConfidenceText => $"Достоверность {CapacityEstimateConfidence:0.0}%";
    [JsonIgnore] public string EstimatedEnergyText => EstimatedEnergyWh is { } value ? $"{value:0.0} Wh" : "—";
    [JsonIgnore] public string CapacityComparisonText => EstimatedCapacityAh is not { } value || NominalCapacityAh <= 0
        ? "—"
        : $"{value / NominalCapacityAh * 100:0.0}% от номинала";
    [JsonIgnore] public string EnergyComparisonText => EstimatedEnergyWh is not { } value || NominalEnergyWh <= 0
        ? "—"
        : $"{value / NominalEnergyWh * 100:0.0}% от номинала";
    [JsonIgnore] public string StateOfHealthText
    {
        get
        {
            var sample = Samples.LastOrDefault(item => item.StateOfHealth is not null);
            return sample?.StateOfHealth is { } soh
                ? $"{soh:0.0}%{(sample.StateOfHealthSource == "cycle_estimate" ? " (оценка)" : "")}" : "—";
        }
    }
    [JsonIgnore] public string CycleCountText => Samples.LastOrDefault(sample => sample.CycleCount is not null)?.CycleCount is { } cycles
        ? cycles.ToString(CultureInfo.InvariantCulture)
        : "—";

    [JsonIgnore]
    public string AveragePowerText => Samples.Count == 0 ? "—" :
        $"{TimeWeightedAverage(sample => Math.Max(0, sample.Current) * sample.Voltage):0.0} W";

    [JsonIgnore]
    public string InterruptionsText
    {
        get => Interruptions.Count.ToString(CultureInfo.InvariantCulture);
    }

    [JsonIgnore]
    public IReadOnlyList<ChargingInterruption> Interruptions
    {
        get
        {
            var result = new List<ChargingInterruption>();
            if (Samples.Count < 2) return result;
            var startedIndex = -1;
            for (var index = 1; index < Samples.Count; index++)
            {
                if (startedIndex < 0 && Samples[index - 1].Current > 0.10 && Samples[index].Current <= 0.05)
                {
                    startedIndex = index;
                    continue;
                }
                if (startedIndex < 0 || Samples[index].Current <= 0.10) continue;
                result.Add(CreateInterruption(startedIndex, Samples[index].Time));
                startedIndex = -1;
            }
            if (startedIndex >= 0) result.Add(CreateInterruption(startedIndex, null));
            return result;
        }
    }

    [JsonIgnore]
    public string ChargeRateAhText
    {
        get
        {
            if (Samples.Count < 2) return "—";
            var hours = (Samples[^1].Time - Samples[0].Time).TotalHours;
            return hours <= 0 ? "—" : $"{CapacityAh / hours:0.0} Ah/ч";
        }
    }

    [JsonIgnore]
    public string ChargeRateText
    {
        get
        {
            return TryGetChargeRate(out var percentPerHour) ? $"{percentPerHour:0.0} %/ч" : "—";
        }
    }

    [JsonIgnore]
    public string TemperatureRangeText
    {
        get
        {
            var values = Samples.SelectMany(sample => new[]
                { sample.BatteryTemperature, sample.BqTemperature, sample.MosTemperature, sample.StationTemperature })
                .Where(value => value is not null).Select(value => value!.Value).ToArray();
            return values.Length == 0 ? "нет данных" : $"{values.Min():0.0}…{values.Max():0.0} °C";
        }
    }

    private double Integrate(Func<ChargingSample, double> selector)
    {
        if (Samples.Count < 2) return 0;
        double total = 0;
        for (var index = 1; index < Samples.Count; index++)
        {
            var hours = Math.Max(0, (Samples[index].Time - Samples[index - 1].Time).TotalHours);
            if (hours > 5d / 60d) continue;
            total += (selector(Samples[index - 1]) + selector(Samples[index])) / 2 * hours;
        }
        return total;
    }

    private double TimeWeightedAverage(Func<ChargingSample, double> selector)
    {
        if (Samples.Count == 0) return 0;
        if (Samples.Count == 1) return selector(Samples[0]);
        var hours = Math.Max(0, (Samples[^1].Time - Samples[0].Time).TotalHours);
        return hours <= 0 ? selector(Samples[^1]) : Integrate(selector) / hours;
    }

    private double? EstimateFullCapacity()
    {
        if (Samples.Count < 4) return null;
        var points = new List<(double Soc, double Ah)>();
        double cumulativeAh = 0;
        points.Add((Math.Clamp(Samples[0].StateOfCharge, 0, 100), 0));
        for (var index = 1; index < Samples.Count; index++)
        {
            var previous = Samples[index - 1];
            var current = Samples[index];
            var socGain = current.StateOfCharge - previous.StateOfCharge;
            var hours = (current.Time - previous.Time).TotalHours;
            if (hours <= 0 || hours > 5d / 60d || socGain < -0.2) continue;
            var a = Math.Max(0, previous.Current);
            var b = Math.Max(0, current.Current);
            if (a > 30 || b > 30) continue;
            cumulativeAh += (a + b) / 2 * hours;
            if (socGain >= 0) points.Add((Math.Clamp(current.StateOfCharge, 0, 100), cumulativeAh));
        }
        var bins = points.Where(point => point.Soc <= 95)
            .GroupBy(point => (int)Math.Floor(point.Soc))
            .Select(group => (Soc: group.Average(item => item.Soc), Ah: Median(group.Select(item => item.Ah))))
            .OrderBy(point => point.Soc).ToArray();
        if (bins.Length < 3 || bins[^1].Soc - bins[0].Soc < 10) return null;
        var slopes = new List<double>();
        for (var left = 0; left < bins.Length; left++)
        for (var right = left + 1; right < bins.Length; right++)
        {
            var deltaSoc = bins[right].Soc - bins[left].Soc;
            if (deltaSoc < 3) continue;
            var slope = (bins[right].Ah - bins[left].Ah) / deltaSoc;
            if (slope is > 0 and < 1 && double.IsFinite(slope)) slopes.Add(slope);
        }
        return slopes.Count == 0 ? null : Median(slopes) * 100;
    }

    private double CalculateEstimateConfidence()
    {
        if (Samples.Count < 4) return 0;
        var coverage = Math.Max(0, Math.Min(95, Samples.Max(s => s.StateOfCharge)) - Samples.Min(s => s.StateOfCharge));
        if (coverage < 10 || EstimatedCapacityAh is null) return 0;
        var valid = 0;
        var monotonic = 0;
        for (var i = 1; i < Samples.Count; i++)
        {
            var gap = (Samples[i].Time - Samples[i - 1].Time).TotalMinutes;
            if (gap is > 0 and <= 5) valid++;
            if (Samples[i].StateOfCharge + 0.2 >= Samples[i - 1].StateOfCharge) monotonic++;
        }
        var continuity = (double)valid / Math.Max(1, Samples.Count - 1);
        var monotonicity = (double)monotonic / Math.Max(1, Samples.Count - 1);
        var durationScore = Math.Clamp((Samples[^1].Time - Samples[0].Time).TotalMinutes / 60d, 0, 1);
        return Math.Clamp(coverage / 60d * 55 + continuity * 20 + monotonicity * 15 + durationScore * 10, 0, 100);
    }

    private static double Median(IEnumerable<double> source)
    {
        var values = source.OrderBy(value => value).ToArray();
        if (values.Length == 0) return 0;
        var middle = values.Length / 2;
        return values.Length % 2 == 0 ? (values[middle - 1] + values[middle]) / 2 : values[middle];
    }

    private bool TryGetChargeRate(out double percentPerHour)
    {
        percentPerHour = 0;
        if (Samples.Count < 2) return false;
        var hours = (Samples[^1].Time - Samples[0].Time).TotalHours;
        var gain = Samples[^1].StateOfCharge - Samples[0].StateOfCharge;
        if (hours <= 0 || gain <= 0.2) return false;
        percentPerHour = gain / hours;
        return double.IsFinite(percentPerHour) && percentPerHour > 0;
    }

    private ChargingInterruption CreateInterruption(int startIndex, DateTimeOffset? endedAt)
    {
        var endIndex = endedAt is null
            ? Samples.Count - 1
            : Math.Max(startIndex, Samples.FindIndex(startIndex, sample => sample.Time >= endedAt.Value));
        if (endIndex < startIndex) endIndex = Samples.Count - 1;
        var interval = Samples.Skip(startIndex).Take(endIndex - startIndex + 1).ToArray();
        return new ChargingInterruption(
            Samples[startIndex].Time,
            endedAt,
            Samples[startIndex].StateOfCharge,
            interval.Where(sample => sample.BatteryTemperature is not null)
                .Select(sample => sample.BatteryTemperature!.Value).DefaultIfEmpty(double.NaN)
                .Max() is var battery && !double.IsNaN(battery) ? battery : null,
            interval.Where(sample => sample.StationTemperature is not null)
                .Select(sample => sample.StationTemperature!.Value).DefaultIfEmpty(double.NaN)
                .Max() is var station && !double.IsNaN(station) ? station : null);
    }
}

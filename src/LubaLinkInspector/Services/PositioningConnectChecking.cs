namespace LubaLinkInspector.Services;

/// <summary>
/// Safe, protocol-aware projection of positioning telemetry to the workshop
/// Connect Checking panel. No private firmware byte is guessed as Good/Weak.
/// </summary>
public sealed class PositioningConnectSample
{
    public int? RtkStatus { get; init; }
    public int? InsStatus { get; init; }
    public int? VioQuality { get; init; }
    public int? BrightnessRaw { get; init; }
    public int? R { get; init; }
    public int? Bl1 { get; init; }
    public int? Bl2 { get; init; }
    public int? Cl1 { get; init; }
    public int? Cl2 { get; init; }
    public int? CorrectionAge { get; init; }
    public int? RSignalRaw { get; init; }
    public int? BSignalRaw { get; init; }
    public int? RtkModeRaw { get; init; }
    public int? RtkConnectionRaw { get; init; }
    public string? LoRaNumber { get; init; }
    public string? LoRaLinkRaw { get; init; }
    public string? RoverQualityRaw { get; init; }
    public string? BaseQualityRaw { get; init; }
    public bool IsFresh { get; init; }
}
public sealed record PositioningCheckResult(string Value, string Brush, string Detail = "");
public sealed class PositioningConnectAssessment
{
    public PositioningCheckResult Fusion { get; init; } = Unknown();
    public PositioningCheckResult Rtk { get; init; } = Unknown();
    public PositioningCheckResult Satellites { get; init; } = Unknown();
    public PositioningCheckResult SignalQuality { get; init; } = Unknown();
    public PositioningCheckResult RtkMode { get; init; } = Unknown();
    public PositioningCheckResult ReferenceStation { get; init; } = Unknown();
    public PositioningCheckResult LoRa { get; init; } = Unknown();
    public PositioningCheckResult Vision { get; init; } = Unknown();
    public PositioningCheckResult Brightness { get; init; } = Unknown();
    public string ScopeNote { get; init; } = "";
    private static PositioningCheckResult Unknown() => new("НЕТ ДАННЫХ", "MutedBrush");
}

public static class PositioningConnectChecking
{
    private const string Normal = "AccentBrush";
    private const string Warning = "WarnBrush";
    private const string Bad = "ErrorBrush";
    private const string Missing = "MutedBrush";

    public static PositioningConnectAssessment Evaluate(PositioningConnectSample sample)
    {
        // Regular position samples age out after 3s. Do not display last-known
        // values as a present connection if new messages no longer arrive.
        if (!sample.IsFresh)
            return new PositioningConnectAssessment
            {
                ScopeNote = "НЕТ СВЕЖЕЙ ТЕЛЕМЕТРИИ · ожидание отчёта позиционирования"
            };

        static string Count(int? count) => count is >= 0 and <= 120 ? count.Value.ToString() : "—";
        static PositioningCheckResult Row(string text, string brush, string info = "") =>
            new(text, brush, info);
        static string Raw(int? value) => value is null ? "нет данных" : $"код {value} · RAW";
        var rtk = sample.RtkStatus switch
        {
            4 => Row("FIX", Normal, "Подтверждённое фиксированное RTK-решение"),
            5 => Row("FLOAT", Warning, "Плавающее RTK-решение, качество хуже FIX"),
            null => Row("НЕТ ДАННЫХ", Missing),
            0 or 1 or 2 or 3 => Row($"НЕТ FIX · состояние {sample.RtkStatus}", Warning),
            _ => Row($"СОСТОЯНИЕ {sample.RtkStatus}", Missing, "Неизвестный код решения")
        };
        var vision = sample.VioQuality switch
        {
            2 => Row("GOOD", Normal, "VIO сообщает нормальное качество"),
            1 => Row("ИНИЦИАЛИЗАЦИЯ", Warning),
            3 => Row("СЛАБЫЙ СИГНАЛ", Warning),
            0 => Row("НЕТ СИГНАЛА", Bad),
            null => Row("НЕТ ДАННЫХ", Missing),
            _ => Row($"СОСТОЯНИЕ {sample.VioQuality}", Missing)
        };
        var fusion = sample.RtkStatus switch
        {
            4 when sample.VioQuality == 2 && sample.InsStatus == 2 =>
                Row("GOOD · RTK FIX + VIO + INS", Normal,
                    "Все три доступных состояния согласованы; это оценка приложения, не заводской статус Fusion"),
            4 when sample.VioQuality == 2 =>
                Row("RTK FIX · VIO GOOD · INS не подтверждён", Warning),
            4 => Row("RTK FIX · Fusion не подтверждён", Warning),
            5 => Row("FLOAT · стабильность ограничена", Warning),
            null when sample.VioQuality is null && sample.InsStatus is null =>
                Row("НЕТ ДАННЫХ", Missing),
            _ => Row("ТРЕБУЕТ ПРОВЕРКИ", Warning,
                "Недостаточно подтверждённых данных для общей оценки позиционирования")
        };
        var satellite = Row(
            $"R:{Count(sample.R)}  BL1:{Count(sample.Bl1)}  BL2:{Count(sample.Bl2)}" +
            $"\nCL1:{Count(sample.Cl1)}  CL2:{Count(sample.Cl2)}",
            new[] { sample.R, sample.Bl1, sample.Bl2, sample.Cl1, sample.Cl2 }
                .Any(x => x is >= 0 and <= 120) ? Normal : Missing,
            "Это фактические счётчики спутников, зелёный означает доступность данных, не гарантию качества GNSS");

        var qualityR = sample.RoverQualityRaw is { Length: > 0 }
            ? $"R RAW {sample.RoverQualityRaw}" : $"R {Raw(sample.RSignalRaw)}";
        var qualityB = sample.BaseQualityRaw is { Length: > 0 }
            ? $"B RAW {sample.BaseQualityRaw}" : $"B {Raw(sample.BSignalRaw)}";
        var qualityAvailable = sample.RSignalRaw is not null || sample.BSignalRaw is not null ||
            !string.IsNullOrWhiteSpace(sample.RoverQualityRaw) || !string.IsNullOrWhiteSpace(sample.BaseQualityRaw);
        var quality = qualityAvailable
            ? Row($"{qualityR} · {qualityB}", Missing,
                "Классы Weak/Good по R/B ещё не подтверждены для этой прошивки; значения RAW не раскрашиваются")
            : Row("R: НЕТ ДАННЫХ · B: НЕТ ДАННЫХ", Missing);

        var mode = sample.RtkModeRaw is { } m
            ? Row($"КОД РЕЖИМА {m} · RAW", Missing,
                "Код RTK Mode получен, но соответствие названию Antenna Over Datalink пока не верифицировано")
            : Row("НЕТ ДАННЫХ", Missing);

        var refLink = sample.RtkStatus is 4 or 5 && sample.CorrectionAge is >= 0 and <= 10
            ? Row($"ПОПРАВКИ ПОСТУПАЮТ · age {sample.CorrectionAge}", Normal,
                "Свежие коррекции подтверждают RTK-канал, но не аппаратное состояние самой базы")
            : sample.CorrectionAge is { } age
                ? Row($"АКТУАЛЬНОСТЬ НЕ ПОДТВЕРЖДЕНА · age {age}", Warning,
                    "Потеря подтверждённых коррекций не равна доказанному разрыву LoRa")
                : Row("НЕТ ПОДТВЕРЖДЕНИЯ", Missing,
                    "Нет возраста коррекций; сырые коды соединения не интерпретируются");

        var loraText = string.IsNullOrWhiteSpace(sample.LoRaNumber)
            ? "LoRa ID: —" : $"LoRa ID: {sample.LoRaNumber}";
        loraText += string.IsNullOrWhiteSpace(sample.LoRaLinkRaw)
            ? " · соединение: НЕТ ДАННЫХ"
            : $" · статус: RAW {sample.LoRaLinkRaw}";
        var lora = Row(loraText, Missing,
            "LoRa ID и сырой код соединения не являются подтверждением устойчивого радиообмена");

        var bright = sample.BrightnessRaw is { } brightRaw
            ? Row($"RAW {brightRaw}", Missing,
                "Значение яркости получено от VIO; пороги для Good/Weak пока не верифицированы")
            : Row("НЕТ ДАННЫХ", Missing);

        return new PositioningConnectAssessment
        {
            Fusion = fusion, Rtk = rtk, Satellites = satellite,
            SignalQuality = quality, RtkMode = mode,
            ReferenceStation = refLink, LoRa = lora,
            Vision = vision, Brightness = bright,
            ScopeNote = "RTK / GNSS / LoRa / Vision · только позиционирование · live данные, без Wi-Fi и Bluetooth"
        };
    }
}

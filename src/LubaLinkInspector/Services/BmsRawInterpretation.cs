using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace LubaLinkInspector.Services;

/// <summary>
/// Diagnostic-only, empirical interpretations of PDT_INFO 53 BMS strings.
/// NEVER used for motion, charging, protection, state changes or control decisions.
/// Confidence categories distinguish protocol facts from observed correlations.
/// </summary>
public static class BmsRawInterpretation
{
    public static string Describe(
        IReadOnlyDictionary<string, string> raw,
        IReadOnlyDictionary<string, double> numeric,
        string? bmsProfile)
    {
        var text = new StringBuilder();
        text.AppendLine("РАСШИФРОВКА RAW · наблюдение, не управление BMS");
        text.AppendLine("ПОДТВЕРЖДЕНО = точный формат/арифметика · КОРРЕЛЯЦИЯ = наблюдалось в логах · ГИПОТЕЗА = требует проверки.");
        var isBw6s4p = bmsProfile?.Contains("6S4P", StringComparison.OrdinalIgnoreCase) == true;

        var current = Num(numeric, "current", "bat_current");
        var voltage = Num(numeric, "voltage", "bat_voltage");
        var level = Num(numeric, "level", "bat_level");
        var status = Integer(raw, "status_info");
        var bmsFlags = Integer(raw, "bms_flags");
        var bsFlags = Integer(raw, "bms_bs_flags");
        var controller = Integer(raw, "bms_cntl");
        AppendBits("status_info", status);
        AppendBits("bms_flags", bmsFlags);
        AppendBits("bms_bs_flags", bsFlags);
        AppendBits("bms_cntl", controller);

        if (status is { } value && isBw6s4p)
        {
            var description = value switch
            {
                6146 => "ранее наблюдался при положительном зарядном токе (состояние CHARGING-кандидат)",
                4097 => "ранее наблюдался при токе ≈ 0 во время паузы зарядки",
                6148 => "ранее наблюдался после отстыковки при отрицательном токе",
                _ => "для этого кода пока нет подтверждённой временной корреляции"
            };
            text.AppendLine("КОРРЕЛЯЦИЯ · status_info: " + description + ". Это НЕ заводской enum ошибок.");
        }

        var chargeState = Integer(raw, "charge_state", "bat_charge_state");
        if (chargeState is { } cs)
        {
            var condition = current is > 0.35 ? "сейчас измеряется положительный ток" :
                current is < -0.35 ? "сейчас измеряется отрицательный ток" :
                current is >= -0.08 and <= 0.08 ? "сейчас измеряется ток около нуля" :
                "знак/величина тока не подтверждены";
            text.AppendLine($"НАБЛЮДЕНИЕ · charge_state={cs}; {condition}. Числовой код ещё не расшифрован.");
        }

        var afeV = Num(raw, "afe_voltage", "AFE_Volt", "afe_volt");
        if (afeV is { } aV && voltage is { } packV)
        {
            var difference = Math.Abs(aV - packV);
            text.AppendLine($"КОРРЕЛЯЦИЯ · AFE Voltage {aV:0.00} RAW ↔ пакет {packV:0.00} В; Δ={difference:0.00}. " +
                            "Сравнение не устанавливает заводской формат.");
        }

        var afeI = Num(raw, "afe_current", "AFE_Cur", "afe_cur");
        if (afeI is { } aI && current is { } mainI)
        {
            var candidate = aI / 10d;
            var error = Math.Abs(candidate - mainI);
            var plausible = Math.Abs(mainI) >= 0.5 && error <= Math.Max(0.15, Math.Abs(mainI) * 0.07);
            text.AppendLine($"ГИПОТЕЗА · AFE Current ×0.1: {aI:0.00} RAW → {candidate:+0.00;-0.00;0.00} А, " +
                            $"основной ток {mainI:+0.00;-0.00;0.00} А, Δ={error:0.00} А" +
                            (plausible ? " (согласуется в текущей выборке)." : " (совпадение не подтверждено этой выборкой)."));
        }

        var plug = Integer(raw, "charge_plug_flag");
        if (plug is 0 && current is > 0.35)
            text.AppendLine("КОРРЕЛЯЦИЯ · charge_plug_flag=0 при положительном зарядном токе. " +
                            "0 нельзя трактовать как доказанное отсутствие зарядного контакта.");

        var chargeVolts = Num(raw, "charge_voltage");
        if (chargeVolts is 0 && voltage is > 10 && current is > 0.35)
            text.AppendLine("КОРРЕЛЯЦИЯ · charge_voltage=0 при фактической зарядке. " +
                            "Это поле не подтверждено как измерение напряжения контактов станции.");

        var rawMaxCharge = Num(raw, "maxChargeCurrent");
        var rawMaxDischarge = Num(raw, "maxDisChargeCurrent");
        if (rawMaxCharge is not null || rawMaxDischarge is not null)
        {
            text.AppendLine($"НЕ РАСШИФРОВАНО · maxChargeCurrent={Format(rawMaxCharge)}, " +
                            $"maxDisChargeCurrent={Format(rawMaxDischarge)} RAW. Без масштаба и семантики это НЕ рабочие лимиты в А.");
            if (rawMaxCharge is { } mc && current is { } c && c > mc + 0.5)
                text.AppendLine("НАБЛЮДЕНИЕ · реальный зарядный ток выше числового RAW maxChargeCurrent. " +
                                "Следовательно, отображаемый RAW нельзя непосредственно сравнивать с током в А.");
        }

        var capacity = Num(raw, "capacity", "remain_cap");
        var design = Num(raw, "design_cap", "design_capacity");
        if (capacity is > 0 && design is > 0)
        {
            text.AppendLine($"НАБЛЮДЕНИЕ · capacity={Format(capacity)} и design_cap={Format(design)} RAW; " +
                            $"их отношение {capacity.Value / design.Value * 100:0.0}% НЕ является SOH." +
                            (level is { } soc ? $" BMS SOC={soc:0.0}%." : ""));
        }
        var dischargeTime = Integer(raw, "discharge_time");
        if (dischargeTime is { } t)
        {
            if (t == 65535)
                text.AppendLine("ГИПОТЕЗА · discharge_time=65535 (0xFFFF): специальное значение «нет прогноза».");
            else if (current is < -0.3 && capacity is > 0)
            {
                var minutes = capacity.Value / (Math.Abs(current.Value) * 1000) * 60;
                text.AppendLine($"ГИПОТЕЗА · discharge_time={t}: вероятно минуты до разряда; " +
                                $"простая оценка capacity/|I|={minutes:0} мин. " +
                                "Коэффициент ёмкости и модель фильтрации требуют проверки.");
            }
            else text.AppendLine($"НАБЛЮДЕНИЕ · discharge_time={t} RAW; время прогнозируется только после проверки на разряде.");
        }
        if (Integer(raw, "need_charge_time") is 65535)
            text.AppendLine("ГИПОТЕЗА · need_charge_time=65535 (0xFFFF) — неактуальный/недоступный прогноз.");

        if (Integer(raw, "protect_info") is 0 && Integer(raw, "self_check") is 0)
            text.AppendLine("ПОДТВЕРЖДЕНО · protect_info=0, self_check=0 (сырые слова равны нулю). " +
                            "Полная карта защит производителя не известна.");
        if (!raw.ContainsKey("CFET") && !raw.ContainsKey("cfet"))
            text.AppendLine("НЕТ ДАННЫХ · CFET/DFET не переданы. Прочерк НЕ означает выключенный FET.");
        text.AppendLine("НИ ОДИН из выводов выше не отменяет штатные защиты или аварийную остановку.");
        return text.ToString().TrimEnd();

        void AppendBits(string name, long? bits)
        {
            if (bits is not { } n || n is < 0 or > 0xFFFFFFFF) return;
            var active = Enumerable.Range(0, 32).Where(i => (n & (1L << i)) != 0).ToArray();
            text.AppendLine($"ПОДТВЕРЖДЕНО · {name}={n} (0x{n:X4}); биты: " +
                            (active.Length == 0 ? "нет установленных" : string.Join(", ", active)) +
                            ". Назначение битов НЕ подтверждено.");
        }
    }

    private static string Format(double? n) => n?.ToString("0.###", CultureInfo.InvariantCulture) ?? "—";
    private static double? Num(IReadOnlyDictionary<string, double> data, params string[] keys)
    {
        foreach (var key in keys)
            if (data.TryGetValue(key, out var value) && double.IsFinite(value)) return value;
        return null;
    }
    private static double? Num(IReadOnlyDictionary<string, string> data, params string[] keys)
    {
        foreach (var key in keys)
            if (data.TryGetValue(key, out var value) &&
                double.TryParse(value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) &&
                double.IsFinite(n)) return n;
        return null;
    }
    private static long? Integer(IReadOnlyDictionary<string, string> data, params string[] keys)
    {
        var n = Num(data, keys);
        return n is >= 0 and <= 0xFFFFFFFF && n == Math.Truncate(n.Value) ? (long)n.Value : null;
    }
}

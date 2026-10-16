using System.Globalization;
using System.Windows.Controls;
using System.Windows.Media;
using LubaLinkInspector.Models;
using LubaLinkInspector.Services;

namespace LubaLinkInspector;

public partial class NodesWindow
{
    private readonly PositioningStabilityHistory _rtkStability = new();
    private DateTimeOffset _lastRtkStabilitySample = DateTimeOffset.MinValue;

    private void ResetRtkStability()
    {
        _rtkStability.Reset();
        _lastRtkStabilitySample = DateTimeOffset.MinValue;
        RenderRtkStability();
    }

    private void MarkRtkStabilityStale(DateTimeOffset now)
    {
        _rtkStability.MarkTelemetryStale(now);
        RenderRtkStability();
    }

    private void RenderRtkStability()
    {
        static string Status(ObservedRtkState state) => state switch
        {
            ObservedRtkState.Fix => "FIX",
            ObservedRtkState.Float => "FLOAT",
            ObservedRtkState.None => "NONE",
            _ => "НЕТ ДАННЫХ"
        };
        var ratio = _rtkStability.FixRatio is { } value ? $"{value:P1}" : "недостаточно данных";
        var first = _rtkStability.TimeToFirstFix is { } delay
            ? $"{delay.TotalSeconds:0.0} с от первого достоверного RTK-статуса" : "не наблюдался";
        RtkCcStabilitySummaryText.Text =
            $"Текущий RTK: {Status(_rtkStability.Current)} · FIX: {ratio}\n" +
            $"Первый FIX: {first}\n" +
            $"Подтверждённые потери FIX: {_rtkStability.LossCount} · " +
            $"макс. наблюдённая длительность: {_rtkStability.LongestConfirmedLoss.TotalSeconds:0.0} с";
        var recent = _rtkStability.Events.Reverse().Take(8)
            .Select(e => $"{e.Time.ToLocalTime():HH:mm:ss}  {Status(e.Previous)} → {Status(e.Current)}");
        RtkCcTransitionsText.Text = _rtkStability.Events.Count == 0
            ? "Пока нет зарегистрированных переходов"
            : string.Join("\n", recent);
    }

    private void UpdatePositioningConnectChecking(RobotSnapshot snapshot, DateTimeOffset now)
    {
        var freshRegular = _lastPositioningUpdatedAt != DateTimeOffset.MinValue &&
            now >= _lastPositioningUpdatedAt &&
            now - _lastPositioningUpdatedAt <= TimeSpan.FromSeconds(3);
        var freshPdt = _lastPdt7At is { } at && now >= at &&
            now - at <= TimeSpan.FromSeconds(130);

        int? PdtInt(string key, int maximum)
        {
            if (!freshPdt || !_pdtRtkFields.TryGetValue(key, out var value) ||
                !int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ||
                number < 0 || number > maximum) return null;
            return number;
        }

        string? PdtText(string key)
        {
            if (!freshPdt || !_pdtRtkFields.TryGetValue(key, out var value) ||
                string.IsNullOrWhiteSpace(value)) return null;
            var clean = value.Trim();
            return clean.Length > 60 ? clean[..60] + "…" : clean;
        }

        var input = new PositioningConnectSample
        {
            IsFresh = freshRegular || freshPdt,
            RtkStatus = freshRegular ? snapshot.RtkStatus : null,
            InsStatus = freshRegular ? snapshot.InsStatus : null,
            VioQuality = freshRegular ? snapshot.VioQualityStatus : null,
            BrightnessRaw = freshRegular ? snapshot.VioBrightness : null,
            R = freshRegular ? snapshot.GnssR : null,
            Bl1 = freshRegular ? snapshot.GnssBl1 : null,
            Bl2 = freshRegular ? snapshot.GnssBl2 : null,
            Cl1 = freshRegular ? snapshot.GnssCl1 : null,
            Cl2 = freshRegular ? snapshot.GnssCl2 : null,
            CorrectionAge = freshRegular ? snapshot.RtkAge : null,
            RSignalRaw = freshRegular ? snapshot.RtkRobotSignal : null,
            BSignalRaw = freshRegular ? snapshot.RtkBaseSignal : null,
            RtkModeRaw = freshRegular ? snapshot.RtkMode : null,
            RtkConnectionRaw = freshRegular ? snapshot.RtkConnectionStatus : null,
            LoRaNumber = PdtText("lora_id") ?? _liveLoraClientNumber,
            LoRaLinkRaw = PdtText("lora_connection_status"),
            RoverQualityRaw = PdtText("rtk_rover_quality"),
            BaseQualityRaw = PdtText("rtk_station_quality")
        };
        // PDT 7 identifies five satellite counts independently of the regular
        // status frame; it is valuable even when RTK Fix has become unavailable.
        if (freshPdt)
        {
            input = new PositioningConnectSample
            {
                IsFresh = input.IsFresh,
                RtkStatus = input.RtkStatus,
                InsStatus = input.InsStatus,
                VioQuality = input.VioQuality,
                BrightnessRaw = input.BrightnessRaw,
                R = input.R ?? PdtInt("rtk_rover_stars", 120),
                Bl1 = input.Bl1 ?? PdtInt("rtk_station_l1_stars", 120),
                Bl2 = input.Bl2 ?? PdtInt("rtk_station_l2_stars", 120),
                Cl1 = input.Cl1 ?? PdtInt("rtk_co_l1_stars", 120),
                Cl2 = input.Cl2 ?? PdtInt("rtk_co_l2_stars", 120),
                CorrectionAge = input.CorrectionAge,
                RSignalRaw = input.RSignalRaw,
                BSignalRaw = input.BSignalRaw,
                RtkModeRaw = input.RtkModeRaw,
                RtkConnectionRaw = input.RtkConnectionRaw,
                LoRaNumber = input.LoRaNumber,
                LoRaLinkRaw = input.LoRaLinkRaw,
                RoverQualityRaw = input.RoverQualityRaw,
                BaseQualityRaw = input.BaseQualityRaw
            };
        }

        // Record only a new timestamped regular positioning sample, not each
        // GUI refresh or a standalone PDT-7 response.
        if (freshRegular && _lastPositioningUpdatedAt > _lastRtkStabilitySample)
        {
            _rtkStability.Observe(_lastPositioningUpdatedAt, snapshot.RtkStatus);
            _lastRtkStabilitySample = _lastPositioningUpdatedAt;
            RenderRtkStability();
        }

        var assessment = PositioningConnectChecking.Evaluate(input);
        void Set(TextBlock text, PositioningCheckResult value)
        {
            text.Text = value.Value;
            text.Foreground = (System.Windows.Media.Brush)FindResource(value.Brush);
            text.ToolTip = string.IsNullOrWhiteSpace(value.Detail) ? null : value.Detail;
        }

        Set(RtkCcFusionText, assessment.Fusion);
        Set(RtkCcRtkText, assessment.Rtk);
        Set(RtkCcSatellitesText, assessment.Satellites);
        Set(RtkCcQualityText, assessment.SignalQuality);
        Set(RtkCcModeText, assessment.RtkMode);
        Set(RtkCcReferenceText, assessment.ReferenceStation);
        Set(RtkCcLoraText, assessment.LoRa);
        Set(RtkCcVisionText, assessment.Vision);
        Set(RtkCcBrightnessText, assessment.Brightness);
        RtkCcScopeText.Text = assessment.ScopeNote +
            (freshRegular ? $" · обновлено {now:HH:mm:ss}" :
                freshPdt ? " · показаны только доступные значения PDT 7" : "");
    }
}

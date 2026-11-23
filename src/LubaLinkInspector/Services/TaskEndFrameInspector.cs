using System.Text.Json;
using LubaLinkInspector.Models;
using LubaLinkInspector.Protocol;

namespace LubaLinkInspector.Services;

public sealed record TaskEndFrameInfo(int MessageType, int Sender, int Receiver,
    int NavigationField, int TaskType, int Action);

/// <summary>Read-only decoder for one OEM MamoSuite NavTaskCtrl TX. Does not transmit commands.</summary>
public static class TaskEndFrameInspector
{
    public static bool TryParse(string value, out TaskEndFrameInfo? info, out string error)
    {
        info = null;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(value) || value.Length > 20000)
        {
            error = "Нужен один OEM TX-кадр (до 20 KB).";
            return false;
        }
        try
        {
            var hex = value.Trim();
            if (hex.StartsWith('{'))
            {
                using var json = JsonDocument.Parse(hex);
                hex = json.RootElement.GetProperty("hex").GetString() ?? "";
            }
            else hex = new string(hex.Where(x => !char.IsWhiteSpace(x) && x is not (':' or '-')).ToArray());
            if (hex.Length == 0 || hex.Length % 2 != 0 ||
                !hex.All(Uri.IsHexDigit))
                throw new FormatException("Ожидается HEX или JSONL с полем hex.");
            var bytes = Convert.FromHexString(hex);
            if (bytes.Length >= 4 && bytes[0] == 0x4D)
            {
                if ((bytes[1] & 0x10) != 0)
                    throw new FormatException("Нужен полный собранный BLE payload, не фрагмент.");
                int length = bytes[3];
                if (bytes.Length < length + 4)
                    throw new FormatException("Неполный BLUFI кадр.");
                bytes = bytes.AsSpan(4, length).ToArray();
            }
            var root = ProtoReader.ReadFields(bytes);
            var kind = ProtoReader.Find(root, 1);
            var sender = ProtoReader.Find(root, 2);
            var receiver = ProtoReader.Find(root, 3);
            var nav = ProtoReader.Find(root, 11);
            if (kind?.WireType != 0 || sender?.WireType != 0 ||
                receiver?.WireType != 0 || nav?.Bytes is null)
                throw new FormatException("Не найден полный LubaMsg + MctlNav.");
            var ctl = ProtoReader.Find(ProtoReader.ReadFields(nav.Value.Bytes), 37);
            if (ctl?.Bytes is null)
                throw new FormatException("Нет NavTaskCtrl field 37: это не END TASK.");
            var fields = ProtoReader.ReadFields(ctl.Value.Bytes);
            var taskType = ProtoReader.Find(fields, 1);
            var action = ProtoReader.Find(fields, 2);
            if (taskType?.WireType != 0 || action?.WireType != 0)
                throw new FormatException("Отсутствуют NavTaskCtrl type/action.");
            info = new((int)kind.Value.Varint, (int)sender.Value.Varint,
                (int)receiver.Value.Varint, 37, (int)taskType.Value.Varint, (int)action.Value.Varint);
            return true;
        }
        catch (Exception exception) when (exception is FormatException or
               JsonException or InvalidOperationException or OverflowException or ArgumentException)
        {
            error = exception.Message;
            return false;
        }
    }

    public static string Compare(string oemTx, TaskEndTestingReceiver route)
    {
        if (!TryParse(oemTx, out var frame, out var error) || frame is null)
            return "INCONCLUSIVE · " + error;
        var receiver = route == TaskEndTestingReceiver.Navigation17 ? 17 : 1;
        var cmdMatches = frame.MessageType == 240 && frame.Sender == 7 &&
                         frame.NavigationField == 37 && frame.TaskType == 1 && frame.Action == 4;
        var verdict = !cmdMatches ? "COMMAND MISMATCH" :
            frame.Receiver != receiver ? "RECEIVER MISMATCH" : "MATCH";
        return $"MamoSuite TX: message={frame.MessageType}; sender={frame.Sender}; " +
               $"receiver={frame.Receiver}; MctlNav field={frame.NavigationField}; " +
               $"NavTaskCtrl type={frame.TaskType}; action={frame.Action}\n" +
               $"Service Lab TESTING: message=240; sender=7; receiver={receiver}; " +
               "MctlNav field=37; NavTaskCtrl type=1; action=4\n" +
               $"{verdict} · только сравнение TX. Нужны RX и фактический task lifecycle " +
               "для того же робота/прошивки; ACK не равен завершению.";
    }
}

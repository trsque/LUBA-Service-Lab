using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using LubaLinkInspector.Models;
using LubaLinkInspector.Protocol;

namespace LubaLinkInspector.Services;

/// <summary>Bounded capture owned by one manual HM442 research session. No global telemetry promotion.</summary>
public sealed class BmsDiscoveryCapture
{
    private readonly object _sync = new();
    private readonly List<string> _lines = new();
    private readonly Dictionary<string, (int Type, DateTimeOffset At, long Generation)> _sessions = new(StringComparer.Ordinal);
    private readonly HashSet<string> _answered = new(StringComparer.Ordinal);
    private int _tx, _rx, _raw, _dropped;
    private long _chars;
    public string Summary { get { lock (_sync) return $"TX={_tx} RX={_rx} RAW={_raw} matched PDT={_answered.Count}/{_sessions.Count} dropped={_dropped}"; } }

    private void Add(object row)
    {
        var line = JsonSerializer.Serialize(row);
        lock (_sync)
        {
            if (_lines.Count >= 50000 || _chars + line.Length > 32_000_000)
            { _dropped++; return; }
            _lines.Add(line);
            _chars += line.Length;
        }
    }

    public void Note(string message) => Add(new { time = DateTimeOffset.UtcNow, kind = "NOTE", message });
    public void Register(string session, int type, long generation = 0)
    {
        lock (_sync) _sessions.Add(session, (type, DateTimeOffset.UtcNow, generation));
        Note($"Registered {session} type={type} generation={generation}");
    }

    public void Record(DiagnosticEvent frame, RobotSnapshot? robot = null, BmsSnapshot? bms = null,
        NodeTelemetrySnapshot? telemetry = null, long generation = 0)
    {
        lock (_sync)
        {
            if (frame.Kind == "TX") _tx++;
            else if (frame.Kind == "RX") _rx++;
            else if (frame.Kind == "RX-RAW") _raw++;
        }
        Add(new { time = frame.Time, kind = frame.Kind, generation, frame.Summary, frame.Hex, frame.PayloadText,
            batteryCycles = robot?.BatteryCycles, firmware = robot?.Firmware, hardware = robot?.HardwareProfile,
            bmsSession = bms?.SessionId, bmsValues = bms?.Values, node = telemetry?.Node, nodeValues = telemetry?.Values });
        if (frame.Kind != "RX" || string.IsNullOrEmpty(frame.Hex)) return;
        try
        {
            var outer = ProtoReader.ReadFields(Convert.FromHexString(frame.Hex));
            var type = ProtoReader.Find(outer, 1)?.Varint;
            if (type == 252 && ProtoReader.Find(outer, 19)?.Bytes is { } pdt)
            {
                var p = ProtoReader.ReadFields(pdt);
                if (ProtoReader.Find(p, 2)?.Bytes is not { } rsp) return;
                var response = ProtoReader.ReadFields(rsp);
                var session = ProtoReader.Find(response, 1)?.Utf8;
                if (session is null) return;
                (int Type, DateTimeOffset At, long Generation) request;
                bool first;
                lock (_sync)
                {
                    if (!_sessions.TryGetValue(session, out request)) return;
                    first = _answered.Add(session);
                }
                Add(new { time = frame.Time, kind = "MATCHED_PDT", session, pdtType = request.Type,
                    first, requestGeneration = request.Generation, observedGeneration = generation,
                    crossGeneration = request.Generation != generation,
                    latencyFromRegistrationMs = (frame.Time - request.At).TotalMilliseconds,
                    data = response.Where(f => f.Number == 3 && f.Bytes is not null)
                        .Select(f => ProtoReader.ReadFields(f.Bytes!).Select(x => new { x.Number, x.WireType, x.Varint, x.Utf8 })).ToArray() });
            }
            else if (type == 244 && ProtoReader.Find(outer, 10)?.Bytes is { } sys)
            {
                var fields = ProtoReader.ReadFields(sys);
                if (ProtoReader.Find(fields, 78)?.Bytes is not { } ctrl) return;
                var values = ProtoReader.ReadFields(ctrl).Where(x => x.WireType == 0)
                    .Select(x => new { field = x.Number, raw = unchecked((int)x.Varint) }).ToArray();
                Add(new { time = frame.Time, kind = "BMS_CTRL_78_RAW", sequence = ProtoReader.Find(outer, 5)?.Varint,
                    sender = ProtoReader.Find(outer, 2)?.Varint, attr = ProtoReader.Find(outer, 4)?.Varint,
                    note = "Observed system field; not session-correlated; 65535 unsupported, health is not SOH percent.", values });
            }
        }
        catch (Exception error) { Note("Raw discovery decode: " + error.Message); }
    }

    public void Export(string path)
    {
        string[] rows;
        string summary;
        lock (_sync) { rows = _lines.ToArray(); summary = Summary; }
        using var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create);
        using (var writer = new StreamWriter(zip.CreateEntry("trace.jsonl").Open(), new UTF8Encoding(false)))
            foreach (var row in rows) writer.WriteLine(row);
        using var manifest = new StreamWriter(zip.CreateEntry("README.txt").Open(), new UTF8Encoding(false));
        manifest.WriteLine("LUBA3 HM442 read-only discovery. No live support is implied. RX counts are not matched responses.");
        manifest.WriteLine(summary);
        manifest.WriteLine("PDT matches use exact session ID; latency is measured from registration, not physical TX.");
        manifest.WriteLine("Capture includes same-robot reconnects; generation marks observed event transport. Cross-generation matches are research evidence only, not promoted to live telemetry.");
        manifest.WriteLine("Trace may contain robot identifiers; handle as private service data.");
    }
}

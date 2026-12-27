using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace AirMeta;

public sealed record VildPoint(int PosOff, int NegOff, string Road, string Name);

/// <summary>De Nederlandse TMC-locatietabel (VILD, open data van NDW): alleen wat nodig is voor richting, omvang en een leesbare omschrijving.</summary>
public static class Vild
{
    public static Dictionary<int, VildPoint> ReadDbf(byte[] d)
    {
        int count = BitConverter.ToInt32(d, 4), header = BitConverter.ToUInt16(d, 8), recLen = BitConverter.ToUInt16(d, 10);
        var fields = new Dictionary<string, (int Off, int Len)>(StringComparer.OrdinalIgnoreCase);
        int off = 1;
        for (int p = 32; d[p] != 13; p += 32)
        {
            var name = Encoding.ASCII.GetString(d, p, 11).Split('\0')[0];
            fields[name] = (off, d[p + 16]); off += d[p + 16];
        }
        var map = new Dictionary<int, VildPoint>(count);
        for (int i = 0; i < count; i++)
        {
            int r = header + i * recLen;
            string F(string n) => fields.TryGetValue(n, out var f) ? Encoding.Latin1.GetString(d, r + f.Off, f.Len).Trim() : "";
            int N(string n) => int.TryParse(F(n), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
            var nr = N("LOC_NR");
            if (nr > 0) map[nr] = new VildPoint(N("POS_OFF"), N("NEG_OFF"), F("ROADNUMBER"), F("FIRST_NAME"));
        }
        return map;
    }
}

public sealed record NdwMessage(int Priority, int Event, int Location, bool Negative, int Extent, string Road, string Text)
{
    public string Line => $"8A: {TmcComposer.SingleGroup(Event, Location, Negative, Extent, 0, false)}  # {Text}";
}

/// <summary>
/// Zet NDW-meldingen (DATEX II) om naar TMC-testberichten. De locatiecodes staan al in de brondata; de gebeurteniscode
/// is een benadering op basis van het meldingstype. Bedoeld voor het testen van ontvangers, niet als verkeersdienst.
/// </summary>
public static class NdwTmc
{
    static (int Priority, int Event, string Label)? Classify(XElement rec)
    {
        var type = (rec.Attributes().FirstOrDefault(a => a.Name.LocalName == "type")?.Value ?? "").Split(':').Last();
        string V(string name) => rec.Descendants().FirstOrDefault(e => e.Name.LocalName == name && !e.HasElements)?.Value ?? "";
        switch (type)
        {
            case "Accident": return (0, 201, "ongeval");
            case "AbnormalTraffic":
                return V("abnormalTrafficType") switch
                {
                    "stationaryTraffic" => (1, 101, "stilstaand verkeer"),
                    "queuingTraffic" => (2, 108, "file"),
                    "slowTraffic" => (3, 115, "langzaam verkeer"),
                    _ => (6, 1, "verkeershinder"),
                };
            case "VehicleObstruction": return V("vehicleObstructionType") == "brokenDownVehicle" ? (4, 211, "pechgeval") : null;
            case "GeneralObstruction": return (4, 61, "voorwerp op de weg");
            case "RoadOrCarriagewayOrLaneManagement":
                var kind = V("roadOrCarriagewayOrLaneManagementType");
                if (kind is "roadClosed" or "carriagewayClosures")
                    return rec.Descendants().Any(e => !e.HasElements && e.Value == "exitSlipRoad") ? (5, 407, "afrit dicht") : (5, 401, "weg dicht");
                return kind == "laneClosures" ? (7, 500, "rijstrook dicht") : null;
            default: return null;
        }
    }

    static bool Active(XElement rec, DateTimeOffset now)
    {
        DateTimeOffset? T(string name) =>
            DateTimeOffset.TryParse(rec.Descendants().FirstOrDefault(e => e.Name.LocalName == name)?.Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t) ? t : null;
        if (rec.Descendants().FirstOrDefault(e => e.Name.LocalName == "validityStatus")?.Value == "suspended") return false;
        if (T("overallStartTime") is { } s && s > now) return false;
        return !(T("overallEndTime") is { } end && end < now);
    }

    /// <summary>Zet DATEX II-documenten om. Dubbele meldingen (zelfde gebeurtenis, plaats en richting) tellen één keer.</summary>
    public static List<NdwMessage> Convert(IEnumerable<XDocument> docs, IReadOnlyDictionary<int, VildPoint> vild, DateTimeOffset now, string roadFilter, int max)
    {
        var roads = (roadFilter ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(r => r.ToUpperInvariant()).ToHashSet();
        var list = new Dictionary<(int, int, bool), NdwMessage>();
        foreach (var rec in docs.SelectMany(d => d.Descendants().Where(e => e.Name.LocalName == "situationRecord")))
        {
            if (Classify(rec) is not { } c || !Active(rec, now)) continue;
            var loc = rec.Descendants().FirstOrDefault(e => e.Name.LocalName is "alertCLinear" or "alertCPoint");
            if (loc is null) continue;
            var codes = loc.Descendants().Where(e => e.Name.LocalName == "specificLocation")
                           .Select(e => int.TryParse(e.Value, out var n) ? n : 0).ToList();
            if (codes.Count == 0 || !vild.TryGetValue(codes[0], out var primary)) continue;

            // ALERT-C-richting = de richting waarin de file groeit; dat is tegengesteld aan DATEX alertCDirectionCoded.
            bool negative = loc.Descendants().FirstOrDefault(e => e.Name.LocalName == "alertCDirectionCoded")?.Value == "positive";
            int extent = 0;
            if (codes.Count > 1 && codes[1] != codes[0])
                foreach (var neg in new[] { false, true })       // loop vanaf de primaire locatie tot de secundaire
                {
                    int at = codes[0], steps = 0;
                    while (steps < 40 && vild.TryGetValue(at, out var p) && (at = neg ? p.NegOff : p.PosOff) != 0)
                    {
                        steps++;
                        if (at == codes[1]) { negative = neg; extent = Math.Min(steps, 7); break; }
                    }
                    if (extent > 0) break;
                }
            if (roads.Count > 0 && !roads.Contains(primary.Road.ToUpperInvariant())) continue;
            var text = string.Join(" ", new[] { primary.Road, primary.Name, "-", c.Label }.Where(x => x.Length > 0));
            list.TryAdd((c.Event, codes[0], negative), new NdwMessage(c.Priority, c.Event, codes[0], negative, extent, primary.Road, text));
        }
        return list.Values.OrderBy(m => m.Priority).ThenBy(m => m.Location).ThenBy(m => m.Negative).Take(Math.Clamp(max, 1, 200)).ToList();
    }
}

/// <summary>Haalt de NDW-bestanden op (en eenmalig de VILD-tabel, ongeveer 40 MB) en levert de berichtenlijst als tekst.</summary>
public sealed class NdwClient : IDisposable
{
    const string Base = "https://opendata.ndw.nu/", VildName = "VILD6.14.A";
    static readonly string[] Feeds = { "actueel_beeld.xml.gz", "veiligheidsgerelateerde_informatie_srti.xml.gz" };
    readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(5) };
    readonly SemaphoreSlim _gate = new(1, 1);
    Dictionary<int, VildPoint>? _vild;
    List<XDocument>? _docs;
    DateTime _docsAt;

    async Task<Dictionary<int, VildPoint>> VildAsync(CancellationToken ct)
    {
        if (_vild is not null) return _vild;
        var cache = Path.Combine(AppSettings.Dir, VildName + ".dbf");
        if (!File.Exists(cache))
        {
            Logger.Write("TMC", "VILD-locatietabel downloaden van NDW (eenmalig, ongeveer 40 MB)...");
            using var zip = new ZipArchive(new MemoryStream(await _http.GetByteArrayAsync(Base + VildName + ".zip", ct)));
            var entry = zip.Entries.First(e => e.Name.Equals(VildName + ".dbf", StringComparison.OrdinalIgnoreCase));
            Directory.CreateDirectory(AppSettings.Dir);
            entry.ExtractToFile(cache + ".tmp", true);
            File.Move(cache + ".tmp", cache, true);
        }
        return _vild = Vild.ReadDbf(await File.ReadAllBytesAsync(cache, ct));
    }

    public async Task<string> GetTextAsync(string roadFilter, int max, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var vild = await VildAsync(ct);
            // De feeds korter dan 55 s geleden opgehaald? Dan hergebruiken: een herstart (stationswissel) mag NDW niet opnieuw belasten (429).
            var docs = DateTime.UtcNow - _docsAt < TimeSpan.FromSeconds(55) ? _docs : null;
            if (docs is null)
            {
                docs = new List<XDocument>();
                foreach (var f in Feeds)
                {
                    using var gz = new GZipStream(new MemoryStream(await _http.GetByteArrayAsync(Base + f, ct)), CompressionMode.Decompress);
                    docs.Add(XDocument.Load(gz));
                }
                _docs = docs; _docsAt = DateTime.UtcNow;
            }
            var msgs = NdwTmc.Convert(docs, vild, DateTimeOffset.UtcNow, roadFilter, max);
            return string.Join("\n", msgs.Select(m => m.Line));
        }
        finally { _gate.Release(); }
    }

    public void Dispose() => _http.Dispose();
}

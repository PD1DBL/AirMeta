using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AirMeta;

/// <summary>
/// UECP (RDS Forum / EBU SPB 490) framing en de message elements die AirMeta voor TMC gebruikt.
/// Bron: UECP v5.1 §2.2 (frame, byte-stuffing, CRC), §3.3.23 (MEC 30, TMC) en §3.3.24 (MEC 24, free-format group).
/// De bytes zijn getest tegen de echte frames uit de Pira P132-handleiding §14.2.3.
/// </summary>
public static class Uecp
{
    public const byte Start = 0xFE, Stop = 0xFF, Esc = 0xFD;

    /// <summary>Buffer-configuratie (bits 6..5 van het eerste MED van MEC 30, en van het tweede MED van MEC 24).</summary>
    public enum Buffer { Once = 0, Cyclic = 2, RemoveAll = 3 }

    /// <summary>CCITT x16+x12+x5+1, startwaarde FFFF, MSB eerst, resultaat geïnverteerd (UECP §2.2.7).</summary>
    public static ushort Crc(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;
        foreach (var b in data)
        {
            crc ^= (ushort)(b << 8);
            for (int i = 0; i < 8; i++) crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        }
        return (ushort)~crc;
    }

    /// <summary>Bouwt een complete frame: FE | ADD(2) SQC MFL MSG CRC(2), byte-stuffed | FF.</summary>
    public static byte[] BuildFrame(int site, int encoder, byte sqc, ReadOnlySpan<byte> message)
    {
        if (message.Length > 255) throw new ArgumentException("Een UECP-bericht mag maximaal 255 bytes zijn.");
        if (site is < 0 or > 0x3FF) throw new ArgumentOutOfRangeException(nameof(site));
        if (encoder is < 0 or > 0x3F) throw new ArgumentOutOfRangeException(nameof(encoder));
        int add = (site << 6) | encoder;
        var body = new List<byte>(message.Length + 6) { (byte)(add >> 8), (byte)add, sqc, (byte)message.Length };
        body.AddRange(message.ToArray());
        var crc = Crc(body.ToArray());
        body.Add((byte)(crc >> 8)); body.Add((byte)crc);

        var frame = new List<byte>(body.Count + 8) { Start };
        foreach (var b in body)
        {
            if (b is Esc or Start or Stop) { frame.Add(Esc); frame.Add((byte)(b - Esc)); }   // FD→FD 00, FE→FD 01, FF→FD 02
            else frame.Add(b);
        }
        frame.Add(Stop);
        return frame.ToArray();
    }

    /// <summary>Config-byte van MEC 30: bit 7 = extreem urgent, bits 6..5 = buffer, bits 4..1 = aantal transmissies (1..15), bit 0 = 0.</summary>
    public static byte TmcConfig(Buffer buffer, int transmissions, bool urgent)
        => (byte)((urgent ? 0x80 : 0) | ((int)buffer << 5) | (Math.Clamp(transmissions, 0, 15) << 1));

    /// <summary>MEC 30: wis alle TMC-sets uit de buffer van de encoder.</summary>
    public static byte[] TmcClear() => new byte[] { 0x30, 0x01, TmcConfig(Buffer.RemoveAll, 0, false) };

    /// <summary>MEC 30: voeg 37-bit TMC-sets toe (5 bytes per set: blok 2 [5 bits], blok 3, blok 4).</summary>
    public static byte[] TmcAdd(Buffer buffer, int transmissions, bool urgent, IReadOnlyList<byte[]> sets)
    {
        if (sets.Count is < 1 or > 50) throw new ArgumentException("Een MEC 30 bevat 1 tot 50 TMC-sets.");
        var el = new List<byte> { 0x30, (byte)(1 + 5 * sets.Count), TmcConfig(buffer, transmissions, urgent) };
        foreach (var s in sets)
        {
            if (s.Length != 5 || s[0] > 0x1F) throw new ArgumentException("Een TMC-set is 5 bytes en de eerste is maximaal 1F (5 bits).");
            el.AddRange(s);
        }
        return el.ToArray();
    }

    /// <summary>MEC 24: free-format group (bijvoorbeeld de ODA-AID-groep 3A van TMC). Geen MEL-veld (UECP §3.3.24).</summary>
    public static byte[] FreeFormatGroup(int groupType, bool versionB, Buffer buffer, int block2, int block3, int block4)
    {
        if (groupType is < 0 or > 15) throw new ArgumentOutOfRangeException(nameof(groupType));
        if (block2 is < 0 or > 0x1F) throw new ArgumentOutOfRangeException(nameof(block2));
        return new byte[]
        {
            0x24, (byte)((groupType << 1) | (versionB ? 1 : 0)), (byte)(((int)buffer << 5) | block2),
            (byte)(block3 >> 8), (byte)block3, (byte)(block4 >> 8), (byte)block4,
        };
    }

    /// <summary>Bevat het antwoord een bevestiging zonder fout (MEC 18, code 00)?</summary>
    public static bool IsAck(byte[] reply)
    {
        var body = new List<byte>(); bool inFrame = false;
        for (int i = 0; i < reply.Length; i++)
        {
            if (reply[i] == 0xFE) { body.Clear(); inFrame = true; continue; }
            if (!inFrame) continue;
            if (reply[i] == 0xFF)
            {
                // adres (2), sequentie, lengte, bericht, CRC (2)
                if (body.Count >= 8 && body[4] == 0x18 && body[5] == 0x00) return true;
                inFrame = false;
            }
            else if (reply[i] == 0xFD && i + 1 < reply.Length) body.Add((byte)(0xFD + reply[++i]));
            else body.Add(reply[i]);
        }
        return false;
    }

    public static string Hex(ReadOnlySpan<byte> data)
    {
        var sb = new StringBuilder(data.Length * 3);
        foreach (var b in data) { if (sb.Length > 0) sb.Append(' '); sb.Append(b.ToString("X2", CultureInfo.InvariantCulture)); }
        return sb.ToString();
    }
}

public sealed record OdaGroup(int GroupType, bool VersionB, int Block2, int Block3, int Block4)
{
    public override string ToString() => $"{GroupType}{(VersionB ? 'B' : 'A')}: {Block2:X2} {Block3:X4} {Block4:X4}";
}

/// <summary>Leest TMC-groepen en ODA-groepen uit tekst (één per regel, '#' begint commentaar).</summary>
public static class TmcParser
{
    static readonly Regex Label8A = new(@"^\s*8A\s*:", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex Hex10 = new(@"^[0-9A-Fa-f]{10}$", RegexOptions.Compiled);
    static readonly Regex Oda = new(@"^\s*(\d{1,2})\s*([ABab])\s*:\s*([0-9A-Fa-f]{2})\s*([0-9A-Fa-f]{4})\s*([0-9A-Fa-f]{4})\s*$", RegexOptions.Compiled);

    static string StripComment(string line) { int i = line.IndexOf('#'); return (i >= 0 ? line[..i] : line).Trim(); }

    /// <summary>Elke regel: 10 hex-cijfers (blok 2 [5 bits] + blok 3 + blok 4), spaties en een voorlopig "8A:" mogen. Bijvoorbeeld "8A: 07 C801 4689".</summary>
    public static List<byte[]> ParseGroups(string? text, List<string>? errors = null)
    {
        var list = new List<byte[]>();
        int n = 0;
        foreach (var raw in (text ?? "").Replace("\r", "").Split('\n'))
        {
            n++;
            var line = StripComment(raw);
            if (line.Length == 0) continue;
            line = Label8A.Replace(line, "");
            var compact = new string(line.Where(c => !char.IsWhiteSpace(c) && c != ',' && c != '-').ToArray());
            if (!Hex10.IsMatch(compact)) { errors?.Add($"regel {n}: verwacht 10 hex-cijfers (blok 2, blok 3, blok 4), gevonden '{line}'"); continue; }
            var b = Convert.FromHexString(compact);
            if (b[0] > 0x1F) { errors?.Add($"regel {n}: blok 2 is 5 bits en dus maximaal 1F (gevonden {b[0]:X2})"); continue; }
            list.Add(b);
        }
        return list;
    }

    /// <summary>Elke regel: "&lt;type&gt;&lt;A|B&gt;: &lt;blok2 2 hex&gt; &lt;blok3 4 hex&gt; &lt;blok4 4 hex&gt;", bijvoorbeeld "3A: 10 0646 CD46".</summary>
    public static List<OdaGroup> ParseOda(string? text, List<string>? errors = null)
    {
        var list = new List<OdaGroup>();
        int n = 0;
        foreach (var raw in (text ?? "").Replace("\r", "").Split('\n'))
        {
            n++;
            var line = StripComment(raw);
            if (line.Length == 0) continue;
            var m = Oda.Match(line);
            if (!m.Success) { errors?.Add($"regel {n}: verwacht bijvoorbeeld '3A: 10 0646 CD46', gevonden '{line}'"); continue; }
            int type = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            int b2 = Convert.ToInt32(m.Groups[3].Value, 16);
            if (type > 15) { errors?.Add($"regel {n}: groeptype {type} bestaat niet (0 t/m 15)"); continue; }
            if (b2 > 0x1F) { errors?.Add($"regel {n}: blok 2 is 5 bits en dus maximaal 1F"); continue; }
            list.Add(new OdaGroup(type, m.Groups[2].Value.ToUpperInvariant() == "B", b2, Convert.ToInt32(m.Groups[4].Value, 16), Convert.ToInt32(m.Groups[5].Value, 16)));
        }
        return list;
    }
}

/// <summary>
/// Stelt TMC-testgroepen samen (ALERT-C, voor het testen van ontvangers). De bitindeling is overgenomen uit de
/// open-source decoder redsea (github.com/windytan/redsea, src/tmc) en daarmee terug te decoderen.
/// Alleen berichten die in één 8A-groep passen; geen versleuteling.
/// </summary>
public static class TmcComposer
{
    /// <summary>Eén-groepsbericht als 10 hex-cijfers: blok 2 (T=0, F=1, duur), blok 3 (omleiding, richting, omvang, gebeurtenis), blok 4 (locatie).</summary>
    public static string SingleGroup(int eventCode, int location, bool negativeDirection, int extent, int duration, bool diversion)
    {
        if (eventCode is < 1 or > 2047) throw new ArgumentOutOfRangeException(nameof(eventCode));
        if (location is < 0 or > 0xFFFF) throw new ArgumentOutOfRangeException(nameof(location));
        if (extent is < 0 or > 7) throw new ArgumentOutOfRangeException(nameof(extent));
        if (duration is < 0 or > 7) throw new ArgumentOutOfRangeException(nameof(duration));
        int block2 = 0x08 | duration;
        int block3 = (diversion ? 0x8000 : 0) | (negativeDirection ? 0x4000 : 0) | (extent << 11) | eventCode;
        return $"{block2:X2} {block3:X4} {location:X4}";
    }

    /// <summary>De twee 3A-groepen (ODA-AID CD46) die de ontvanger vertellen dat er TMC in 8A zit: variant 0 (LTN, bereik) en variant 1 (service-ID, tussenruimte).</summary>
    public static string SystemGroups(int ltn, int sid, int scope, bool altFreqs, int gapCode)
    {
        if (ltn is < 1 or > 63) throw new ArgumentOutOfRangeException(nameof(ltn));      // 0 betekent versleuteld
        if (sid is < 0 or > 63) throw new ArgumentOutOfRangeException(nameof(sid));
        int v0 = (ltn << 6) | (altFreqs ? 0x20 : 0) | (scope & 0x0F);                     // scope: bit3 internationaal, 2 nationaal, 1 regionaal, 0 stedelijk
        int v1 = 0x4000 | ((gapCode & 3) << 12) | (sid << 6);
        return $"3A: 10 {v0:X4} CD46\n3A: 10 {v1:X4} CD46";                               // blok 2 = 10 hex: de toepassing zit in groep 8A
    }
}

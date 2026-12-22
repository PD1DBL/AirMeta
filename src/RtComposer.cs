using System.Globalization;
using System.Text;

namespace AirMeta;

/// <summary>Stelt de RadioText samen en maakt hem veilig voor een regelgebaseerd ASCII-protocol.</summary>
public static class RtComposer
{
    static readonly Dictionary<char, string> Map = new()
    {
        ['ß'] = "ss", ['æ'] = "ae", ['Æ'] = "AE", ['ø'] = "o", ['Ø'] = "O", ['œ'] = "oe", ['Œ'] = "OE",
        ['đ'] = "d", ['Đ'] = "D", ['ł'] = "l", ['Ł'] = "L", ['ð'] = "d", ['Ð'] = "D", ['þ'] = "th", ['Þ'] = "Th",
        ['ı'] = "i", ['–'] = "-", ['—'] = "-", ['−'] = "-", ['‐'] = "-", ['‘'] = "'", ['’'] = "'", ['‚'] = ",",
        ['“'] = "\"", ['”'] = "\"", ['„'] = "\"", ['…'] = "...", ['•'] = "*", ['·'] = ".", ['×'] = "x",
        ['€'] = "EUR", ['£'] = "GBP", ['©'] = "(c)", ['®'] = "(R)", ['™'] = "TM", ['\u00A0'] = " ",
    };

    /// <summary>Verwijdert control-tekens (incl. CR/LF, die anders extra commando's zouden injecteren) en vouwt desgewenst naar ASCII.</summary>
    public static string Sanitize(string? input, bool asciiFold)
    {
        if (string.IsNullOrEmpty(input)) return "";
        var sb = new StringBuilder(input.Length);
        bool lastUnknown = false;

        void Add(string s) { sb.Append(s); lastUnknown = false; }

        foreach (var ch in input.Normalize(NormalizationForm.FormC))
        {
            if (char.IsControl(ch) || ch == '\u2028' || ch == '\u2029') { Add(" "); continue; }
            if (!asciiFold) { Add(ch.ToString()); continue; }
            if (ch >= 32 && ch < 127) { Add(ch.ToString()); continue; }
            if (Map.TryGetValue(ch, out var m)) { Add(m); continue; }

            var decomposed = ch.ToString().Normalize(NormalizationForm.FormD);
            var baseChars = decomposed.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray();
            if (baseChars.Length > 0 && baseChars.All(c => c >= 32 && c < 127)) { Add(new string(baseChars)); continue; }

            if (!lastUnknown) { sb.Append('?'); lastUnknown = true; }
        }
        // meerdere spaties samenvouwen
        var s = sb.ToString();
        while (s.Contains("  ")) s = s.Replace("  ", " ");
        return s.Trim();
    }

    /// <summary>Prefix + artiest + scheidingsteken + titel, begrensd op de maximale RT-lengte.</summary>
    public static string Compose(AppSettings s, string? artist, string? title, out bool truncated)
    {
        truncated = false;
        var a = Sanitize(artist, s.AsciiFold);
        var t = Sanitize(title, s.AsciiFold);
        var prefix = SanitizeKeepEdges(s.Prefix, s.AsciiFold);
        var sep = SanitizeKeepEdges(s.Separator, s.AsciiFold);

        var core = a.Length > 0 && t.Length > 0 ? a + sep + t : (a.Length > 0 ? a : t);
        var full = prefix + core;
        int max = Math.Clamp(s.MaxRtLength, 8, 64);
        if (full.Length <= max) return full;

        truncated = true;
        // 1e keuze: prefix laten vallen
        if (core.Length <= max) return core;
        // 2e keuze: lange artiestenlijst inkorten (laatste artiest(en) vallen weg) zodat de titel zichtbaar blijft
        if (a.Length > 0 && t.Length > 0)
        {
            var shorter = a;
            while (shorter.Contains(", "))
            {
                shorter = shorter[..shorter.LastIndexOf(", ")];
                var c2 = shorter + sep + t;
                if (c2.Length <= max) return c2;
            }
            core = shorter + sep + t;                       // alleen de eerste artiest; past dit nog niet, dan hieronder afkappen
        }
        // 3e keuze: afkappen op woordgrens, zonder hangend scheidingsteken
        var cut = core.Length <= max ? core : core[..max];
        int sp = cut.LastIndexOf(' ');
        if (cut.Length == max && core.Length > max && sp > max * 6 / 10) cut = cut[..sp];
        cut = cut.TrimEnd();
        while (cut.Length > 0 && (cut[^1] == '-' || cut[^1] == ',' || cut[^1] == '&')) cut = cut[..^1].TrimEnd();
        return cut;
    }

    public const int LineWidth = 32;

    static string Fill(AppSettings s, string? tpl, string a, string t) =>
        Sanitize((tpl ?? "").Replace("{artist}", a).Replace("{title}", t), s.AsciiFold);

    /// <summary>Regel 1 van de twee-regelmodus (placeholders {artist} {title}).</summary>
    public static string Line1(AppSettings s, string? artist, string? title) =>
        Fill(s, s.Line1, Sanitize(artist, s.AsciiFold), Sanitize(title, s.AsciiFold));

    public static string ComposeTwoLines(AppSettings s, string? artist, string? title, out bool truncated) =>
        ComposeTwoLinesWith(s, artist, title, s.Line2, out truncated);

    /// <summary>
    /// Regel 1 aangevuld tot 32 tekens, direct gevolgd door regel 2 (max 32). Past regel 1 niet binnen 32 tekens, dan loopt hij over
    /// beide displayregels en vervalt regel 2 (de titel wordt niet afgekapt; alleen boven de maximale RT-lengte).
    /// </summary>
    public static string ComposeTwoLinesWith(AppSettings s, string? artist, string? title, string? line2Template, out bool truncated)
    {
        var a = Sanitize(artist, s.AsciiFold); var t = Sanitize(title, s.AsciiFold);
        return Join(Fill(s, s.Line1, a, t), Fill(s, line2Template, a, t), Math.Clamp(s.MaxRtLength, 8, 64), out truncated);
    }

    /// <summary>Vaste tekst (slogan, eigen tekst, fallback). In twee-regelmodus mag 'regel1 | regel2' gebruikt worden; {artist}/{title} mogen ook.</summary>
    public static string FormatFixed(AppSettings s, string? text, string? artist = null, string? title = null)
    {
        var raw = (text ?? "").Replace("{artist}", Sanitize(artist, s.AsciiFold)).Replace("{title}", Sanitize(title, s.AsciiFold));
        if (!s.TwoLineMode) return Sanitize(raw, s.AsciiFold);
        int i = raw.IndexOf('|');
        if (i < 0) return Join(Sanitize(raw, s.AsciiFold), "", Math.Clamp(s.MaxRtLength, 8, 64), out _);
        return Join(Sanitize(raw[..i], s.AsciiFold), Sanitize(raw[(i + 1)..], s.AsciiFold), Math.Clamp(s.MaxRtLength, 8, 64), out _);
    }

    static string Join(string l1, string l2, int max, out bool truncated)
    {
        truncated = false;
        if (l1.Length > LineWidth)
        {
            if (l1.Length <= max) return l1;
            truncated = true;
            var cut = l1[..max]; int sp = cut.LastIndexOf(' ');
            return (sp > max * 6 / 10 ? cut[..sp] : cut).TrimEnd();
        }
        if (l2.Length > LineWidth) { truncated = true; l2 = l2[..LineWidth].TrimEnd(); }
        if (l1.Length == 0) return l2;
        if (l2.Length == 0) return l1;
        return l1.PadRight(LineWidth) + l2;
    }

    // prefix/separator bevatten bewust spaties aan de randen
    static string SanitizeKeepEdges(string? v, bool fold)
    {
        if (string.IsNullOrEmpty(v)) return "";
        var lead = v.Length - v.TrimStart().Length;
        var trail = v.Length - v.TrimEnd().Length;
        var core = Sanitize(v, fold);
        return v.Trim().Length == 0 ? v.Replace("\r", "").Replace("\n", "") : new string(' ', lead) + core + new string(' ', trail);
    }
}

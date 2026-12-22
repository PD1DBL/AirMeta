namespace AirMeta;

/// <summary>Zet de commando-template om naar te verzenden regels. Waarden zijn al gesaneerd (geen CR/LF).</summary>
public static class ProtocolFormatter
{
    public static string TerminatorString(LineTerminator t) => t switch
    {
        LineTerminator.CRLF => "\r\n",
        LineTerminator.LF => "\n",
        LineTerminator.CR => "\r",
        _ => "",
    };

    public static List<string> Render(string template, string text, string artist, string title, int durationSeconds)
    {
        var lines = new List<string>();
        foreach (var raw in (template ?? "").Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            line = line.Replace("{text}", text)
                       .Replace("{artist}", artist)
                       .Replace("{title}", title)
                       .Replace("{duration_s}", durationSeconds.ToString());
            lines.Add(line);
        }
        return lines;
    }
}

namespace AirMeta;

/// <summary>
/// Stationsprofiel: de dataset van de encoder met de teksten die bij dat station horen. De teksten van het actieve profiel
/// zijn de gewone instellingen; bij wisselen worden ze uit het gekozen profiel overgenomen.
/// </summary>
public sealed class StationProfile
{
    public string Name { get; set; } = "Station 1";
    /// <summary>Datasetnummer in de encoder (1..253); 0 = de dataset niet schakelen.</summary>
    public int Dataset { get; set; }
    /// <summary>MPX-ingang van de encoder (19 kHz-referentie, op de C04 1 of 2); 0 = niet schakelen.</summary>
    public int MpxInput { get; set; }
    public string Prefix { get; set; } = "";
    public string Line1 { get; set; } = "{artist} - {title}";
    public string Line2 { get; set; } = "";
    public string Slogans { get; set; } = "";
    public string EndText { get; set; } = "";
    public string FallbackText { get; set; } = "";

    public void CaptureFrom(AppSettings s)
    {
        Prefix = s.Prefix; Line1 = s.Line1; Line2 = s.Line2; Slogans = s.Slogans; EndText = s.EndText; FallbackText = s.FallbackText;
    }

    public void ApplyTo(AppSettings s)
    {
        s.Prefix = Prefix; s.Line1 = Line1; s.Line2 = Line2; s.Slogans = Slogans; s.EndText = EndText; s.FallbackText = FallbackText;
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Dataset > 0) parts.Add($"dataset {Dataset}");
        if (MpxInput > 0) parts.Add($"MPX {MpxInput}");
        return parts.Count > 0 ? $"{Name}  ({string.Join(", ", parts)})" : Name;
    }
}

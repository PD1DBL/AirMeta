using System.Text.Json;
using System.Text.Json.Serialization;

namespace AirMeta;

public enum LineTerminator { CRLF, LF, CR, None }
public enum PauseBehavior { DoNothing, SendClearCommand, SendFallbackText }
public enum SourceKind { Spotify, File, Http, Network }
public enum TransportKind { Tcp, Udp }

/// <summary>Eén uitgang (encoder of zender). Het protocol is een template met placeholders; per uitgang te verifiëren.</summary>
public sealed class OutputProfile
{
    public string Name { get; set; } = "Encoder";
    public bool Enabled { get; set; } = true;
    public string Host { get; set; } = "";
    public int Port { get; set; } = 6670;                    // C04: Port AS (NIET 6666 = ARCOS Config)
    public TransportKind Transport { get; set; } = TransportKind.Tcp;
    /// <summary>Eén commando per regel. Placeholders: {text} {artist} {title} {duration_s}</summary>
    public string CommandTemplate { get; set; } = "DYNRT={text}";
    public LineTerminator Terminator { get; set; } = LineTerminator.CRLF;
    public int AckTimeoutMs { get; set; } = 500;
    /// <summary>Pas true nadat het protocol voor dit apparaat/firmware is bevestigd. Zonder dit gaat er nooit iets de lijn op.</summary>
    public bool ProtocolVerified { get; set; } = false;
    /// <summary>Commando(s) waarmee dynamische RT wordt gewist (alleen bij pauze-optie 'wis-commando').</summary>
    public string ClearCommand { get; set; } = "";

    public OutputProfile Clone() => (OutputProfile)MemberwiseClone();
    public override string ToString() => Name;
}

/// <summary>Instellingen in %LOCALAPPDATA%\AirMeta\settings.json. </summary>
public sealed class AppSettings
{
    // --- Bron ---
    public SourceKind Source { get; set; } = SourceKind.Spotify;
    public string SpotifyClientId { get; set; } = "";
    public int PollSeconds { get; set; } = 5;
    public string FilePath { get; set; } = "";
    public int HttpPort { get; set; } = 8899;
    public int NetPort { get; set; } = 8898;
    /// <summary>false = alleen lokaal (127.0.0.1); true = luisteren op alle netwerkinterfaces.</summary>
    public bool ListenAll { get; set; } = false;
    public string ApiToken { get; set; } = "";

    // --- RadioText ---
    public string Prefix { get; set; } = "";
    public string Separator { get; set; } = " - ";
    public int MaxRtLength { get; set; } = 64;
    public bool AsciiFold { get; set; } = true;

    // --- Twee regels (2 x 32 tekens): regel 1 wordt aangevuld tot 32 tekens zodat regel 2 op de tweede regel begint ---
    public bool TwoLineMode { get; set; } = false;
    public string Line1 { get; set; } = "{artist} - {title}";
    /// <summary>Vaste regel 2 (leeg = geen); met rotatie aan wisselt regel 2 door de slogans.</summary>
    public string Line2 { get; set; } = "";

    // --- Rotatie ---
    public bool RotationEnabled { get; set; } = false;
    public int TrackSeconds { get; set; } = 30;
    public int SloganSeconds { get; set; } = 8;
    /// <summary>Twee regels: hoe lang elke wisseling van regel 2 (slogan) blijft staan.</summary>
    public int TwoLineSeconds { get; set; } = 10;

    // --- TMC (RDS-TMC via UECP) ---
    /// <summary>Pas na aanvinken wordt er iets naar de encoder gestuurd (bewuste keuze: dit zijn verkeersberichten voor navigatiesystemen).</summary>
    public bool TmcConfirmed { get; set; } = false;
    public string TmcHost { get; set; } = "";
    public int TmcPort { get; set; } = 0;                       // een UECP-poort van de encoder (niet Port AS en niet de ARCOS-Config-poort 6666 als je daar ook mee werkt)
    public int MpxPort { get; set; } = 6666;                    // 2wcom-configuratiepoort (ARCOS Config), voor het kiezen van de MPX-ingang
    public TransportKind TmcTransport { get; set; } = TransportKind.Tcp;
    public int TmcSite { get; set; } = 0;                       // UECP-siteadres 0..1023 (0 = alle sites)
    public int TmcEncoder { get; set; } = 0;                    // UECP-encoderadres 0..63 (0 = alle encoders)
    public TmcMode TmcMode { get; set; } = TmcMode.Cyclic;
    public int TmcRepeats { get; set; } = 3;                    // aantal transmissies per bericht (1..15)
    public bool TmcUrgent { get; set; } = false;
    public int TmcAckMs { get; set; } = 500;
    public string TmcGroups { get; set; } = "";                 // één 8A-set per regel: blok 2 (5 bits), blok 3, blok 4 in hex
    public string TmcOdaGroups { get; set; } = "";              // optioneel: ODA-groepen (bijv. 3A met de TMC-AID) voor de free-format buffer
    public string TmcFilePath { get; set; } = "";               // optioneel: bestand van de TMC-dataprovider; wijzigingen worden automatisch doorgestuurd
    public bool TmcAutoOnStart { get; set; } = false;
    // --- TA (Traffic Announcement), via dezelfde UECP-verbinding ---
    public bool RtPlusEnabled { get; set; } = false;              // RT+ via de UECP-verbinding
    public bool TaEnabled { get; set; } = false;
    public string TaKeywords { get; set; } = "ANWB, Traffic, Verkeer, Verkeersinfo, Verkeersinformatie";
    public bool TaTp { get; set; } = true;                      // TA werkt alleen samen met TP; het UECP-commando zet beide
    public int TaMaxSeconds { get; set; } = 180;                // vangnet: daarna gaat TA altijd uit

    public bool TmcNdw { get; set; } = false;                   // bij Start elke minuut actuele NDW-meldingen omzetten en versturen
    public int TmcNdwMax { get; set; } = 16;                    // veel encoders hebben een buffer van 16 groepen
    public string TmcNdwRoads { get; set; } = "";               // bijv. "A12, A4"; leeg = alle wegen
    public string Slogans { get; set; } = "";

    // --- Einde van de plaat ---
    public int EndSwitchSeconds { get; set; } = 10;
    public string EndText { get; set; } = "";
    public int NewTrackDelaySeconds { get; set; } = 0;

    // --- Pauze / geen metadata ---
    public PauseBehavior OnPause { get; set; } = PauseBehavior.DoNothing;
    public string FallbackText { get; set; } = "";

    // --- Achtergrond ---
    public bool StartWithWindows { get; set; } = false;
    public bool StartMinimized { get; set; } = false;
    /// <summary>Bridge (bron + verzenden) direct starten bij het openen van de app.</summary>
    public bool AutoStart { get; set; } = false;
    public bool CloseToTray { get; set; } = true;

    // --- Stationsprofielen ---
    public List<StationProfile> Stations { get; set; } = new();
    public int ActiveStation { get; set; }

    // --- Uitgangen ---
    public List<OutputProfile> Outputs { get; set; } = new();

    // --- Alleen voor migratie van versie ≤0.3 (één C04 in vlakke instellingen) ---
    public string? EncoderIp { get; set; }
    public int? PortAs { get; set; }
    public int? AckTimeoutMs { get; set; }
    public string? CommandTemplate { get; set; }
    public LineTerminator? Terminator { get; set; }
    public bool? ProtocolVerified { get; set; }
    public string? ClearCommand { get; set; }

    const string DirName = "AirMeta";
    public static string Dir
    {
        get
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var dir = Path.Combine(root, DirName);
            if (!Directory.Exists(dir))
            {
                // migratie vanaf eerdere mappen (DBL-Meta, GURU852): instellingen + Spotify-koppeling meenemen
                try
                {
                    Directory.CreateDirectory(dir);
                    var old = new[] { "DBL-Meta", "GURU852" }.Select(n => Path.Combine(root, n)).FirstOrDefault(Directory.Exists);
                    if (old is not null)
                        foreach (var f in new[] { "settings.json", "spotify.tokens" })
                            if (File.Exists(Path.Combine(old, f))) File.Copy(Path.Combine(old, f), Path.Combine(dir, f), false);
                }
                catch { }
            }
            return dir;
        }
    }
    public static string SettingsPath => Path.Combine(Dir, "settings.json");

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static AppSettings Load()
    {
        AppSettings s;
        try
        {
            s = File.Exists(SettingsPath) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath)) ?? new() : new();
        }
        catch (Exception ex) { Logger.Write("WARN", $"Instellingen niet leesbaar, standaardwaarden gebruikt: {ex.Message}"); s = new(); }
        s.MigrateLegacy();
        return s;
    }

    void MigrateLegacy()
    {
        if (Line1 == "{artist}" && Line2 == "{title}") { Line1 = "{artist} - {title}"; Line2 = ""; }     // oude standaard uit 0.8.0
        if (Outputs.Count == 0)
        {
            var o = new OutputProfile { Enabled = EncoderIp is not null };      // nieuwe installatie: lege uitgang, uitgeschakeld
            if (EncoderIp is not null) o.Host = EncoderIp;
            if (PortAs is not null) o.Port = PortAs.Value;
            if (AckTimeoutMs is not null) o.AckTimeoutMs = AckTimeoutMs.Value;
            if (CommandTemplate is not null) o.CommandTemplate = CommandTemplate;
            if (Terminator is not null) o.Terminator = Terminator.Value;
            if (ProtocolVerified is not null) o.ProtocolVerified = ProtocolVerified.Value;
            if (ClearCommand is not null) o.ClearCommand = ClearCommand;
            Outputs.Add(o);
        }
        if (Stations.Count == 0)
        {
            var st = new StationProfile { Name = string.IsNullOrWhiteSpace(EndText) ? "Station 1" : EndText.Trim() };
            st.CaptureFrom(this);
            Stations.Add(st);
        }
        ActiveStation = Math.Clamp(ActiveStation, 0, Stations.Count - 1);
        Stations[ActiveStation].CaptureFrom(this);
        EncoderIp = null; PortAs = null; AckTimeoutMs = null; CommandTemplate = null; Terminator = null; ProtocolVerified = null; ClearCommand = null;
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        var tmp = SettingsPath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, SettingsPath, true);
    }
}

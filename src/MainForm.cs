using System.Drawing;
using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace AirMeta;

public sealed class MainForm : Form
{
    // palette (dark)
    static readonly Color Bg = Color.FromArgb(0x12, 0x14, 0x1A), Panel = Color.FromArgb(0x1B, 0x1E, 0x27), Field = Color.FromArgb(0x24, 0x28, 0x34),
        Fg = Color.FromArgb(0xE6, 0xE8, 0xEE), Dim = Color.FromArgb(0x8A, 0x90, 0xA2), Accent = Color.FromArgb(0xF5, 0xA5, 0x24),
        Ok = Color.FromArgb(0x3D, 0xD6, 0x8C), Bad = Color.FromArgb(0xFF, 0x5C, 0x6C), BtnBg = Color.FromArgb(0x2D, 0x33, 0x44);

    readonly AppSettings _s = AppSettings.Load();
    readonly SpotifyService _spotify;
    readonly BridgeEngine _engine;
    CancellationTokenSource? _loginCts;
    bool _loading = true;

    // status
    readonly Label _lblEnc = new(), _lblAccount = new(), _lblArtist = new(), _lblTitle = new(), _lblPlay = new(), _lblPreview = new(), _lblLastSent = new(), _lblMode = new();
    // bron
    readonly ComboBox _cmbSource = new();
    readonly TextBox _txtClientId = new(), _txtFile = new(), _txtToken = new();
    readonly NumericUpDown _numPoll = new(), _numHttpPort = new(), _numNetPort = new();
    readonly CheckBox _chkListenAll = new();
    readonly Button _btnSpotify = Btn("Spotify verbinden"), _btnBrowse = Btn("…");
    readonly List<(SourceKind[] Kinds, Control[] Ctrls)> _srcRows = new();
    // RT
    readonly TextBox _txtPrefix = new(), _txtSep = new(), _txtEndText = new(), _txtSlogans = new(), _txtFallback = new();
    readonly NumericUpDown _numTrackSec = new(), _numSloganSec = new(), _numLine2Sec = new(), _numEndSec = new(), _numStartDelay = new();
    readonly CheckBox _chkRotate = new(), _chkTwoLine = new();
    readonly TextBox _txtLine1 = new(), _txtLine2 = new();
    readonly ComboBox _cmbPause = new();
    // stationsprofielen
    readonly ComboBox _cmbStation = new();
    readonly TextBox _txtStName = new();
    readonly NumericUpDown _numStDataset = new(), _numMpxPort = new();
    readonly ComboBox _cmbStMpx = new();
    readonly Button _btnStAdd = Btn("Nieuw (kopie)"), _btnStDel = Btn("Verwijderen");
    bool _switching;
    // TMC
    readonly TextBox _txtTmcHost = new(), _txtTmcGroups = new(), _txtTmcOda = new(), _txtTmcFile = new();
    readonly NumericUpDown _numTmcPort = new(), _numTmcSite = new(), _numTmcEnc = new(), _numTmcRepeats = new();
    readonly ComboBox _cmbTmcTransport = new(), _cmbTmcMode = new();
    readonly CheckBox _chkTmcConfirm = new(), _chkTmcUrgent = new(), _chkTmcAuto = new();
    readonly Button _btnTmcSend = Btn("Nu versturen"), _btnTmcClear = Btn("Buffer wissen"), _btnTmcOda = Btn("ODA-groepen versturen"), _btnTmcBrowse = Btn("…");
    readonly Label _lblTmcInfo = new();
    // RT+
    readonly CheckBox _chkRtPlus = new();
    readonly RtPlusService _rtp;
    // TA
    readonly CheckBox _chkTa = new(), _chkTaTp = new();
    readonly TextBox _txtTaWords = new();
    readonly NumericUpDown _numTaMax = new();
    readonly Label _lblTa = new();
    readonly TaService _ta;
    // NDW
    readonly CheckBox _chkNdw = new();
    readonly NumericUpDown _numNdwMax = new();
    readonly TextBox _txtNdwRoads = new();
    readonly Button _btnNdwFetch = Btn("NDW nu ophalen (voorbeeld)");
    // TMC-testgenerator
    readonly NumericUpDown _numGenEvent = new(), _numGenLoc = new(), _numGenExtent = new(), _numGenDur = new(), _numGenLtn = new(), _numGenSid = new();
    readonly ComboBox _cmbGenDir = new(), _cmbGenGap = new();
    readonly CheckBox _chkGenDiv = new(), _chkGenInt = new(), _chkGenNat = new(), _chkGenReg = new(), _chkGenUrb = new();
    readonly Button _btnGenAdd = Btn("Toevoegen aan berichten"), _btnGenOda = Btn("ODA-groepen invullen");
    readonly TmcService _tmc;
    // uitgangen
    readonly ListView _outputs = new();
    readonly Button _btnAdd = Btn("Toevoegen"), _btnEdit = Btn("Bewerken"), _btnToggle = Btn("Aan/uit"), _btnDel = Btn("Verwijderen");
    // bediening
    readonly Button _btnCredits = Btn("Credits"), _btnStart = Btn("Start");
    readonly RichTextBox _log = new();
    // achtergrond
    readonly CheckBox _chkWinStart = new(), _chkMinimized = new(), _chkAutoStart = new(), _chkCloseTray = new();
    NotifyIcon? _tray;
    ToolStripMenuItem? _miStartStop;
    Icon? _icoStopped, _icoLive, _icoFault;
    bool _startHidden, _exiting;
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "AirMeta", OldRunName = "DBL-Meta Bridge";

    public MainForm(bool startHidden = false)
    {
        Text = "AirMeta";
        AutoScaleDimensions = new SizeF(96F, 96F); AutoScaleMode = AutoScaleMode.Dpi;     // pixelmaten schalen mee met Windows-schaling
        BackColor = Bg; ForeColor = Fg;
        MinimumSize = new Size(820, 520); Size = new Size(1040, 680);
        StartPosition = FormStartPosition.CenterScreen;

        _spotify = new SpotifyService(_s);
        _engine = new BridgeEngine(_s, _spotify);
        _tmc = new TmcService(_s);
        _ta = new TaService(_s, _tmc.SetTaAsync);
        _rtp = new RtPlusService(_s, _tmc.SetRtPlusAsync);

        _startHidden = startHidden || _s.StartMinimized;
        _saveTimer = new System.Windows.Forms.Timer { Interval = 800 };
        _saveTimer.Tick += (_, _) => { _saveTimer!.Stop(); try { _s.Save(); } catch (Exception ex) { Logger.Write("ERR", $"Opslaan mislukt: {ex.Message}"); } };
        BuildUi();
        BuildTray();
        LoadToUi();
        WireEvents();
        _loading = false;
        ShowSourceRows();
        FillOutputs();
        UpdatePreview();
        RefreshState();
        Logger.Write("INFO", $"AirMeta gestart. Instellingen: {AppSettings.SettingsPath}");
        if (_spotify.IsAuthorized) _ = _spotify.RefreshAccountAsync(CancellationToken.None).ContinueWith(_ => UI(RefreshState));
        if (_s.StartWithWindows) SetWindowsStart(true);       // pad bijwerken als de EXE verplaatst is
        _ = Handle;                                            // handle aanmaken zodat events ook verborgen verwerkt worden
        BeginInvoke(new Action(Startup));
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // na DPI-schaling nooit groter dan het werkgebied van het scherm
        var wa = Screen.FromControl(this).WorkingArea;
        int w = Math.Min(Width, (int)(wa.Width * 0.92)), h = Math.Min(Height, (int)(wa.Height * 0.92));
        MinimumSize = new Size(Math.Min(MinimumSize.Width, w), Math.Min(MinimumSize.Height, h));
        Size = new Size(w, h);
        Location = new Point(wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - h) / 2);
    }

    // ================= achtergrond: tray, autostart =================
    protected override void SetVisibleCore(bool value) => base.SetVisibleCore(_startHidden ? false : value);

    void ShowFromTray()
    {
        _startHidden = false;
        Show(); WindowState = FormWindowState.Normal; Activate();
    }

    void Startup()
    {
        if (!_s.AutoStart) return;
        ApplyFromUi();
        if (_s.Source == SourceKind.File && string.IsNullOrWhiteSpace(_s.FilePath)) { Logger.Write("ERR", "Automatisch starten: geen bronbestand ingesteld."); return; }
        _ = StartBridgeAsync();
    }

    // ================= start/stop en stationswissel =================
    void StartServices() { _rtp.Start(); _tmc.Start(); _ta.Start(); }
    void StopServices() { _rtp.Stop(); _ta.Stop(); _tmc.Stop(); }

    StationProfile Station => _s.Stations[_s.ActiveStation];

    /// <summary>Dataset en MPX-ingang van het station kiezen en de encoder even de tijd geven, zodat de RT daarna in de juiste dataset komt.</summary>
    async Task<bool> SelectEncoderAsync(StationProfile st)
    {
        if (st.Dataset == 0 && st.MpxInput == 0) return true;
        if (st.Dataset > 0 && !await _tmc.SelectDataSetAsync(st.Dataset, CancellationToken.None)) return false;
        if (st.MpxInput > 0 && !await _tmc.SelectReferenceInputAsync(st.MpxInput, CancellationToken.None)) return false;
        await Task.Delay(500);
        return true;
    }

    async Task StartBridgeAsync()
    {
        if (_engine.Running || _switching) return;
        _switching = true; _btnStart.Enabled = false;
        try
        {
            if (!await SelectEncoderAsync(Station))
                Logger.Write("ERR", $"[Station] '{Station}' instellen in de encoder is mislukt: controleer dataset en MPX-ingang.");
            _rtp.Start(); _engine.Start(); _tmc.Start(); _ta.Start();
        }
        catch (Exception ex) { Logger.Write("ERR", $"Starten mislukt: {ex.Message}"); }
        finally { _switching = false; _btnStart.Enabled = true; RefreshState(); }
    }

    void StopBridge() { if (_switching) return; _engine.Stop(); StopServices(); RefreshState(); }

    /// <summary>Actief station wisselen. Staat de bridge gestopt, dan verandert er alleen iets in AirMeta (bewerken); er gaat niets de ether in.</summary>
    async Task SwitchStationAsync(int index)
    {
        if (_loading || _switching || index < 0 || index >= _s.Stations.Count || index == _s.ActiveStation) return;
        ApplyFromUi();
        var target = _s.Stations[index];
        _switching = true; _cmbStation.Enabled = false; _btnStart.Enabled = false;
        try
        {
            void Apply()
            {
                _s.ActiveStation = index; target.ApplyTo(_s);
                LoadStationToUi(); UpdatePreview();
                _saveTimer?.Stop(); _saveTimer?.Start();
            }
            if (!_engine.Running) Apply();
            else
            {
                StopServices();                                   // TA uit en RT+ weg uit de oude dataset
                bool ok = false;
                await _engine.SwitchAsync(async () => ok = await SelectEncoderAsync(target), () => { Apply(); StartServices(); }, CancellationToken.None);
                if (!ok)
                {
                    Logger.Write("ERR", $"[Station] wisselen naar '{target.Name}' mislukt; '{Station.Name}' blijft actief.");
                    StartServices();
                    // een deel kan al geschakeld zijn: de encoder terugzetten op het actieve station
                    await _engine.SwitchAsync(async () => { await SelectEncoderAsync(Station); return true; }, () => { }, CancellationToken.None);
                }
                else Logger.Write("INFO", $"Station: {target}");
            }
        }
        catch (Exception ex) { Logger.Write("ERR", $"[Station] wisselen mislukt: {ex.Message}"); }
        finally { _switching = false; _cmbStation.Enabled = true; _btnStart.Enabled = true; FillStations(); RefreshState(); }
    }

    void FillStations()
    {
        var was = _loading; _loading = true;
        _cmbStation.BeginUpdate(); _cmbStation.Items.Clear();
        foreach (var st in _s.Stations) _cmbStation.Items.Add(st.ToString());
        _cmbStation.SelectedIndex = _s.ActiveStation; _cmbStation.EndUpdate();
        _btnStDel.Enabled = _s.Stations.Count > 1;
        _loading = was;
    }

    void LoadStationToUi()
    {
        var was = _loading; _loading = true;
        _txtStName.Text = Station.Name; _numStDataset.Value = Math.Clamp(Station.Dataset, 0, 253); _cmbStMpx.SelectedIndex = Math.Clamp(Station.MpxInput, 0, 2);
        _txtPrefix.Text = _s.Prefix; _txtLine1.Text = _s.Line1; _txtLine2.Text = _s.Line2;
        _txtSlogans.Text = _s.Slogans.Replace("\n", "\r\n"); _txtEndText.Text = _s.EndText; _txtFallback.Text = _s.FallbackText;
        _loading = was;
    }

    static string ExePath => Environment.ProcessPath ?? "";
    static void SetWindowsStart(bool on)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey, true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
            if (on) k.SetValue(RunName, $"\"{ExePath}\" --background");
            else k.DeleteValue(RunName, false);
            k.DeleteValue(OldRunName, false);        // oude naam opruimen
        }
        catch (Exception ex) { Logger.Write("ERR", $"Starten met Windows instellen mislukt: {ex.Message}"); }
    }

    static Icon MakeIcon(Color c)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Color.Transparent);
            using var b = new SolidBrush(c); g.FillEllipse(b, 1, 1, 30, 30);
            using var f = new Font("Segoe UI", 17, FontStyle.Bold, GraphicsUnit.Pixel);
            g.DrawString("D", f, Brushes.Black, 8, 5);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    void BuildTray()
    {
        _icoStopped = MakeIcon(Color.FromArgb(0x8A, 0x90, 0xA2)); _icoLive = MakeIcon(Ok); _icoFault = MakeIcon(Bad);
        Icon = _icoStopped;
        var menu = new ContextMenuStrip();
        menu.Items.Add("Openen", null, (_, _) => ShowFromTray());
        _miStartStop = new ToolStripMenuItem("Start", null, (_, _) => { if (_engine.Running) StopBridge(); else { ApplyFromUi(); _ = StartBridgeAsync(); } });
        menu.Items.Add(_miStartStop);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Afsluiten", null, (_, _) => { _exiting = true; Close(); });
        _tray = new NotifyIcon { Icon = _icoStopped, Text = "AirMeta", ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => ShowFromTray();
    }

    void UpdateTray(Color? fault)
    {
        if (_tray is null) return;
        var ico = fault is not null ? _icoFault : !_engine.Running ? _icoStopped : _icoLive;
        if (ico is not null && _tray.Icon != ico) { _tray.Icon = ico; Icon = ico; }
        var cur = _engine.Current is { IsPlaying: true, HasMetadata: true } p ? $" · {p.Artist} - {p.Title}" : "";
        var t = $"AirMeta: {(_engine.Running ? "actief" : "gestopt")}{cur}";
        _tray.Text = t.Length > 63 ? t[..63] : t;      // NotifyIcon-limiet
        if (_miStartStop is not null) _miStartStop.Text = _engine.Running ? "Stop" : "Start";
    }

    // ================= UI opbouw =================
    static Button Btn(string t) => new()
    {
        Text = t, AutoSize = true, Padding = new Padding(14, 6, 14, 6), FlatStyle = FlatStyle.Flat, BackColor = BtnBg,
        ForeColor = Fg, Margin = new Padding(0, 4, 8, 4), UseVisualStyleBackColor = false, Cursor = Cursors.Hand,
    };

    // voorvertoning (verstuurt niets)
    readonly TextBox _simArtist = new(), _simTitle = new();
    readonly NumericUpDown _simDur = new();
    readonly ComboBox _simSpeed = new();
    readonly Button _simPlay = Btn("Afspelen"), _simTake = Btn("Huidige track overnemen");
    readonly Label _simRow1 = new(), _simRow2 = new(), _simClock = new(), _simInfo = new(), _simCmd = new();
    readonly ListView _simList = new();
    List<SimSegment> _simSegs = new();
    System.Windows.Forms.Timer? _simTimer;
    double _simT; bool _simRunning;

    readonly Label _lblPageTitle = new(), _lblOutSummary = new(), _lblDataDir = new();
    readonly List<Panel> _pages = new();
    readonly List<Button> _nav = new();
    System.Windows.Forms.Timer? _saveTimer;

    void BuildUi()
    {
        Font = new Font("Segoe UI", 10f);

        // ----- invoervelden: vlak en donker
        foreach (var tb in new[] { _txtLine1, _txtLine2, _txtClientId, _txtFile, _txtToken, _txtPrefix, _txtSep, _txtEndText, _txtSlogans, _txtFallback }) { tb.BackColor = Field; tb.ForeColor = Fg; tb.BorderStyle = BorderStyle.FixedSingle; }
        foreach (var tb in new[] { _txtTmcHost, _txtTmcGroups, _txtTmcOda, _txtTmcFile }) { tb.BackColor = Field; tb.ForeColor = Fg; tb.BorderStyle = BorderStyle.FixedSingle; }
        foreach (var n in new[] { _numTmcPort, _numTmcSite, _numTmcEnc, _numTmcRepeats }) { n.BackColor = Field; n.ForeColor = Fg; n.BorderStyle = BorderStyle.FixedSingle; }
        foreach (var c in new[] { _cmbTmcTransport, _cmbTmcMode }) { c.DropDownStyle = ComboBoxStyle.DropDownList; c.FlatStyle = FlatStyle.Flat; c.BackColor = Field; c.ForeColor = Fg; }
        _numTmcPort.Minimum = 0; _numTmcPort.Maximum = 65535; _numTmcSite.Minimum = 0; _numTmcSite.Maximum = 1023; _numTmcEnc.Minimum = 0; _numTmcEnc.Maximum = 63; _numTmcRepeats.Minimum = 1; _numTmcRepeats.Maximum = 15;
        _cmbTmcTransport.Items.AddRange(new object[] { "TCP", "UDP" });
        _cmbTmcMode.Items.AddRange(new object[] { "Cyclisch: de encoder herhaalt de berichten", "Eenmalig: elk bericht een aantal keer" });
        foreach (var tb in new[] { _txtTmcGroups, _txtTmcOda }) { tb.Multiline = true; tb.AcceptsReturn = true; tb.ScrollBars = ScrollBars.Vertical; tb.Font = new Font("Consolas", 10f); tb.WordWrap = false; }
        _txtTmcGroups.Height = 130; _txtTmcOda.Height = 64;
        _chkTmcConfirm.Text = "Verzenden toestaan (zonder dit stuurt AirMeta geen TMC)"; _chkTmcUrgent.Text = "Extreem urgent"; _chkTmcAuto.Text = "Bij Start de berichten automatisch naar de encoder sturen";
        foreach (var c in new[] { _chkTmcConfirm, _chkTmcUrgent, _chkTmcAuto }) { c.AutoSize = true; c.ForeColor = Fg; c.Margin = new Padding(0, 4, 0, 4); }
        foreach (var n in new[] { _numGenEvent, _numGenLoc, _numGenExtent, _numGenDur, _numGenLtn, _numGenSid }) { n.BackColor = Field; n.ForeColor = Fg; n.BorderStyle = BorderStyle.FixedSingle; }
        foreach (var c in new[] { _cmbGenDir, _cmbGenGap }) { c.DropDownStyle = ComboBoxStyle.DropDownList; c.FlatStyle = FlatStyle.Flat; c.BackColor = Field; c.ForeColor = Fg; }
        _numGenEvent.Minimum = 1; _numGenEvent.Maximum = 2047; _numGenEvent.Value = 101; _numGenLoc.Minimum = 0; _numGenLoc.Maximum = 65535; _numGenExtent.Maximum = 7; _numGenDur.Maximum = 7;
        _numGenLtn.Minimum = 1; _numGenLtn.Maximum = 63; _numGenSid.Maximum = 63;
        _cmbGenDir.Items.AddRange(new object[] { "Positief", "Negatief" }); _cmbGenDir.SelectedIndex = 0;
        _cmbGenGap.Items.AddRange(new object[] { "3 groepen", "5 groepen", "8 groepen", "11 groepen" }); _cmbGenGap.SelectedIndex = 0;
        _chkGenDiv.Text = "Omleiding geadviseerd"; _chkGenInt.Text = "Internationaal"; _chkGenNat.Text = "Nationaal"; _chkGenReg.Text = "Regionaal"; _chkGenUrb.Text = "Stedelijk"; _chkGenNat.Checked = true; _chkGenReg.Checked = true;
        foreach (var c in new[] { _chkGenDiv, _chkGenInt, _chkGenNat, _chkGenReg, _chkGenUrb }) { c.AutoSize = true; c.ForeColor = Fg; c.Margin = new Padding(0, 4, 12, 4); }
        _cmbStation.DropDownStyle = ComboBoxStyle.DropDownList; _cmbStation.FlatStyle = FlatStyle.Flat; _cmbStation.BackColor = Field; _cmbStation.ForeColor = Fg;
        _cmbStMpx.DropDownStyle = ComboBoxStyle.DropDownList; _cmbStMpx.FlatStyle = FlatStyle.Flat; _cmbStMpx.BackColor = Field; _cmbStMpx.ForeColor = Fg;
        _cmbStMpx.Items.AddRange(new object[] { "Niet schakelen", "MPX Input 1", "MPX Input 2" });
        _txtStName.BackColor = Field; _txtStName.ForeColor = Fg; _txtStName.BorderStyle = BorderStyle.FixedSingle;
        _numMpxPort.BackColor = Field; _numMpxPort.ForeColor = Fg; _numMpxPort.BorderStyle = BorderStyle.FixedSingle; _numMpxPort.Minimum = 1; _numMpxPort.Maximum = 65535;
        _numStDataset.BackColor = Field; _numStDataset.ForeColor = Fg; _numStDataset.BorderStyle = BorderStyle.FixedSingle; _numStDataset.Maximum = 253;
        _txtNdwRoads.BackColor = Field; _txtNdwRoads.ForeColor = Fg; _txtNdwRoads.BorderStyle = BorderStyle.FixedSingle;
        _numNdwMax.BackColor = Field; _numNdwMax.ForeColor = Fg; _numNdwMax.BorderStyle = BorderStyle.FixedSingle; _numNdwMax.Minimum = 1; _numNdwMax.Maximum = 200;
        _chkNdw.Text = "Bij Start: actuele NDW-meldingen elke minuut versturen (vervangt de lijst en het bronbestand)"; _chkNdw.AutoSize = true; _chkNdw.ForeColor = Fg;
        _txtTaWords.BackColor = Field; _txtTaWords.ForeColor = Fg; _txtTaWords.BorderStyle = BorderStyle.FixedSingle;
        _numTaMax.BackColor = Field; _numTaMax.ForeColor = Fg; _numTaMax.BorderStyle = BorderStyle.FixedSingle; _numTaMax.Minimum = 10; _numTaMax.Maximum = 900;
        _chkTa.Text = "TA automatisch aan zetten bij een trefwoord in de playout"; _chkTaTp.Text = "TP aan (nodig om TA te laten werken)";
        foreach (var c in new[] { _chkTa, _chkTaTp }) { c.AutoSize = true; c.ForeColor = Fg; c.Margin = new Padding(0, 4, 0, 4); }
        _lblTa.AutoSize = true; _lblTa.ForeColor = Dim; _lblTa.Text = "TA uit";
        _lblTmcInfo.AutoSize = true; _lblTmcInfo.ForeColor = Dim; _lblTmcInfo.MaximumSize = new Size(640, 0);
        foreach (var n in new[] { _numPoll, _numHttpPort, _numNetPort, _numTrackSec, _numSloganSec, _numLine2Sec, _numEndSec, _numStartDelay }) { n.BackColor = Field; n.ForeColor = Fg; n.BorderStyle = BorderStyle.FixedSingle; }
        foreach (var c in new[] { _cmbSource, _cmbPause }) { c.DropDownStyle = ComboBoxStyle.DropDownList; c.FlatStyle = FlatStyle.Flat; c.BackColor = Field; c.ForeColor = Fg; }
        _numPoll.Minimum = 2; _numPoll.Maximum = 120;
        _numHttpPort.Minimum = 1; _numHttpPort.Maximum = 65535; _numNetPort.Minimum = 1; _numNetPort.Maximum = 65535;
        _numTrackSec.Minimum = 5; _numTrackSec.Maximum = 3600; _numSloganSec.Minimum = 5; _numSloganSec.Maximum = 3600; _numLine2Sec.Minimum = 5; _numLine2Sec.Maximum = 3600;
        _numEndSec.Minimum = 0; _numEndSec.Maximum = 120; _numStartDelay.Minimum = 0; _numStartDelay.Maximum = 60;
        _txtSlogans.Multiline = true; _txtSlogans.Height = 72; _txtSlogans.AcceptsReturn = true; _txtSlogans.ScrollBars = ScrollBars.Vertical;
        _cmbSource.Items.AddRange(new object[] { "Spotify", "Bestand (playout-export)", "HTTP-endpoint", "Netwerk (TCP/UDP tekst)" });
        _cmbPause.Items.AddRange(new object[] { "Niets sturen (encoder houdt laatste RT)", "Wis-commando sturen (terug naar vaste RT)", "Vaste fallbacktekst sturen" });
        _chkRotate.Text = "Wissel de track-RT af met slogans"; _chkTwoLine.Text = "Twee regels (2 × 32 tekens)"; _chkListenAll.Text = "Luister op alle netwerkinterfaces (anders alleen lokaal)";
        _chkWinStart.Text = "Starten met Windows (verborgen)"; _chkMinimized.Text = "Verborgen starten in het systeemvak";
        _chkAutoStart.Text = "Automatisch starten bij openen"; _chkCloseTray.Text = "Sluiten en minimaliseren verbergt naar het systeemvak";
        foreach (var c in new[] { _chkTwoLine, _chkRotate, _chkListenAll, _chkWinStart, _chkMinimized, _chkAutoStart, _chkCloseTray }) { c.AutoSize = true; c.ForeColor = Fg; c.Margin = new Padding(0, 4, 0, 4); }

        _lblArtist.Font = new Font("Segoe UI", 15f, FontStyle.Bold); _lblTitle.Font = new Font("Segoe UI", 12f);
        _lblArtist.Text = "–"; _lblTitle.Text = " ";
        _lblPlay.ForeColor = Dim; _lblDataDir.ForeColor = Dim; _lblOutSummary.ForeColor = Fg; _lblOutSummary.Font = new Font("Segoe UI", 10f);
        _lblLastSent.Font = new Font("Consolas", 12f, FontStyle.Bold); _lblPreview.Font = new Font("Consolas", 11f, FontStyle.Bold);
        foreach (var l in new[] { _lblArtist, _lblTitle, _lblPlay, _lblAccount, _lblPreview, _lblLastSent, _lblOutSummary, _lblDataDir }) { l.AutoSize = true; l.UseMnemonic = false; l.MaximumSize = new Size(560, 0); l.Margin = new Padding(0, 2, 0, 2); }

        _outputs.View = View.Details; _outputs.FullRowSelect = true; _outputs.CheckBoxes = false; _outputs.HideSelection = false; _outputs.MultiSelect = false;
        _outputs.BackColor = Field; _outputs.ForeColor = Fg; _outputs.BorderStyle = BorderStyle.None; _outputs.Height = 200; _outputs.Dock = DockStyle.Top;
        _outputs.Columns.Add("Naam", 120); _outputs.Columns.Add("Doel", 170); _outputs.Columns.Add("Actief", 70); _outputs.Columns.Add("Status", 100); _outputs.Columns.Add("Protocol", 110);
        _outputs.Resize += (_, _) => ResizeOutputColumns();

        _log.Dock = DockStyle.Fill; _log.ReadOnly = true; _log.BackColor = Color.FromArgb(0x0C, 0x0E, 0x12); _log.ForeColor = Fg;
        _log.BorderStyle = BorderStyle.None; _log.Font = new Font("Consolas", 9.5f); _log.WordWrap = false; _log.HideSelection = false;

        // ----- pagina's
        _pages.Add(OverviewPage()); _pages.Add(SourcePage()); _pages.Add(OutputsPage()); _pages.Add(RadioTextPage()); _pages.Add(TmcPage()); _pages.Add(PreviewPage()); _pages.Add(SystemPage());
        var titles = new[] { "Overzicht", "Bron", "Uitgangen", "RadioText", "TMC", "Voorvertoning", "Systeem" };

        var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24, 8, 24, 20), BackColor = Bg };
        foreach (var pg in _pages) { pg.Visible = false; content.Controls.Add(pg); }

        // ----- zijbalk (tabel: breedte volgt de inhoud, Credits onderaan)
        var side = new TableLayoutPanel { Dock = DockStyle.Left, AutoSize = true, ColumnCount = 1, BackColor = Panel, Padding = new Padding(0, 0, 0, 16), MinimumSize = new Size(190, 0) };
        side.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var logo = new Label { Text = "AirMeta", Font = new Font("Segoe UI Black", 16f), ForeColor = Accent, AutoSize = true, Margin = new Padding(18, 18, 18, 14) };
        side.Controls.Add(logo);
        for (int i = 0; i < titles.Length; i++)
        {
            int idx = i;
            var b = new Button { Text = "   " + titles[i], Dock = DockStyle.Fill, AutoSize = true, MinimumSize = new Size(190, 44), FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleLeft, BackColor = Panel, ForeColor = Dim, Cursor = Cursors.Hand, UseVisualStyleBackColor = false, Margin = new Padding(0) };
            b.FlatAppearance.BorderSize = 0; b.FlatAppearance.MouseOverBackColor = Field; b.FlatAppearance.MouseDownBackColor = Field;
            b.Click += (_, _) => ShowPage(idx);
            side.Controls.Add(b); _nav.Add(b);
        }
        var spacer = new Panel { Dock = DockStyle.Fill, Height = 8 };
        side.Controls.Add(spacer); side.RowStyles.Clear();
        for (int i = 0; i < titles.Length + 1; i++) side.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        side.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _btnCredits.Dock = DockStyle.Fill; _btnCredits.Margin = new Padding(0); _btnCredits.AutoSize = true; _btnCredits.MinimumSize = new Size(190, 40);
        _btnCredits.BackColor = Panel; _btnCredits.ForeColor = Dim; _btnCredits.FlatAppearance.BorderSize = 0; _btnCredits.TextAlign = ContentAlignment.MiddleLeft; _btnCredits.Text = "   Credits";
        side.Controls.Add(_btnCredits); side.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // ----- bovenbalk: paginatitel, status, start/stop
        var top = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, Padding = new Padding(24, 14, 24, 6), BackColor = Bg };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _lblPageTitle.Font = new Font("Segoe UI Semibold", 18f); _lblPageTitle.AutoSize = true; _lblPageTitle.Anchor = AnchorStyles.Left;
        _lblEnc.AutoSize = true; _lblEnc.Font = new Font("Segoe UI Semibold", 10f); _lblEnc.Anchor = AnchorStyles.Right; _lblEnc.Margin = new Padding(0, 0, 18, 0);
        _lblMode.AutoSize = true; _lblMode.Font = new Font("Segoe UI Semibold", 10f); _lblMode.Anchor = AnchorStyles.Right; _lblMode.Margin = new Padding(0, 0, 18, 0);
        _btnStart.Font = new Font("Segoe UI Semibold", 10.5f); _btnStart.Margin = new Padding(0); _btnStart.MinimumSize = new Size(110, 0); _btnStart.Anchor = AnchorStyles.Right;
        top.Controls.Add(_lblPageTitle, 0, 0); top.Controls.Add(_lblEnc, 1, 0); top.Controls.Add(_lblMode, 2, 0); top.Controls.Add(_btnStart, 3, 0);

        Controls.Add(content); Controls.Add(top); Controls.Add(side);     // volgorde bepaalt docking (zijbalk eerst)
        _pageTitles = titles;
        ShowPage(0);
    }

    string[] _pageTitles = Array.Empty<string>();

    void ShowPage(int i)
    {
        for (int k = 0; k < _pages.Count; k++)
        {
            _pages[k].Visible = k == i;
            _nav[k].BackColor = k == i ? Field : Panel; _nav[k].ForeColor = k == i ? Accent : Dim;
        }
        _lblPageTitle.Text = _pageTitles[i];
        if (_pageTitles[i] == "Voorvertoning") RebuildSim(); else if (_simRunning) StopSim();
    }

    // ----- bouwstenen
    static TableLayoutPanel Stack()
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return t;
    }

    Control Card(string heading, Control inner)
    {
        var c = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, BackColor = Panel, Padding = new Padding(18, 14, 18, 14), Margin = new Padding(0, 0, 0, 14) };
        c.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        c.Controls.Add(new Label { Text = heading.ToUpperInvariant(), ForeColor = Dim, Font = new Font("Segoe UI Semibold", 8.5f), AutoSize = true, Margin = new Padding(0, 0, 0, 8) });
        inner.Dock = DockStyle.Top; c.Controls.Add(inner);
        return c;
    }

    static Panel ScrollPage(params Control[] cards)
    {
        var p = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        var st = Stack(); foreach (var c in cards) st.Controls.Add(c);
        p.Controls.Add(st); return p;
    }

    static TableLayoutPanel Rows()
    {
        var t = new TableLayoutPanel { AutoSize = true, ColumnCount = 2 };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        return t;
    }

    static Control Row(TableLayoutPanel t, string label, Control c, int width = 0)
    {
        var l = new Label { Text = label, AutoSize = true, ForeColor = Dim, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 24, 6), MinimumSize = new Size(190, 0) };
        c.Anchor = AnchorStyles.Left; c.Margin = new Padding(0, 4, 0, 4);
        if (width > 0 && c is not Label) c.Width = width;
        int r = t.RowCount++; t.Controls.Add(l, 0, r); t.Controls.Add(c, 1, r);
        return l;
    }

    static void Wide(TableLayoutPanel t, Control c) { int r = t.RowCount++; t.Controls.Add(c, 0, r); t.SetColumnSpan(c, 2); }
    static Label Hint(string text) => new() { Text = text, ForeColor = Color.FromArgb(0x8A, 0x90, 0xA2), AutoSize = true, MaximumSize = new Size(640, 0), Margin = new Padding(0, 8, 0, 0) };

    // ----- pagina's
    Panel OverviewPage()
    {
        var p = new Panel { Dock = DockStyle.Fill };
        var now = new TableLayoutPanel { AutoSize = true, ColumnCount = 1 };
        now.Controls.Add(_lblPlay); now.Controls.Add(_lblArtist); now.Controls.Add(_lblTitle);

        var right = new TableLayoutPanel { AutoSize = true, ColumnCount = 1 };
        right.Controls.Add(new Label { Text = "Wordt verzonden", ForeColor = Dim, AutoSize = true });
        right.Controls.Add(_lblLastSent);
        right.Controls.Add(new Label { Text = "Uitgangen", ForeColor = Dim, AutoSize = true, Margin = new Padding(0, 10, 0, 0) });
        right.Controls.Add(_lblOutSummary);

        var row = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var c1 = Card("Nu aan het spelen", now); var c2 = Card("RadioText en uitgangen", right);
        c1.Dock = DockStyle.Fill; c2.Dock = DockStyle.Fill; c1.Margin = new Padding(0, 0, 7, 14); c2.Margin = new Padding(7, 0, 0, 14);
        row.Controls.Add(c1, 0, 0); row.Controls.Add(c2, 1, 0);

        var logCard = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.FromArgb(0x0C, 0x0E, 0x12), Padding = new Padding(14, 10, 14, 10), MinimumSize = new Size(0, 120) };
        logCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        logCard.RowStyles.Add(new RowStyle(SizeType.AutoSize)); logCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        logCard.Controls.Add(new Label { Text = "LOGBOEK", ForeColor = Dim, Font = new Font("Segoe UI Semibold", 8.5f), AutoSize = true, Margin = new Padding(0, 0, 0, 6) });
        logCard.Controls.Add(_log);
        var pick = Rows();
        Row(pick, "Station", _cmbStation, 360);
        var c0 = Card("Station", pick); c0.Dock = DockStyle.Top;
        p.Controls.Add(logCard); p.Controls.Add(row); p.Controls.Add(c0);        // van boven: station, rij; log vult de rest
        return p;
    }

    Panel SourcePage()
    {
        var t = Rows();
        Row(t, "Bron", _cmbSource, 320);
        Src(t, "Client ID", _txtClientId, 360, SourceKind.Spotify);
        Src(t, "Account", _lblAccount, 0, SourceKind.Spotify);
        Src(t, "Poll-interval (s)", _numPoll, 90, SourceKind.Spotify);
        Src(t, "", _btnSpotify, 0, SourceKind.Spotify);
        var file = new TableLayoutPanel { AutoSize = true, ColumnCount = 2 };
        file.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); file.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _txtFile.Width = 360; _txtFile.Margin = new Padding(0, 4, 8, 4); file.Controls.Add(_txtFile, 0, 0); file.Controls.Add(_btnBrowse, 1, 0);
        Src(t, "Bestand", file, 0, SourceKind.File);
        Src(t, "HTTP-poort", _numHttpPort, 90, SourceKind.Http);
        Src(t, "Token (optioneel)", _txtToken, 240, SourceKind.Http);
        Src(t, "Poort (TCP + UDP)", _numNetPort, 90, SourceKind.Network);
        Src(t, "", _chkListenAll, 0, SourceKind.Http, SourceKind.Network);
        return ScrollPage(Card("Bron", t));
    }

    void Src(TableLayoutPanel t, string label, Control c, int width, params SourceKind[] kinds)
    {
        var l = Row(t, label, c, width);
        _srcRows.Add((kinds, new[] { l, c }));
    }

    Panel OutputsPage()
    {
        var inner = new TableLayoutPanel { AutoSize = true, ColumnCount = 1 };
        inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _outputs.Dock = DockStyle.None; _outputs.Anchor = AnchorStyles.Left | AnchorStyles.Right; _outputs.Width = 760;
        var f = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 10, 0, 0) };
        f.Controls.AddRange(new Control[] { _btnAdd, _btnEdit, _btnToggle, _btnDel });
        inner.Controls.Add(_outputs); inner.Controls.Add(f);
        inner.Controls.Add(Hint("Een uitgang verstuurt als hij actief is én bij Bewerken 'Protocol bevestigd' is aangevinkt. Dubbelklik om te bewerken."));
        return ScrollPage(Card("Encoders en zenders", inner));
    }

    Panel RadioTextPage()
    {
        var build = Rows();
        Row(build, "Prefix", _txtPrefix, 260); Row(build, "Scheidingsteken", _txtSep, 120);
        Wide(build, _chkTwoLine);
        Row(build, "Regel 1", _txtLine1, 300); Row(build, "Regel 2", _txtLine2, 300);
        build.Controls.Add(Hint("Twee regels: regel 1 = {artist} - {title} (blijft staan), regel 2 = vaste tekst of, met Rotatie aan, de slogans (wisselen om de 'Slogan tonen' seconden). Past regel 1 niet binnen 32 tekens, dan loopt hij over beide regels en is er geen slogan te zien. In eigen tekst en fallback scheid je de regels met |."), 0, build.RowCount++);
        build.SetColumnSpan(build.GetControlFromPosition(0, build.RowCount - 1)!, 2);
        Row(build, "Voorbeeld", _lblPreview);
        _chkRtPlus.Text = "RT+ meesturen (artiest en titel als aparte velden)"; _chkRtPlus.AutoSize = true; _chkRtPlus.ForeColor = Fg;
        Wide(build, _chkRtPlus);
        build.Controls.Add(Hint("RT+ gaat via UECP: vul IP en UECP-poort in op de pagina TMC en zet 3A en 11A in de groepsvolgorde van de encoder. Werkt met een commando-template die {text} ongewijzigd verstuurt."), 0, build.RowCount++);
        build.SetColumnSpan(build.GetControlFromPosition(0, build.RowCount - 1)!, 2);

        var end = Rows();
        Row(end, "Eigen tekst", _txtEndText, 360);
        Row(end, "Terugschakelen (s voor einde)", _numEndSec, 90);
        Row(end, "Nieuwe track pas na (s)", _numStartDelay, 90);
        end.Controls.Add(Hint("Seconden voor het einde van de plaat gaat de RT terug naar de eigen tekst; 0 = uit. Werkt alleen bij bronnen die de duur kennen (Spotify)."), 0, end.RowCount++);
        end.SetColumnSpan(end.GetControlFromPosition(0, end.RowCount - 1)!, 2);

        var rot = Rows();
        Wide(rot, _chkRotate);
        Row(rot, "Track tonen (s)", _numTrackSec, 90); Row(rot, "Slogan tonen (s)", _numSloganSec, 90);
        Row(rot, "Regel 2 wisselen (s)", _numLine2Sec, 90);
        rot.Controls.Add(Hint("Track en slogan tonen gelden voor één regel RT. Staat Twee regels aan, dan blijft regel 1 de track en wisselt regel 2 om de 'Regel 2 wisselen' seconden."), 0, rot.RowCount++);
        rot.SetColumnSpan(rot.GetControlFromPosition(0, rot.RowCount - 1)!, 2);
        Row(rot, "Slogans (1 per regel)", _txtSlogans, 360);

        var pause = Rows();
        Row(pause, "Bij pauze of leeg", _cmbPause, 360); Row(pause, "Fallbacktekst", _txtFallback, 360);

        var st = Rows();
        Row(st, "Naam", _txtStName, 260); Row(st, "Dataset encoder (0 = niet)", _numStDataset, 90); Row(st, "MPX-ingang encoder", _cmbStMpx, 200);
        var sb = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        sb.Controls.AddRange(new Control[] { _btnStAdd, _btnStDel });
        Wide(st, sb);
        st.Controls.Add(Hint("Een station bewaart de dataset, MPX-ingang, prefix, regel 1 en 2, slogans, eigen tekst en fallback. Kies het station op Overzicht. Loopt de bridge, dan schakelt de encoder direct mee (via de UECP-poort op de pagina TMC); staat hij gestopt, dan bewerk je alleen. PI, PS, PTY, AF en de groepsvolgorde horen bij de dataset in de encoder zelf (ARCOS Config)."), 0, st.RowCount++);
        st.SetColumnSpan(st.GetControlFromPosition(0, st.RowCount - 1)!, 2);

        return ScrollPage(Card("Station (teksten op deze pagina horen hierbij)", st), Card("Opbouw", build), Card("Einde van de plaat", end), Card("Rotatie", rot), Card("Pauze", pause));
    }

    Panel TmcPage()
    {
        var conn = Rows();
        Row(conn, "IP-adres encoder", _txtTmcHost, 220); Row(conn, "UECP-poort", _numTmcPort, 90); Row(conn, "Configuratiepoort (MPX-ingang)", _numMpxPort, 90); Row(conn, "Transport", _cmbTmcTransport, 90);
        Row(conn, "Site-adres (0 = alle)", _numTmcSite, 90); Row(conn, "Encoder-adres (0 = alle)", _numTmcEnc, 90);
        Wide(conn, _chkTmcConfirm);
        conn.Controls.Add(Hint("TMC gaat via een UECP-poort van de encoder, niet via Port AS (dat is de ASCII-poort van RadioText). Volgens de 2wcom-datasheet accepteert de encoder UECP op vier IP-poorten: stel in ARCOS Config een van de extra poorten in en vul die hier in. Welke poort dat is en of die TCP of UDP gebruikt, hangt van jouw instelling af."), 0, conn.RowCount++);
        conn.SetColumnSpan(conn.GetControlFromPosition(0, conn.RowCount - 1)!, 2);

        var msg = Rows();
        Row(msg, "Verzendwijze", _cmbTmcMode, 320); Row(msg, "Aantal transmissies", _numTmcRepeats, 90); Wide(msg, _chkTmcUrgent);
        Row(msg, "Berichten (8A-groepen)", _txtTmcGroups, 420);
        var file = new TableLayoutPanel { AutoSize = true, ColumnCount = 2 };
        file.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); file.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _txtTmcFile.Width = 340; _txtTmcFile.Margin = new Padding(0, 4, 8, 4); file.Controls.Add(_txtTmcFile, 0, 0); file.Controls.Add(_btnTmcBrowse, 1, 0);
        Row(msg, "Bronbestand (optioneel)", file);
        Wide(msg, _chkTmcAuto);
        msg.Controls.Add(Hint("Eén bericht per regel: blok 2 (5 bits), blok 3 en blok 4 in hex, bijvoorbeeld '8A: 07 C801 4689' (# begint commentaar). AirMeta stelt TMC-berichten niet zelf samen: die komen van je TMC-dataprovider. Met een bronbestand worden wijzigingen elke 5 seconden doorgestuurd, een leeg bestand maakt de buffer leeg. Cyclisch vervangt de hele lijst in de encoder."), 0, msg.RowCount++);
        msg.SetColumnSpan(msg.GetControlFromPosition(0, msg.RowCount - 1)!, 2);

        var ta = Rows();
        Wide(ta, _chkTa); Row(ta, "Trefwoorden", _txtTaWords, 420); Row(ta, "Maximaal aan (s)", _numTaMax, 90); Wide(ta, _chkTaTp); Row(ta, "Stand", _lblTa);
        ta.Controls.Add(Hint("Staat een trefwoord als heel woord in artiest of titel, dan gaat TA aan; bij het volgende item, pauze of Stop weer uit. Gebruikt de UECP-verbinding hierboven en werkt alleen als de bridge gestart is. Let op: ook een liedje met zo'n woord zet TA aan."), 0, ta.RowCount++);
        ta.SetColumnSpan(ta.GetControlFromPosition(0, ta.RowCount - 1)!, 2);

        var ndw = Rows();
        Row(ndw, "Alleen deze wegen", _txtNdwRoads, 260); Row(ndw, "Maximaal aantal", _numNdwMax, 90);
        Wide(ndw, _chkNdw); Wide(ndw, _btnNdwFetch);
        ndw.Controls.Add(Hint("Open data van NDW (CC0). Leeg wegenveld = heel Nederland; bijvoorbeeld 'A12, A4'. De locatiecodes komen uit de melding (VILD), de gebeurteniscode en omvang worden afgeleid en zijn een benadering. Alleen voor het testen van ontvangers. De eerste keer wordt de VILD-tabel (ongeveer 40 MB) gedownload."), 0, ndw.RowCount++);
        ndw.SetColumnSpan(ndw.GetControlFromPosition(0, ndw.RowCount - 1)!, 2);

        var gen = Rows();
        Row(gen, "Gebeurteniscode (1-2047)", _numGenEvent, 90); Row(gen, "Locatiecode", _numGenLoc, 90); Row(gen, "Richting", _cmbGenDir, 120);
        Row(gen, "Omvang (0-7)", _numGenExtent, 90); Row(gen, "Duur (0-7)", _numGenDur, 90); Wide(gen, _chkGenDiv); Wide(gen, _btnGenAdd);
        gen.Controls.Add(Hint("Voor het testen van ontvangers. Maakt één 8A-groep (geen meergroepsberichten, geen versleuteling). De ontvanger toont een plaatsnaam alleen als de locatiecode in zijn eigen locatietabel met hetzelfde LTN staat. Gebruik testsignalen alleen via kabel of in een afgeschermde opstelling, niet via een antenne."), 0, gen.RowCount++);
        gen.SetColumnSpan(gen.GetControlFromPosition(0, gen.RowCount - 1)!, 2);

        var sys = Rows();
        Row(sys, "Locatietabel (LTN)", _numGenLtn, 90); Row(sys, "Service-ID (SID)", _numGenSid, 90); Row(sys, "Tussenruimte", _cmbGenGap, 140);
        var scope = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        scope.Controls.AddRange(new Control[] { _chkGenInt, _chkGenNat, _chkGenReg, _chkGenUrb });
        Row(sys, "Bereik", scope); Wide(sys, _btnGenOda);

        var oda = Rows();
        Row(oda, "ODA-groepen", _txtTmcOda, 420);
        oda.Controls.Add(Hint("Optioneel. Alleen nodig als de encoder de TMC-aankondiging (groep 3A met de TMC-AID) niet zelf uitzendt. Eén groep per regel: type, blok 2, blok 3, blok 4, bijvoorbeeld '3A: 10 0646 CD46'. De waarden komen van je TMC-dienst. De groep moet ook in de groepsvolgorde van de encoder staan."), 0, oda.RowCount++);
        oda.SetColumnSpan(oda.GetControlFromPosition(0, oda.RowCount - 1)!, 2);

        var act = new TableLayoutPanel { AutoSize = true, ColumnCount = 1 };
        var f = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(640, 0) };
        f.Controls.AddRange(new Control[] { _btnTmcSend, _btnTmcClear, _btnTmcOda });
        act.Controls.Add(f); act.Controls.Add(_lblTmcInfo);
        return ScrollPage(Card("Verbinding met de encoder (UECP)", conn), Card("Verkeersbericht (TA)", ta), Card("Echte meldingen (NDW)", ndw), Card("Testbericht samenstellen", gen), Card("TMC-berichten", msg), Card("Systeemgroepen 3A", sys), Card("ODA-groepen", oda), Card("Acties", act));
    }

    Panel PreviewPage()
    {
        foreach (var tb in new[] { _simArtist, _simTitle }) { tb.BackColor = Field; tb.ForeColor = Fg; tb.BorderStyle = BorderStyle.FixedSingle; }
        _simDur.BackColor = Field; _simDur.ForeColor = Fg; _simDur.Minimum = 10; _simDur.Maximum = 1800; _simDur.Value = 200;
        _simSpeed.DropDownStyle = ComboBoxStyle.DropDownList; _simSpeed.FlatStyle = FlatStyle.Flat; _simSpeed.BackColor = Field; _simSpeed.ForeColor = Fg;
        _simSpeed.Items.AddRange(new object[] { "1× (realtime)", "5×", "10×", "30×" }); _simSpeed.SelectedIndex = 1;
        _simArtist.Text = "Daft Punk"; _simTitle.Text = "One More Time";

        var test = Rows();
        Row(test, "Artiest", _simArtist, 300); Row(test, "Titel", _simTitle, 300); Row(test, "Duur (s)", _simDur, 90); Row(test, "Snelheid", _simSpeed, 140);
        var fl = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
        fl.Controls.AddRange(new Control[] { _simPlay, _simTake });
        Wide(test, fl);
        test.Controls.Add(Hint("Dit is een voorvertoning met de huidige instellingen. Er wordt niets naar een uitgang gestuurd."), 0, test.RowCount++);
        test.SetColumnSpan(test.GetControlFromPosition(0, test.RowCount - 1)!, 2);

        var lcd = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, BackColor = Color.FromArgb(0x0B, 0x1A, 0x16), Padding = new Padding(18, 12, 18, 12), Margin = new Padding(0, 0, 0, 6) };
        _simInfo.UseMnemonic = false; _simCmd.UseMnemonic = false;
        foreach (var l in new[] { _simRow1, _simRow2 })
        {
            l.UseMnemonic = false;
            l.Font = new Font("Consolas", 18f, FontStyle.Bold); l.ForeColor = Color.FromArgb(0x7B, 0xF3, 0xC0); l.AutoSize = true; l.Margin = new Padding(0);
            l.UseCompatibleTextRendering = false; lcd.Controls.Add(l);
        }
        _simRow1.Text = " "; _simRow2.Text = " ";
        _simInfo.ForeColor = Accent; _simInfo.AutoSize = true; _simInfo.Font = new Font("Segoe UI Semibold", 10f);
        _simClock.ForeColor = Dim; _simClock.AutoSize = true;
        _simCmd.ForeColor = Dim; _simCmd.AutoSize = true; _simCmd.Font = new Font("Consolas", 9.5f); _simCmd.MaximumSize = new Size(700, 0);
        var disp = new TableLayoutPanel { AutoSize = true, ColumnCount = 1 };
        disp.Controls.Add(lcd); disp.Controls.Add(_simInfo); disp.Controls.Add(_simClock); disp.Controls.Add(_simCmd);

        _simList.View = View.Details; _simList.FullRowSelect = true; _simList.HideSelection = false; _simList.MultiSelect = false;
        _simList.BackColor = Field; _simList.ForeColor = Fg; _simList.BorderStyle = BorderStyle.None; _simList.Height = 230; _simList.Width = 760;
        _simList.Columns.Add("Tijd", 90); _simList.Columns.Add("Wat", 110); _simList.Columns.Add("Uitgezonden tekst", 330); _simList.Columns.Add("Commando", 230);
        _simList.Resize += (_, _) =>
        {
            int w = _simList.ClientSize.Width - 4; if (w < 300) return;
            _simList.Columns[0].Width = w * 12 / 100; _simList.Columns[1].Width = w * 16 / 100; _simList.Columns[2].Width = w * 40 / 100; _simList.Columns[3].Width = w - _simList.Columns[0].Width - _simList.Columns[1].Width - _simList.Columns[2].Width;
        };
        _simList.SelectedIndexChanged += (_, _) =>
        {
            if (_simRunning || _simList.SelectedIndices.Count == 0) return;
            ShowSimSegment(_simSegs[_simList.SelectedIndices[0]], _simSegs[_simList.SelectedIndices[0]].Start);
        };

        _simTimer = new System.Windows.Forms.Timer { Interval = 100 };
        _simTimer.Tick += (_, _) => SimTick();
        _simPlay.Click += (_, _) => { if (_simRunning) StopSim(); else StartSim(); };
        _simTake.Click += (_, _) =>
        {
            var pb = _engine.Current;
            if (pb is not { IsPlaying: true, HasMetadata: true }) { _simInfo.Text = "Geen track actief om over te nemen."; return; }
            _simArtist.Text = pb.Artist; _simTitle.Text = pb.Title;
            if (pb.DurationMs > 0) _simDur.Value = Math.Clamp(pb.DurationMs / 1000, 10, 1800);
        };
        foreach (var c in new Control[] { _simArtist, _simTitle }) c.TextChanged += (_, _) => RebuildSim();
        _simDur.ValueChanged += (_, _) => RebuildSim();

        return ScrollPage(Card("Testnummer", test), Card("Radio-display", disp), Card("Tijdlijn van dit nummer", _simList));
    }

    OutputProfile? SimProfile() => _s.Outputs.FirstOrDefault(o => o.Enabled) ?? _s.Outputs.FirstOrDefault();

    static string Clock(double sec) => $"{(int)sec / 60}:{(int)sec % 60:00}";

    string SimKindName(SimKind k) => k switch
    {
        SimKind.Track => "Track", SimKind.Slogan => "Slogan", SimKind.TwoLine => "Track + regel 2", SimKind.EndText => "Eigen tekst",
        SimKind.Fallback => "Pauze: fallback", SimKind.Cleared => "Pauze: wissen", _ => "Pauze: niets",
    };

    string SimShown(SimSegment g) => _s.TwoLineMode && g.Text.Length > RtComposer.LineWidth && g.Kind is not (SimKind.Cleared or SimKind.Silent)
        ? g.Text[..RtComposer.LineWidth].TrimEnd() + "  |  " + g.Text[RtComposer.LineWidth..] : g.Text;

    void RebuildSim()
    {
        if (_loading) return;
        _simSegs = RtSimulator.Build(_s, _simArtist.Text, _simTitle.Text, (int)_simDur.Value);
        var prof = SimProfile();
        _simList.BeginUpdate(); _simList.Items.Clear();
        foreach (var g in _simSegs)
        {
            var cmd = RtSimulator.Commands(g, prof);
            var it = new ListViewItem(g.Kind is SimKind.Fallback or SimKind.Cleared or SimKind.Silent ? $"na {Clock(g.Start)}" : $"{Clock(g.Start)}–{Clock(g.End)}");
            it.SubItems.Add(SimKindName(g.Kind)); it.SubItems.Add(SimShown(g));
            it.SubItems.Add(cmd.Count == 0 ? "(geen commando)" : string.Join("  ", cmd));
            _simList.Items.Add(it);
        }
        _simList.EndUpdate();
        if (!_simRunning && _simSegs.Count > 0) ShowSimSegment(_simSegs[0], 0);
    }

    void ShowSimSegment(SimSegment g, double t)
    {
        bool text = g.Kind is not (SimKind.Cleared or SimKind.Silent);
        string row1 = text ? g.Text : "", row2 = "";
        if (text && g.Text.Length > RtComposer.LineWidth) { row1 = g.Text[..RtComposer.LineWidth]; row2 = g.Text[RtComposer.LineWidth..]; }
        _simRow1.Text = row1.Length > 0 ? row1 : " "; _simRow2.Text = row2.Length > 0 ? row2 : " ";
        int idx = _simSegs.IndexOf(g);
        _simInfo.Text = $"{SimKindName(g.Kind)}   ({(text ? g.Text.Length : 0)}/{Math.Clamp(_s.MaxRtLength, 8, 64)} tekens)";
        _simClock.Text = $"Tijd in nummer: {Clock(Math.Min(t, (double)_simDur.Value))} / {Clock((double)_simDur.Value)}";
        var cmd = RtSimulator.Commands(g, SimProfile());
        _simCmd.Text = "Commando: " + (cmd.Count == 0 ? "(geen)" : string.Join("  ", cmd)) + (SimProfile() is null ? "   (standaard DYNRT={text}; nog geen uitgang)" : "");
        if (idx >= 0 && idx < _simList.Items.Count)
        {
            if (!_simList.Items[idx].Selected) { _simList.SelectedIndices.Clear(); _simList.Items[idx].Selected = true; }
            _simList.EnsureVisible(idx);
        }
    }

    void StartSim()
    {
        RebuildSim();
        if (_simSegs.Count == 0) return;
        _simT = 0; _simRunning = true; _simPlay.Text = "Stop"; _simTimer!.Start();
    }

    void StopSim()
    {
        _simRunning = false; _simTimer?.Stop(); _simPlay.Text = "Afspelen";
    }

    void SimTick()
    {
        double speed = _simSpeed.SelectedIndex switch { 0 => 1, 1 => 5, 2 => 10, _ => 30 };
        _simT += 0.1 * speed;
        double end = (double)_simDur.Value + RtSimulator.PauseShown;
        if (_simT >= end) { StopSim(); return; }
        var g = RtSimulator.At(_simSegs, _simT);
        if (g is not null) ShowSimSegment(g, _simT);
    }

    Panel SystemPage()
    {
        var bg = new TableLayoutPanel { AutoSize = true, ColumnCount = 1 };
        foreach (var c in new[] { _chkWinStart, _chkMinimized, _chkAutoStart, _chkCloseTray }) bg.Controls.Add(c);
        var info = new TableLayoutPanel { AutoSize = true, ColumnCount = 1 };
        info.Controls.Add(Hint("Instellingen worden automatisch opgeslagen."));
        info.Controls.Add(_lblDataDir);
        return ScrollPage(Card("Achtergrond", bg), Card("Gegevens", info));
    }

    // ================= instellingen <-> UI =================
    void LoadToUi()
    {
        _cmbSource.SelectedIndex = (int)_s.Source;
        _txtClientId.Text = _s.SpotifyClientId; _numPoll.Value = Math.Clamp(_s.PollSeconds, 2, 120);
        _txtFile.Text = _s.FilePath; _numHttpPort.Value = Math.Clamp(_s.HttpPort, 1, 65535); _numNetPort.Value = Math.Clamp(_s.NetPort, 1, 65535);
        _txtToken.Text = _s.ApiToken; _chkListenAll.Checked = _s.ListenAll;
        _txtPrefix.Text = _s.Prefix; _txtSep.Text = _s.Separator;
        _chkTwoLine.Checked = _s.TwoLineMode; _txtLine1.Text = _s.Line1; _txtLine2.Text = _s.Line2;
        _txtEndText.Text = _s.EndText; _numEndSec.Value = Math.Clamp(_s.EndSwitchSeconds, 0, 120); _numStartDelay.Value = Math.Clamp(_s.NewTrackDelaySeconds, 0, 60);
        _chkRotate.Checked = _s.RotationEnabled; _numTrackSec.Value = Math.Clamp(_s.TrackSeconds, 5, 3600);
        _numSloganSec.Value = Math.Clamp(_s.SloganSeconds, 5, 3600); _numLine2Sec.Value = Math.Clamp(_s.TwoLineSeconds, 5, 3600); _txtSlogans.Text = _s.Slogans.Replace("\n", "\r\n");
        _cmbPause.SelectedIndex = (int)_s.OnPause; _txtFallback.Text = _s.FallbackText;
        _chkWinStart.Checked = _s.StartWithWindows; _chkMinimized.Checked = _s.StartMinimized; _chkAutoStart.Checked = _s.AutoStart;
        _chkCloseTray.Checked = _s.CloseToTray;
        _numMpxPort.Value = Math.Clamp(_s.MpxPort, 1, 65535);
        _txtTmcHost.Text = _s.TmcHost; _numTmcPort.Value = Math.Clamp(_s.TmcPort, 0, 65535); _cmbTmcTransport.SelectedIndex = (int)_s.TmcTransport;
        _numTmcSite.Value = Math.Clamp(_s.TmcSite, 0, 1023); _numTmcEnc.Value = Math.Clamp(_s.TmcEncoder, 0, 63); _chkTmcConfirm.Checked = _s.TmcConfirmed;
        _cmbTmcMode.SelectedIndex = (int)_s.TmcMode; _numTmcRepeats.Value = Math.Clamp(_s.TmcRepeats, 1, 15); _chkTmcUrgent.Checked = _s.TmcUrgent;
        _txtTmcGroups.Text = _s.TmcGroups.Replace("\n", "\r\n"); _txtTmcOda.Text = _s.TmcOdaGroups.Replace("\n", "\r\n"); _txtTmcFile.Text = _s.TmcFilePath; _chkTmcAuto.Checked = _s.TmcAutoOnStart;
        _chkRtPlus.Checked = _s.RtPlusEnabled;
        _chkTa.Checked = _s.TaEnabled; _txtTaWords.Text = _s.TaKeywords; _numTaMax.Value = Math.Clamp(_s.TaMaxSeconds, 10, 900); _chkTaTp.Checked = _s.TaTp;
        _txtStName.Text = Station.Name; _numStDataset.Value = Math.Clamp(Station.Dataset, 0, 253); _cmbStMpx.SelectedIndex = Math.Clamp(Station.MpxInput, 0, 2); FillStations();
        _chkNdw.Checked = _s.TmcNdw; _numNdwMax.Value = Math.Clamp(_s.TmcNdwMax, 1, 200); _txtNdwRoads.Text = _s.TmcNdwRoads;
        UpdateTmcInfo();
    }

    void UpdateTmcInfo()
    {
        var errs = new List<string>();
        var n = TmcParser.ParseGroups(_txtTmcGroups.Text, errs).Count; var o = TmcParser.ParseOda(_txtTmcOda.Text, errs).Count;
        _lblTmcInfo.Text = $"{n} bericht(en), {o} ODA-groep(en)" + (errs.Count > 0 ? "  –  " + errs[0] + (errs.Count > 1 ? $" (+{errs.Count - 1} meer)" : "") : "");
        _lblTmcInfo.ForeColor = errs.Count > 0 ? Bad : Dim;
    }

    /// <summary>Wijziging door de gebruiker: instellingen overnemen en kort daarna automatisch opslaan.</summary>
    void Changed()
    {
        if (_loading) return;
        ApplyFromUi();
        { int pv = Array.IndexOf(_pageTitles, "Voorvertoning"); if (pv >= 0 && _pages.Count > pv && _pages[pv].Visible) RebuildSim(); }
        _saveTimer?.Stop(); _saveTimer?.Start();
    }

    void ApplyFromUi()
    {
        _s.Source = (SourceKind)Math.Max(0, _cmbSource.SelectedIndex);
        _s.SpotifyClientId = _txtClientId.Text.Trim(); _s.PollSeconds = (int)_numPoll.Value;
        _s.FilePath = _txtFile.Text.Trim(); _s.HttpPort = (int)_numHttpPort.Value; _s.NetPort = (int)_numNetPort.Value;
        _s.ApiToken = _txtToken.Text.Trim(); _s.ListenAll = _chkListenAll.Checked;
        _s.Prefix = _txtPrefix.Text; _s.Separator = _txtSep.Text;
        _s.TwoLineMode = _chkTwoLine.Checked; _s.Line1 = _txtLine1.Text; _s.Line2 = _txtLine2.Text;
        _s.EndText = _txtEndText.Text; _s.EndSwitchSeconds = (int)_numEndSec.Value; _s.NewTrackDelaySeconds = (int)_numStartDelay.Value;
        _s.RotationEnabled = _chkRotate.Checked; _s.TrackSeconds = (int)_numTrackSec.Value; _s.SloganSeconds = (int)_numSloganSec.Value; _s.TwoLineSeconds = (int)_numLine2Sec.Value;
        _s.Slogans = _txtSlogans.Text.Replace("\r", "");
        _s.OnPause = (PauseBehavior)Math.Max(0, _cmbPause.SelectedIndex); _s.FallbackText = _txtFallback.Text;
        _s.StartWithWindows = _chkWinStart.Checked; _s.StartMinimized = _chkMinimized.Checked; _s.AutoStart = _chkAutoStart.Checked;
        _s.CloseToTray = _chkCloseTray.Checked;
        _s.MpxPort = (int)_numMpxPort.Value;
        _s.TmcHost = _txtTmcHost.Text.Trim(); _s.TmcPort = (int)_numTmcPort.Value; _s.TmcTransport = (TransportKind)Math.Max(0, _cmbTmcTransport.SelectedIndex);
        _s.TmcSite = (int)_numTmcSite.Value; _s.TmcEncoder = (int)_numTmcEnc.Value; _s.TmcConfirmed = _chkTmcConfirm.Checked;
        _s.TmcMode = (TmcMode)Math.Max(0, _cmbTmcMode.SelectedIndex); _s.TmcRepeats = (int)_numTmcRepeats.Value; _s.TmcUrgent = _chkTmcUrgent.Checked;
        _s.TmcGroups = _txtTmcGroups.Text.Replace("\r", ""); _s.TmcOdaGroups = _txtTmcOda.Text.Replace("\r", ""); _s.TmcFilePath = _txtTmcFile.Text.Trim(); _s.TmcAutoOnStart = _chkTmcAuto.Checked;
        _s.RtPlusEnabled = _chkRtPlus.Checked;
        _s.TaEnabled = _chkTa.Checked; _s.TaKeywords = _txtTaWords.Text.Trim(); _s.TaMaxSeconds = (int)_numTaMax.Value; _s.TaTp = _chkTaTp.Checked;
        _s.TmcNdw = _chkNdw.Checked; _s.TmcNdwMax = (int)_numNdwMax.Value; _s.TmcNdwRoads = _txtNdwRoads.Text.Trim();
        Station.Name = _txtStName.Text.Trim().Length > 0 ? _txtStName.Text.Trim() : "Station"; Station.Dataset = (int)_numStDataset.Value; Station.MpxInput = Math.Max(0, _cmbStMpx.SelectedIndex);
        Station.CaptureFrom(_s);
    }

    // ================= uitgangen =================
    void FillOutputs()
    {
        int sel = _outputs.SelectedIndices.Count > 0 ? _outputs.SelectedIndices[0] : -1;
        _outputs.BeginUpdate();
        _outputs.Items.Clear();
        for (int i = 0; i < _s.Outputs.Count; i++)
        {
            var p = _s.Outputs[i];
            var rt = i < _engine.Outputs.Count ? _engine.Outputs[i] : null;
            var it = new ListViewItem(p.Name);
            it.SubItems.Add($"{p.Host}:{p.Port} ({p.Transport.ToString().ToUpperInvariant()})");
            it.SubItems.Add(p.Enabled ? "ja" : "nee");
            it.SubItems.Add(StatusText(p, rt));
            it.SubItems.Add(p.ProtocolVerified ? "bevestigd" : "NIET bevestigd");
            if (!p.Enabled) it.ForeColor = Dim;
            _outputs.Items.Add(it);
        }
        if (sel >= 0 && sel < _outputs.Items.Count) _outputs.Items[sel].Selected = true;
        _outputs.EndUpdate();
        ResizeOutputColumns();
    }

    string StatusText(OutputProfile p, OutputRuntime? rt)
    {
        if (!p.Enabled) return "uit";
        if (p.Transport == TransportKind.Udp) return "UDP";
        return rt?.Channel.State switch
        {
            ConnState.Connected => "verbonden", ConnState.Connecting => "verbinden…", ConnState.Fault => "FOUT",
            _ => "offline",
        };
    }

    void ResizeOutputColumns()
    {
        int w = _outputs.ClientSize.Width - 4;
        if (w < 250 || _outputs.Columns.Count < 5) return;
        int[] pct = { 22, 32, 10, 16, 20 };
        int used = 0;
        for (int i = 0; i < 4; i++) { _outputs.Columns[i].Width = w * pct[i] / 100; used += _outputs.Columns[i].Width; }
        _outputs.Columns[4].Width = w - used;
    }

    int SelectedOutput() => _outputs.SelectedIndices.Count > 0 ? _outputs.SelectedIndices[0] : -1;

    void EditOutput(int index)
    {
        var src = index >= 0 ? _s.Outputs[index] : new OutputProfile { Name = $"Uitgang {_s.Outputs.Count + 1}", Host = "", Port = 6670, ProtocolVerified = false };
        using var dlg = new OutputDialog(src);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        if (index >= 0) _s.Outputs[index] = dlg.Result; else _s.Outputs.Add(dlg.Result);
        _engine.ReloadOutputs(); Changed();
    }

    // ================= events =================
    void WireEvents()
    {
        Logger.Entry += (t, lvl, msg) => UI(() => AppendLog(t, lvl, msg));
        _engine.OutputsChanged += () => UI(() => { FillOutputs(); RefreshState(); });
        _engine.PlaybackChanged += _ta.OnPlayback;
        _engine.PlaybackChanged += _rtp.OnPlayback;
        _engine.RtSent += _rtp.OnRt;
        _ta.Changed += on => UI(() => { _lblTa.Text = on ? "TA AAN" : "TA uit"; _lblTa.ForeColor = on ? Accent : Dim; });
        _engine.PlaybackChanged += pb => UI(() => ShowPlayback(pb));
        _engine.PreviewChanged += txt => UI(() => _lblPreview.Text = Wrap(txt));
        _engine.SentChanged += txt => UI(() => _lblLastSent.Text = Wrap(txt));
        _engine.SourceStatus += st => UI(() => _lblPlay.Text = st);
        _engine.AuthLost += () => UI(RefreshState);

        foreach (var c in new Control[] { _txtPrefix, _txtSep, _txtLine1, _txtLine2 }) c.TextChanged += (_, _) => { Changed(); UpdatePreview(); };
        foreach (var c in new Control[] { _txtClientId, _txtFile, _txtToken, _txtEndText, _txtSlogans, _txtFallback, _numPoll, _numHttpPort, _numNetPort, _numEndSec, _numStartDelay, _numTrackSec, _numSloganSec, _numLine2Sec, _chkRotate, _chkTwoLine, _chkListenAll, _cmbPause, _chkMinimized, _chkAutoStart, _chkCloseTray,
                                    _txtTmcHost, _txtTmcGroups, _txtTmcOda, _txtTmcFile, _numTmcPort, _numTmcSite, _numTmcEnc, _numTmcRepeats, _cmbTmcTransport, _cmbTmcMode, _chkTmcConfirm, _chkTmcUrgent, _chkTmcAuto, _chkNdw, _numNdwMax, _numMpxPort, _txtNdwRoads, _chkTa, _chkTaTp, _txtTaWords, _numTaMax, _chkRtPlus })
        {
            switch (c)
            {
                case TextBox tb: tb.TextChanged += (_, _) => Changed(); break;
                case NumericUpDown n: n.ValueChanged += (_, _) => Changed(); break;
                case ComboBox cb: cb.SelectedIndexChanged += (_, _) => Changed(); break;
                case CheckBox ck: ck.CheckedChanged += (_, _) => Changed(); break;
            }
        }
        _cmbSource.SelectedIndexChanged += (_, _) => { Changed(); ShowSourceRows(); };
        _cmbStation.SelectedIndexChanged += async (_, _) => await SwitchStationAsync(_cmbStation.SelectedIndex);
        _txtStName.TextChanged += (_, _) => { if (!_loading) { Changed(); FillStations(); } };
        _numStDataset.ValueChanged += (_, _) => { if (!_loading) { Changed(); FillStations(); } };
        _cmbStMpx.SelectedIndexChanged += (_, _) => { if (!_loading) { Changed(); FillStations(); } };
        _btnStAdd.Click += async (_, _) =>
        {
            ApplyFromUi();
            var copy = new StationProfile { Name = $"Station {_s.Stations.Count + 1}" };
            copy.CaptureFrom(_s);
            _s.Stations.Add(copy); FillStations(); Changed();
            await SwitchStationAsync(_s.Stations.Count - 1);      // dataset 0: er wordt niet geschakeld
        };
        _btnStDel.Click += async (_, _) =>
        {
            if (_s.Stations.Count < 2) return;
            var victim = Station;
            if (MessageBox.Show(this, $"Station '{victim.Name}' verwijderen?", "Station", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            await SwitchStationAsync(_s.ActiveStation == 0 ? 1 : 0);
            if (ReferenceEquals(Station, victim)) return;         // wisselen mislukt: niets verwijderen
            var keep = Station;
            _s.Stations.Remove(victim); _s.ActiveStation = _s.Stations.IndexOf(keep);
            FillStations(); Changed();
        };
        _txtTmcGroups.TextChanged += (_, _) => UpdateTmcInfo(); _txtTmcOda.TextChanged += (_, _) => UpdateTmcInfo();
        _btnTmcBrowse.Click += (_, _) =>
        {
            using var d = new OpenFileDialog { Title = "Bestand van de TMC-dataprovider", CheckFileExists = false };
            if (d.ShowDialog(this) == DialogResult.OK) _txtTmcFile.Text = d.FileName;
        };
        async Task TmcActionAsync(Button b, Func<Task<bool>> action)
        {
            ApplyFromUi(); b.Enabled = false;
            try { await action(); } catch (Exception ex) { Logger.Write("ERR", $"[TMC] {ex.Message}"); } finally { b.Enabled = true; }
        }
        static void AppendLine(TextBox tb, string line) => tb.Text = (tb.Text.TrimEnd().Length > 0 ? tb.Text.TrimEnd() + "\r\n" : "") + line;
        _btnGenAdd.Click += (_, _) => AppendLine(_txtTmcGroups, "8A: " + TmcComposer.SingleGroup((int)_numGenEvent.Value, (int)_numGenLoc.Value, _cmbGenDir.SelectedIndex == 1, (int)_numGenExtent.Value, (int)_numGenDur.Value, _chkGenDiv.Checked));
        _btnGenOda.Click += (_, _) =>
        {
            int scope = (_chkGenInt.Checked ? 8 : 0) | (_chkGenNat.Checked ? 4 : 0) | (_chkGenReg.Checked ? 2 : 0) | (_chkGenUrb.Checked ? 1 : 0);
            _txtTmcOda.Text = TmcComposer.SystemGroups((int)_numGenLtn.Value, (int)_numGenSid.Value, scope, false, _cmbGenGap.SelectedIndex).Replace("\n", "\r\n");
        };
        _btnNdwFetch.Click += async (_, _) => await TmcActionAsync(_btnNdwFetch, async () =>
        {
            var text = await _tmc.FetchNdwAsync(CancellationToken.None);
            _txtTmcGroups.Text = text.Replace("\n", "\r\n");
            Logger.Write("TMC", $"NDW opgehaald: {(text.Length == 0 ? 0 : text.Split('\n').Length)} bericht(en) in de lijst.");
            return true;
        });
        _btnTmcSend.Click += async (_, _) => await TmcActionAsync(_btnTmcSend, () => _tmc.SendTmcAsync(null, CancellationToken.None));
        _btnTmcClear.Click += async (_, _) => await TmcActionAsync(_btnTmcClear, () => _tmc.ClearAsync(CancellationToken.None));
        _btnTmcOda.Click += async (_, _) => await TmcActionAsync(_btnTmcOda, () => _tmc.SendOdaAsync(CancellationToken.None));
        _chkWinStart.CheckedChanged += (_, _) => { if (!_loading) { Changed(); SetWindowsStart(_chkWinStart.Checked); } };
        Resize += (_, _) => { if (WindowState == FormWindowState.Minimized && _s.CloseToTray) Hide(); };

        _btnBrowse.Click += (_, _) =>
        {
            using var d = new OpenFileDialog { Title = "Now-playing bestand van de playout", CheckFileExists = false };
            if (d.ShowDialog(this) == DialogResult.OK) _txtFile.Text = d.FileName;
        };
        _btnSpotify.Click += async (_, _) => await SpotifyClickAsync();
        _btnStart.Click += (_, _) =>
        {
            if (_engine.Running) { StopBridge(); return; }
            ApplyFromUi();
            if (_s.Source == SourceKind.File && string.IsNullOrWhiteSpace(_s.FilePath)) { Logger.Write("ERR", "Kies eerst een bronbestand."); ShowPage(1); return; }
            _ = StartBridgeAsync();
        };

        _btnCredits.Click += (_, _) => { using var d = new CreditsDialog(); d.ShowDialog(this); };
        _btnToggle.Click += (_, _) =>
        {
            int i = SelectedOutput();
            if (i < 0) return;
            _s.Outputs[i].Enabled = !_s.Outputs[i].Enabled; _engine.ReloadOutputs(); Changed();
        };
        _btnAdd.Click += (_, _) => EditOutput(-1);
        _btnEdit.Click += (_, _) => { int i = SelectedOutput(); if (i >= 0) EditOutput(i); };
        _outputs.DoubleClick += (_, _) => { int i = SelectedOutput(); if (i >= 0) EditOutput(i); };
        _btnDel.Click += (_, _) =>
        {
            int i = SelectedOutput();
            if (i < 0) return;
            if (MessageBox.Show(this, $"Uitgang '{_s.Outputs[i].Name}' verwijderen?", "Uitgang", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            _s.Outputs.RemoveAt(i); _engine.ReloadOutputs(); Changed();
        };
        FormClosing += (_, e) =>
        {
            if (!_exiting && _s.CloseToTray && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
            try { ApplyFromUi(); _s.Save(); _engine.Stop(); _rtp.Dispose(); _ta.Dispose(); _tmc.Dispose(); _engine.Dispose(); if (_tray is not null) { _tray.Visible = false; _tray.Dispose(); } } catch { }
        };
    }

    async Task SpotifyClickAsync()
    {
        if (_loginCts is not null) { _loginCts.Cancel(); return; }
        if (_spotify.IsAuthorized)
        {
            if (MessageBox.Show(this, "Spotify-koppeling verwijderen?", "Spotify", MessageBoxButtons.YesNo) == DialogResult.Yes) { _spotify.Logout(); RefreshState(); }
            return;
        }
        ApplyFromUi();
        _loginCts = new CancellationTokenSource();
        _btnSpotify.Text = "Annuleer login";
        Logger.Write("INFO", "Spotify-login gestart; browser opent...");
        try { await _spotify.LoginAsync(_loginCts.Token); Logger.Write("INFO", $"Spotify gekoppeld ({_spotify.AccountName})."); }
        catch (OperationCanceledException) { Logger.Write("INFO", "Spotify-login geannuleerd."); }
        catch (Exception ex) { Logger.Write("ERR", $"Spotify-login mislukt: {ex.Message}"); }
        finally { _loginCts.Dispose(); _loginCts = null; RefreshState(); }
    }

    // ================= weergave =================
    void ShowSourceRows()
    {
        var kind = (SourceKind)Math.Max(0, _cmbSource.SelectedIndex);
        foreach (var (kinds, ctrls) in _srcRows)
            foreach (var c in ctrls) c.Visible = kinds.Contains(kind);
    }

    void ShowPlayback(PlaybackInfo? pb)
    {
        _lblArtist.Text = pb?.Artist is { Length: > 0 } a ? a : "–";
        _lblTitle.Text = pb?.Title is { Length: > 0 } t ? t : "–";
    }

    string Wrap(string txt) => _s.TwoLineMode && txt.Length > RtComposer.LineWidth ? txt[..RtComposer.LineWidth] + "\n" + txt[RtComposer.LineWidth..] : txt;

    void UpdatePreview()
    {
        var p = _engine.Current;
        bool live = p is { IsPlaying: true, HasMetadata: true };
        var a = live ? p!.Artist : "ARTIEST"; var t = live ? p!.Title : "TRACKTITEL";
        var txt = _s.TwoLineMode ? RtComposer.ComposeTwoLines(_s, a, t, out _) : RtComposer.Compose(_s, a, t, out _);
        _lblPreview.Text = Wrap(txt);
    }

    void RefreshState()
    {
        _lblAccount.Text = _spotify.IsAuthorized ? $"Verbonden{(string.IsNullOrEmpty(_spotify.AccountName) ? "" : " als " + _spotify.AccountName)}" : "Niet verbonden";
        _lblAccount.ForeColor = _spotify.IsAuthorized ? Ok : Dim;
        if (_loginCts is null) _btnSpotify.Text = _spotify.IsAuthorized ? "Spotify ontkoppelen" : "Spotify verbinden";

        // samenvatting van alle ingeschakelde uitgangen
        var active = _engine.Outputs.Where(o => o.Profile.Enabled).ToList();
        var states = active.Select(o => o.Profile.Transport == TransportKind.Udp ? ConnState.Connected : o.Channel.State).ToList();
        var (txt, col) =
            active.Count == 0 ? ("Geen uitgang", Dim) :
            states.Any(s => s == ConnState.Fault) ? ("Uitgang: fout", Bad) :
            states.Any(s => s == ConnState.Connecting) ? ("Uitgang: verbinden…", Accent) :
            states.All(s => s == ConnState.Connected) ? ($"{active.Count} uitgang(en) verbonden", Ok) :
            ("Uitgang: offline", Dim);
        _lblEnc.Text = txt; _lblEnc.ForeColor = col;

        _lblOutSummary.Text = _engine.Outputs.Count == 0 ? "Geen uitgangen ingesteld." : string.Join("\n", _engine.Outputs.Select(o =>
            $"{o.Profile.Name}  ·  {StatusText(o.Profile, o)}" + (o.Profile.Enabled && !o.Profile.ProtocolVerified ? "  ·  protocol niet bevestigd" : "")));
        _lblDataDir.Text = $"Gegevens en logboek: {AppSettings.Dir}";

        _cmbSource.Enabled = !_engine.Running;
        _btnStart.Text = _engine.Running ? "Stop" : "Start";
        _btnStart.BackColor = _engine.Running ? Bad : Ok; _btnStart.ForeColor = _engine.Running ? Color.White : Color.Black;
        _lblMode.Text = _engine.Running ? "● Actief" : "● Gestopt";
        _lblMode.ForeColor = _engine.Running ? Ok : Dim;
        UpdateTray(states.Any(s => s == ConnState.Fault) ? Bad : null);
    }

    void AppendLog(DateTime t, string level, string msg)
    {
        var color = level switch { "ERR" => Bad, "WARN" => Accent, "TX" => Ok, "TRACK" => Color.FromArgb(0x7C, 0xC4, 0xFF), _ => Fg };
        if (_log.Lines.Length > 2000)
        {
            // Wissen in een alleen-lezen veld weigert Windows met een systeemgeluid; daarom heel even schrijfbaar.
            _log.ReadOnly = false;
            _log.Select(0, _log.GetFirstCharIndexFromLine(500)); _log.SelectedText = "";
            _log.ReadOnly = true;
        }
        _log.SelectionStart = _log.TextLength; _log.SelectionLength = 0; _log.SelectionColor = color;
        _log.AppendText($"{t:HH:mm:ss} [{level,-5}] {msg}\n");
        _log.ScrollToCaret();
    }

    void UI(Action a)
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired) { try { BeginInvoke(a); } catch (ObjectDisposedException) { } } else a();
    }
}

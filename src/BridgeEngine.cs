namespace AirMeta;

/// <summary>Runtime-status van één uitgang: kanaal + wat de encoder nu heeft.</summary>
public sealed class OutputRuntime : IDisposable
{
    public OutputProfile Profile { get; }
    public IOutputChannel Channel { get; }
    public string? LastKey;                       // welke tekst (sleutel) deze uitgang nu heeft
    public string LastSent = "";
    public DateTime RetryAfter = DateTime.MinValue;
    public DateTime NextConnect = DateTime.MinValue;
    public int Backoff = 2;
    public bool WarnedUnverified;
    public DateTime? ConnectedAt;                 // sinds wanneer de huidige verbinding bestaat (voor het herkennen van een encoder die direct sluit)
    public bool Lazy;                             // encoder sluit de verbinding direct: alleen verbinden als er een nieuwe RT is
    public int SendFailures;

    public OutputRuntime(OutputProfile p)
    {
        Profile = p;
        Channel = p.Transport == TransportKind.Udp ? new UdpChannel() : new TcpChannel();
    }
    public void Dispose() => Channel.Dispose();
}

/// <summary>Bron → samenstellen (rotatie/einde/pauze) → verzenden naar alle ingeschakelde uitgangen.</summary>
public sealed class BridgeEngine : IDisposable
{
    readonly AppSettings _s;
    readonly SpotifyService _spotify;
    OutputRuntime[] _outputs = Array.Empty<OutputRuntime>();

    CancellationTokenSource? _cts;
    Task? _sourceTask, _keeper, _ticker;
    readonly SemaphoreSlim _eval = new(1, 1);

    // toestand (alleen onder _eval aanraken)
    string? _lastTrackId;
    string? _trackText, _trackKey, _curKey;
    string _artist = "", _title = ""; int _durS;
    DateTime _snapAt = DateTime.UtcNow; int _progMs, _durMs;
    bool _inSlogan; int _sloganIdx; DateTime _phaseStart = DateTime.UtcNow;
    bool _wasPlaying;

    readonly Dictionary<string, DateTime> _errorSeen = new();

    public bool Running => _cts is { IsCancellationRequested: false };
    public IReadOnlyList<OutputRuntime> Outputs => _outputs;
    public PlaybackInfo? Current { get; private set; }
    public string LastComposed { get; private set; } = "";
    public string LastSent { get; private set; } = "";

    public event Action<string>? SourceStatus;
    public event Action<PlaybackInfo?>? PlaybackChanged;
    public event Action<string>? PreviewChanged;
    public event Action<string>? SentChanged;
    /// <summary>De verzonden RT met de artiest en titel die erin zitten (titel leeg bij slogan, eigen tekst of fallback). Voor RT+.</summary>
    public event Action<string, string, string>? RtSent;
    public event Action? OutputsChanged;
    public event Action? AuthLost;

    public BridgeEngine(AppSettings s, SpotifyService spotify) { _s = s; _spotify = spotify; ReloadOutputs(); }

    /// <summary>Bouwt de uitgangen opnieuw op uit de instellingen (na bewerken). Kanalen worden vervangen; de huidige RT wordt opnieuw verstuurd.</summary>
    public void ReloadOutputs()
    {
        var old = _outputs;
        var list = _s.Outputs.Select(p => new OutputRuntime(p)).ToArray();
        foreach (var o in list) o.Channel.StateChanged += (_, _) => OutputsChanged?.Invoke();
        _outputs = list;
        foreach (var o in old) o.Dispose();
        OutputsChanged?.Invoke();
    }

    // ================= start/stop =================
    public void Start()
    {
        if (Running) return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _lastTrackId = null; _trackText = null; _trackKey = null; _curKey = null; _inSlogan = false; _wasPlaying = false;
        foreach (var o in _outputs) o.LastKey = null;

        _sourceTask = _s.Source == SourceKind.Spotify ? Task.Run(() => PollLoopAsync(ct)) : Task.Run(() => PushSourceLoopAsync(CreateSource(), ct));
        _keeper = Task.Run(() => KeepAliveAsync(ct));
        _ticker = Task.Run(() => RotationLoopAsync(ct));
        Logger.Write("INFO", $"Gestart. Bron: {_s.Source}, {_outputs.Count(o => o.Profile.Enabled)} uitgang(en).");
    }

    IPushSource CreateSource() => _s.Source switch
    {
        SourceKind.File => new FileSource(_s.FilePath),
        SourceKind.Http => new HttpSource(_s.HttpPort, _s.ListenAll, _s.ApiToken),
        _ => new NetSource(_s.NetPort, _s.ListenAll),
    };

    public void Stop()
    {
        if (_cts is null) return;
        _cts.Cancel();
        try { Task.WaitAll(new[] { _sourceTask, _keeper, _ticker }.Where(t => t is not null).ToArray()!, 3000); } catch { }
        _cts.Dispose(); _cts = null;
        foreach (var o in _outputs) o.Channel.Disconnect();
        Logger.Write("INFO", "Gestopt.");
    }

    // ================= bronnen =================
    async Task PollLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var delay = TimeSpan.FromSeconds(Math.Clamp(_s.PollSeconds, 2, 120));
            try
            {
                var pb = await _spotify.GetPlaybackAsync(ct);
                await HandlePlaybackAsync(pb, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (SpotifyAuthException ex)
            {
                Error("spotify-auth", ex.Message);
                SourceStatus?.Invoke("Autorisatie verlopen / ongeldig");
                AuthLost?.Invoke();
                delay = TimeSpan.FromSeconds(30);
            }
            catch (SpotifyRateLimitException ex) { Error("spotify-429", ex.Message); delay = ex.RetryAfter + TimeSpan.FromSeconds(1); }
            catch (Exception ex)
            {
                Error("spotify-" + ex.GetType().Name, $"Spotify: {ex.Message}");
                SourceStatus?.Invoke("Spotify niet bereikbaar");
                delay = TimeSpan.FromSeconds(Math.Max(delay.TotalSeconds, 10));
            }
            delay = ShortenNearEnd(delay);
            try { await Task.Delay(delay, ct); } catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>Net na het einde van de track opnieuw pollen, zodat de wissel snel gezien wordt.</summary>
    TimeSpan ShortenNearEnd(TimeSpan delay)
    {
        var pb = Current;
        if (pb is not { IsPlaying: true } || pb.DurationMs <= 0) return delay;
        double remaining = (pb.DurationMs - pb.ProgressMs) / 1000.0;
        var until = TimeSpan.FromSeconds(Math.Max(1.5, remaining + 0.7));
        return until < delay ? until : delay;
    }

    async Task PushSourceLoopAsync(IPushSource src, CancellationToken ct)
    {
        SourceStatus?.Invoke($"Wacht op {src.Name}");
        while (!ct.IsCancellationRequested)
        {
            try { await src.RunAsync(pb => HandlePlaybackAsync(pb, ct), ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                Error("source", $"Bron {src.Name}: {ex.Message} (opnieuw over 10s)");
                SourceStatus?.Invoke("Bronfout");
            }
            try { await Task.Delay(10_000, ct); } catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>Gemeenschappelijk ingangspunt voor alle bronnen.</summary>
    internal async Task HandlePlaybackAsync(PlaybackInfo? pb, CancellationToken ct)
    {
        await _eval.WaitAsync(ct);
        try { await HandleLockedAsync(pb, ct); }
        finally { _eval.Release(); }
    }

    /// <summary>
    /// Wisselen van stationsprofiel. Alles onder dezelfde vergrendeling, zodat de rotatie geen oude tekst naar de nieuwe
    /// dataset kan sturen: eerst <paramref name="select"/> (dataset kiezen), dan <paramref name="apply"/> (teksten overnemen),
    /// daarna de huidige RT opnieuw opbouwen en versturen.
    /// </summary>
    public async Task<bool> SwitchAsync(Func<Task<bool>> select, Action apply, CancellationToken ct, bool? resend = null)
    {
        await _eval.WaitAsync(ct);
        try
        {
            if (!await select()) return false;
            apply();
            var pb = Current;
            if (pb is not null)
                pb = new PlaybackInfo
                {
                    IsPlaying = pb.IsPlaying, TrackId = pb.TrackId, Artist = pb.Artist, Title = pb.Title, DurationMs = pb.DurationMs,
                    ProgressMs = pb.ProgressMs + (pb.IsPlaying && _trackKey is not null ? (int)(DateTime.UtcNow - _snapAt).TotalMilliseconds : 0),
                    ItemType = pb.ItemType, DeviceName = pb.DeviceName,
                };
            _trackText = null; _trackKey = null; _curKey = null; _inSlogan = false; _sloganIdx = 0;
            foreach (var o in _outputs) { o.LastKey = null; o.RetryAfter = DateTime.MinValue; }
            if (!(resend ?? Running)) return true;
            if (pb is { IsPlaying: true, HasMetadata: true }) await HandleLockedAsync(pb, ct);
            else if (_s.OnPause == PauseBehavior.SendFallbackText && !string.IsNullOrWhiteSpace(_s.FallbackText))
            {
                var fb = RtComposer.FormatFixed(_s, _s.FallbackText);
                await DispatchAllAsync("FALLBACK|" + fb, false, fb, fb, "", 0, ct);
            }
            return true;
        }
        finally { _eval.Release(); }
    }

    async Task HandleLockedAsync(PlaybackInfo? pb, CancellationToken ct)
    {
        Current = pb;
        PlaybackChanged?.Invoke(pb);

        if (pb is { IsPlaying: true, HasMetadata: true })
        {
            SourceStatus?.Invoke("Speelt af");
            if (pb.TrackId != _lastTrackId)
            {
                _lastTrackId = pb.TrackId;
                Logger.Write("TRACK", $"Trackwissel: {pb.Artist} - {pb.Title}" + (pb.DurationMs > 0 ? $" ({pb.DurationMs / 1000}s)" : ""));
            }
            bool trunc;
            var text = _s.TwoLineMode ? RtComposer.ComposeTwoLines(_s, pb.Artist, pb.Title, out trunc) : RtComposer.Compose(_s, pb.Artist, pb.Title, out trunc);
            if (text != LastComposed && trunc) Logger.Write("WARN", $"RT langer dan {_s.MaxRtLength} tekens; ingekort: \"{text}\"");
            LastComposed = text; PreviewChanged?.Invoke(text);
            if (_s.TwoLineMode && RtComposer.Line1(_s, pb.Artist, pb.Title).Length > RtComposer.LineWidth && $"T|{pb.TrackId}|{text}" != _trackKey)
                Logger.Write("WARN", "Regel 1 (artiest - titel) is langer dan 32 tekens: loopt over beide regels, slogan niet zichtbaar bij dit nummer.");

            var key = $"T|{pb.TrackId}|{text}";
            _snapAt = DateTime.UtcNow; _progMs = pb.ProgressMs; _durMs = pb.DurationMs;
            if (key != _trackKey)
            {
                _trackKey = key; _trackText = text;
                _artist = RtComposer.Sanitize(pb.Artist, _s.AsciiFold);
                _title = RtComposer.Sanitize(pb.Title, _s.AsciiFold);
                _durS = pb.DurationMs / 1000;
                _inSlogan = false; _phaseStart = DateTime.UtcNow;
                foreach (var o in _outputs) o.RetryAfter = DateTime.MinValue;    // nieuwe track: meteen tonen
            }
            _wasPlaying = true;
            await EvaluateLockedAsync(ct);
            return;
        }

        // pauze / niets actief / advertentie / geen metadata
        SourceStatus?.Invoke(pb is null ? "Geen actieve playback / leeg" : pb.ItemType == "ad" ? "Advertentie" : pb.IsPlaying ? "Geen metadata" : "Gepauzeerd");
        PreviewChanged?.Invoke("(geen RT: niet aan het afspelen)");
        _trackText = null; _trackKey = null; _inSlogan = false; _curKey = null;
        if (!_wasPlaying) return;
        _wasPlaying = false;
        Logger.Write("TRACK", "Playback gestopt/gepauzeerd/leeg.");
        switch (_s.OnPause)
        {
            case PauseBehavior.SendClearCommand:
                await DispatchAllAsync("CLEAR", true, "", "", "", 0, ct, "(gewist, encoder valt terug op vaste RT)");
                break;
            case PauseBehavior.SendFallbackText when !string.IsNullOrWhiteSpace(_s.FallbackText):
                var fb = RtComposer.FormatFixed(_s, _s.FallbackText);
                await DispatchAllAsync("FALLBACK|" + fb, false, fb, fb, "", 0, ct);
                break;
        }
    }

    // ================= rotatie / einde / verzendbeslissing =================
    internal async Task RotationLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(500, ct); } catch (OperationCanceledException) { break; }
            try
            {
                await _eval.WaitAsync(ct);
                try { await EvaluateLockedAsync(ct); } finally { _eval.Release(); }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { Error("rotation", $"Rotatie: {ex.Message}"); }
        }
    }

    List<string> SloganList()
    {
        int max = Math.Clamp(_s.MaxRtLength, 8, 64);
        return _s.Slogans.Replace("\r", "").Split('\n')
            .Select(x => RtComposer.FormatFixed(_s, x, _artist, _title)).Where(x => x.Length > 0)
            .Select(x => x.Length > max ? x[..max].TrimEnd() : x).ToList();
    }

    List<string> PlainSloganList() => _s.Slogans.Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();

    async Task EvaluateLockedAsync(CancellationToken ct)
    {
        if (_trackText is null) return;
        var slogans = _s.RotationEnabled ? SloganList() : new List<string>();
        var now = DateTime.UtcNow;
        string text, key, artist = _artist, title = _title; int dur = _durS;
        string? note = null;

        var endText = RtComposer.FormatFixed(_s, _s.EndText);
        bool endMode = false;
        if (endText.Length > 0 && _durMs > 0 && (_s.EndSwitchSeconds > 0 || _s.NewTrackDelaySeconds > 0))
        {
            double since = (now - _snapAt).TotalSeconds;
            double remaining = _durMs / 1000.0 - _progMs / 1000.0 - since;
            double elapsed = _progMs / 1000.0 + since;
            bool atEnd = _s.EndSwitchSeconds > 0 && _durMs > _s.EndSwitchSeconds * 2000 && remaining <= _s.EndSwitchSeconds;
            bool atStart = _s.NewTrackDelaySeconds > 0 && elapsed < _s.NewTrackDelaySeconds;
            if (atEnd || atStart)
            {
                endMode = true;
                note = atEnd ? $"Einde track in {Math.Max(0, remaining):0}s: eigen tekst \"{endText}\"" : $"Nieuwe track pas na {_s.NewTrackDelaySeconds}s: eigen tekst \"{endText}\"";
            }
        }

        var plain = _s.TwoLineMode && _s.RotationEnabled ? PlainSloganList() : new List<string>();
        if (endMode)
        {
            _inSlogan = false; _phaseStart = now;           // rotatie herstart na de eindtekst
            text = endText; key = "E|" + endText; artist = text; title = ""; dur = 0;
        }
        else if (plain.Count > 0)
        {
            // twee regels: regel 1 = track, regel 2 wisselt door de slogans
            if ((now - _phaseStart).TotalSeconds >= Math.Max(5, _s.TwoLineSeconds)) { _sloganIdx++; _phaseStart = now; }
            var l2 = plain[_sloganIdx % plain.Count];
            text = RtComposer.ComposeTwoLinesWith(_s, _artist, _title, l2, out _);
            key = "L2|" + text;
            if (_curKey is { } pk && pk.StartsWith("E|")) note = "Terug naar track-RT";
            else if (key != _curKey) note = $"Regel 2: \"{l2}\"";
        }
        else
        {
            if (slogans.Count == 0) _inSlogan = false;
            else
            {
                double el = (now - _phaseStart).TotalSeconds;
                if (!_inSlogan && el >= Math.Max(5, _s.TrackSeconds)) { _inSlogan = true; _phaseStart = now; }
                else if (_inSlogan && el >= Math.Max(5, _s.SloganSeconds)) { _inSlogan = false; _sloganIdx++; _phaseStart = now; }
            }
            if (_inSlogan)
            {
                text = slogans[_sloganIdx % slogans.Count];
                key = "S|" + text; artist = text; title = ""; dur = 0;
                note = $"Rotatie: slogan \"{text}\"";
            }
            else { text = _trackText; key = _trackKey!; if (_curKey is { } ck && (ck.StartsWith("S|") || ck.StartsWith("E|"))) note = "Terug naar track-RT"; }
        }

        if (key != _curKey) { _curKey = key; if (note is not null) Logger.Write("TRACK", note); }
        await DispatchAllAsync(key, false, text, artist, title, dur, ct);
    }

    // ================= verzenden =================
    /// <summary>Stuurt naar elke ingeschakelde uitgang die deze tekst (sleutel) nog niet heeft. Een uitgang die faalt blokkeert de andere niet.</summary>
    async Task<bool> DispatchAllAsync(string key, bool clear, string text, string artist, string title, int durS, CancellationToken ct, string? shownAs = null)
    {
        bool anyOk = false;
        foreach (var o in _outputs)
        {
            var p = o.Profile;
            if (!p.Enabled || o.LastKey == key || DateTime.UtcNow < o.RetryAfter) continue;
            var tpl = clear ? p.ClearCommand : p.CommandTemplate;
            if (string.IsNullOrWhiteSpace(tpl))
            {
                if (clear) { o.LastKey = key; continue; }
                Error("no-template-" + p.Name, $"[{p.Name}] geen commando-template ingesteld."); o.RetryAfter = DateTime.UtcNow.AddSeconds(30); continue;
            }
            if (await SendToAsync(o, tpl, text, artist, title, durS, ct)) { o.LastKey = key; o.LastSent = shownAs ?? text; o.SendFailures = 0; o.ConnectedAt ??= DateTime.UtcNow; anyOk = true; }
            else { o.SendFailures++; o.RetryAfter = DateTime.UtcNow.AddSeconds(Math.Min(60, 3 * Math.Pow(2, Math.Min(o.SendFailures - 1, 5)))); }
        }
        if (anyOk) { LastSent = shownAs ?? text; SentChanged?.Invoke(LastSent); RtSent?.Invoke(clear ? "" : text, artist, clear ? "" : title); }
        return anyOk;
    }

    /// <returns>true = afgehandeld (gesimuleerd of echt verzonden).</returns>
    async Task<bool> SendToAsync(OutputRuntime o, string template, string text, string artist, string title, int durS, CancellationToken ct)
    {
        var p = o.Profile;
        var lines = ProtocolFormatter.Render(template, text, artist, title, durS);
        if (lines.Count == 0) return true;
        if (!p.ProtocolVerified)
        {
            if (!o.WarnedUnverified) { Logger.Write("WARN", $"[{p.Name}] protocol is niet als 'bevestigd' gemarkeerd; er wordt NIETS verzonden."); o.WarnedUnverified = true; }
            return false;
        }
        try
        {
            var replies = await o.Channel.SendAsync(p.Host.Trim(), p.Port, lines, ProtocolFormatter.TerminatorString(p.Terminator), p.AckTimeoutMs, ct);
            for (int i = 0; i < lines.Count; i++)
                Logger.Write("TX", $"[{p.Name}] > {lines[i]}" + (string.IsNullOrEmpty(replies[i]) ? "  (geen antwoord)" : $"  < {Printable(replies[i])}"));
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return false; }
        catch (Exception ex) { Error("send-" + p.Name, $"[{p.Name}] verzenden mislukt: {ex.Message}"); return false; }
    }

    static string Printable(string s) => s.Replace("\r", "\\r").Replace("\n", "\\n");

    // ================= verbindingen onderhouden =================
    internal async Task KeepAliveAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            foreach (var o in _outputs)
            {
                var p = o.Profile;
                if (p.Transport != TransportKind.Tcp) continue;
                try
                {
                    if (p.Enabled && p.ProtocolVerified)
                    {
                        var now = DateTime.UtcNow;
                        if (o.Channel.IsConnected) o.ConnectedAt ??= now;
                        else if (o.ConnectedAt is { } since)
                        {
                            // de verbinding is weg: heeft de encoder hem direct na het verbinden/verzenden gesloten?
                            bool quick = (now - since).TotalSeconds < 10; o.ConnectedAt = null;
                            if (quick && !o.Lazy) Logger.Write("WARN", $"[{p.Name}] de encoder sluit de verbinding direct na het verzenden. Er wordt voortaan alleen verbonden als er een nieuwe RT is.");
                            o.Lazy = quick;
                        }
                        if (!o.Channel.IsConnected && !o.Lazy && now >= o.NextConnect)
                        {
                            try
                            {
                                await o.Channel.ConnectAsync(p.Host.Trim(), p.Port, ct);
                                Logger.Write("NET", $"[{p.Name}] verbonden met {p.Host}:{p.Port}");
                                o.ConnectedAt = DateTime.UtcNow;
                                o.LastKey = null; o.Backoff = 2;           // na reconnect/encoderrestart huidige RT opnieuw sturen
                            }
                            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
                            catch (Exception ex)
                            {
                                Error("conn-" + p.Name, $"[{p.Name}] {ex.Message} (opnieuw over {o.Backoff}s)");
                                o.NextConnect = DateTime.UtcNow.AddSeconds(o.Backoff); o.Backoff = Math.Min(o.Backoff * 2, 30);
                            }
                        }
                    }
                    else if (o.Channel.State != ConnState.Offline) o.Channel.Disconnect();
                }
                catch (Exception ex) { Error("keepalive", $"Verbindingsbeheer: {ex.Message}"); }
            }
            try { await Task.Delay(1000, ct); } catch (OperationCanceledException) { break; }
        }
    }

    void Error(string key, string msg)
    {
        lock (_errorSeen)
        {
            if (_errorSeen.TryGetValue(key, out var at) && (DateTime.UtcNow - at).TotalSeconds < 60) return;
            _errorSeen[key] = DateTime.UtcNow;
        }
        Logger.Write("ERR", msg);
    }

    public void Dispose() { Stop(); foreach (var o in _outputs) o.Dispose(); }
}

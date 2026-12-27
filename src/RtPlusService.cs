namespace AirMeta;

/// <summary>
/// RT+ (RadioText Plus, ODA 4BD7 in groep 11A): wijst in de uitgezonden RT aan welk deel artiest en welk deel titel is.
/// Bitindeling gecontroleerd met de decoder redsea. De groepen gaan via UECP (MEC 24) naar de encoder.
/// </summary>
public sealed class RtPlusService : IDisposable
{
    public const int TitleType = 1, ArtistType = 4;
    /// <summary>De 3A-aankondiging: toepassing 4BD7 zit in groep 11A (blok 2 = 16 hex).</summary>
    public static readonly OdaGroup Announcement = new(3, false, 0x16, 0x0000, 0x4BD7);

    readonly AppSettings _s;
    readonly Func<(int B2, int B3, int B4)?, CancellationToken, Task<bool>> _send;
    readonly object _lock = new();
    (int B2, int B3, int B4)? _want, _sent;
    string _item = ""; bool _toggle, _active;
    string? _playingId, _itemId;       // welk nummer er speelt en van welk nummer de laatste tags waren
    CancellationTokenSource? _cts;
    Task? _loop;

    public RtPlusService(AppSettings s, Func<(int B2, int B3, int B4)?, CancellationToken, Task<bool>> send) { _s = s; _send = send; }

    /// <summary>Plek van een waarde in de RT; bij een ingekorte tekst telt het langste begin dat er nog in staat.</summary>
    static (int Start, int Length)? Locate(string text, string value, int from)
    {
        if (value.Length == 0 || from >= text.Length) return null;
        for (int len = value.Length; len >= Math.Min(3, value.Length); len--)
        {
            int at = text.IndexOf(value.Substring(0, len), from, StringComparison.OrdinalIgnoreCase);
            if (at < 0) continue;
            var found = text.Substring(at, len).TrimEnd(' ', ',', '-', '.');
            return found.Length == 0 || at > 63 ? null : (at, found.Length);
        }
        return null;
    }

    /// <summary>
    /// De drie 11A-velden voor deze RT. Zonder artiest en titel zijn de tags leeg; 'running' meldt dan dat het nummer nog wel
    /// loopt (slogan of eigen tekst tijdens de plaat), zodat de ontvanger artiest en titel niet wist.
    /// </summary>
    public static (int B2, int B3, int B4) Tags(string rt, string artist, string title, string prefix, bool toggle, bool running = false)
    {
        int from = prefix.Trim().Length > 0 && rt.StartsWith(prefix.Trim(), StringComparison.OrdinalIgnoreCase) ? prefix.Trim().Length : 0;
        var a = title.Length > 0 ? Locate(rt, artist, from) : null;
        var t = title.Length > 0 ? Locate(rt, title, a is { } x ? x.Start + x.Length : from) ?? Locate(rt, title, from) : null;
        var tags = new List<(int Type, int Start, int Length)>();
        if (t is { } tt) tags.Add((TitleType, tt.Start, tt.Length));
        if (a is { } aa) tags.Add((ArtistType, aa.Start, aa.Length));
        tags.Sort((p, q) => q.Length.CompareTo(p.Length));                 // tag 2 kan maximaal 32 tekens: de langste gaat voorop
        var one = tags.Count > 0 ? tags[0] : (Type: 0, Start: 0, Length: 1);
        var two = tags.Count > 1 ? tags[1] : (Type: 0, Start: 0, Length: 1);
        two.Length = Math.Min(two.Length, 32);
        int b2 = (toggle ? 0x10 : 0) | (tags.Count > 0 || running ? 0x08 : 0) | (one.Type >> 3);
        int b3 = ((one.Type & 7) << 13) | (one.Start << 7) | ((one.Length - 1) << 1) | (two.Type >> 5);
        int b4 = ((two.Type & 31) << 11) | (two.Start << 5) | (two.Length - 1);
        return (b2, b3, b4);
    }

    /// <summary>Aanroepen met de RT die daadwerkelijk naar de encoder is gegaan.</summary>
    public void OnRt(string rt, string artist, string title)
    {
        lock (_lock)
        {
            if (title.Length > 0)
            {
                var item = artist + "\n" + title;
                if (item != _item) { _item = item; _toggle = !_toggle; }
                _itemId = _playingId;
            }
            bool sameItem = _playingId is not null && _playingId == _itemId;
            _want = Tags(rt, artist, title, RtComposer.Sanitize(_s.Prefix, _s.AsciiFold), _toggle, sameItem);
        }
    }

    /// <summary>Pauze of niets: de tags gelden niet meer, ook als de RT blijft staan.</summary>
    public void OnPlayback(PlaybackInfo? pb)
    {
        lock (_lock)
        {
            _playingId = pb is { IsPlaying: true } ? pb.TrackId : null;
            if (_playingId is null && _want is not null) _want = Tags("", "", "", "", _toggle);
        }
    }

    public void Start()
    {
        Stop();
        lock (_lock) { _want = null; _sent = null; _item = ""; _playingId = null; _itemId = null; }
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _loop = Task.Run(() => RunAsync(ct));
    }

    async Task RunAsync(CancellationToken ct)
    {
        var sentAt = DateTime.MinValue;
        while (!ct.IsCancellationRequested)
        {
            var delay = 200;
            (int, int, int)? send = null; bool off = false;
            lock (_lock)
            {
                if (_s.RtPlusEnabled && _want is not null && (_want != _sent || (DateTime.UtcNow - sentAt).TotalSeconds >= 60)) send = _want;   // 60 s: herstel na een herstart van de encoder
                else if (!_s.RtPlusEnabled && _active) off = true;
                if (send is not null) _active = true;
            }
            try
            {
                if (send is not null || off)
                {
                    if (await _send(send, ct)) { lock (_lock) { _sent = send; if (off) _active = false; } sentAt = DateTime.UtcNow; }
                    else delay = 3000;
                }
                await Task.Delay(delay, ct);
            }
            catch (OperationCanceledException) { }
        }
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _loop?.Wait(1500); } catch { }
        _cts?.Dispose(); _cts = null; _loop = null;
        bool off; lock (_lock) off = _active;
        if (!off) return;
        try
        {
            using var t = new CancellationTokenSource(3000);
            var task = Task.Run(() => _send(null, t.Token));       // null = RT+ uit de encoder halen
            if (task.Wait(3500) && task.Result) { lock (_lock) _active = false; }
            else Logger.Write("ERR", "[RT+] RT+ uitzetten is niet gelukt.");
        }
        catch (Exception ex) { Logger.Write("ERR", $"[RT+] uitzetten mislukt: {ex.Message}"); }
    }

    public void Dispose() => Stop();
}

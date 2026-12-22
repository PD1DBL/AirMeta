using System.Text.RegularExpressions;

namespace AirMeta;

/// <summary>
/// Zet de TA-vlag (Traffic Announcement) via UECP (MEC 03) aan zolang de playout een titel of artiest meldt met een van de
/// trefwoorden. TA moet altijd weer uit: ook bij pauze, bij Stop, bij afsluiten en na een maximale duur.
/// </summary>
public sealed class TaService : IDisposable
{
    readonly AppSettings _s;
    readonly Func<bool, CancellationToken, Task<bool>> _send;
    readonly object _lock = new();
    bool _want, _maybeOn;
    bool? _sent;                    // laatst bevestigd verzonden stand; null = onbekend
    string? _itemKey;               // het item dat TA aanzette (of waarvoor de maximale duur verliep)
    bool _expired;
    DateTime _since;
    CancellationTokenSource? _cts;
    Task? _loop;
    public double? MaxSecondsOverride { get; set; }    // alleen voor de tests

    public event Action<bool>? Changed;

    public TaService(AppSettings s, Func<bool, CancellationToken, Task<bool>> send) { _s = s; _send = send; }

    /// <summary>Hele woorden, hoofdletterongevoelig: 'verkeer' vindt 'ANWB Verkeer' maar niet 'Verkeerd verbonden'.</summary>
    public static bool Matches(string keywords, string text) =>
        keywords.Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(k => Regex.IsMatch(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(k)}(?![\p{{L}}\p{{N}}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));

    public void OnPlayback(PlaybackInfo? pb)
    {
        lock (_lock)
        {
            var match = _s.TaEnabled && pb is { IsPlaying: true } && Matches(_s.TaKeywords, $"{pb.Artist} - {pb.Title}");
            var key = match ? $"{pb!.Artist}\n{pb.Title}" : null;
            if (key != _itemKey) { _itemKey = key; _expired = false; if (match && !_want) _since = DateTime.UtcNow; }
            _want = match && !_expired;
        }
    }

    public void Start()
    {
        Stop();
        lock (_lock) { _want = false; _itemKey = null; _expired = false; _sent = null; }
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _loop = Task.Run(() => RunAsync(ct));
    }

    async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var delay = 200;
            bool want, act;
            lock (_lock)
            {
                var max = MaxSecondsOverride ?? Math.Clamp(_s.TaMaxSeconds, 10, 900);
                if (_want && (DateTime.UtcNow - _since).TotalSeconds >= max)
                {
                    _want = false; _expired = true;
                    Logger.Write("WARN", $"[TA] maximale duur van {max:0} s bereikt: TA uit.");
                }
                want = _want;
                // Uitgeschakeld en nooit aan geweest: niets sturen. Anders ook bij het starten eenmaal TA uit sturen.
                act = (_s.TaEnabled || _maybeOn) && _sent != want;
                if (act && want) _maybeOn = true;
            }
            try
            {
                if (act)
                {
                    if (await _send(want, ct))
                    {
                        lock (_lock) { _sent = want; if (!want) _maybeOn = false; }
                        Changed?.Invoke(want);
                    }
                    else delay = 2000;      // opnieuw proberen, vooral TA uit mag niet verloren gaan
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
        bool off; lock (_lock) { off = _maybeOn; _want = false; }
        if (!off) return;
        try
        {
            using var t = new CancellationTokenSource(3000);
            var send = Task.Run(() => _send(false, t.Token));
            if (send.Wait(3500) && send.Result) { lock (_lock) { _maybeOn = false; _sent = false; } Changed?.Invoke(false); }
            else Logger.Write("ERR", "[TA] TA uitzetten is niet gelukt: controleer de encoder.");
        }
        catch (Exception ex) { Logger.Write("ERR", $"[TA] TA uitzetten mislukt: {ex.Message}"); }
    }

    public void Dispose() => Stop();
}

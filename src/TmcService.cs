using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace AirMeta;

public enum TmcMode { Cyclic, Once }

/// <summary>Binaire UECP-verbinding (TCP of UDP) naar de UECP-poort van een encoder. Geeft een eventueel antwoord terug.</summary>
public sealed class UecpLink : IDisposable
{
    readonly SemaphoreSlim _gate = new(1, 1);
    TcpClient? _tcp;

    bool Alive()
    {
        try
        {
            var c = _tcp?.Client;
            if (c is null || !c.Connected) return false;
            return !(c.Poll(0, SelectMode.SelectRead) && c.Available == 0);
        }
        catch { return false; }
    }

    void Close() { try { _tcp?.Dispose(); } catch { } _tcp = null; }

    public async Task<byte[]> SendAsync(TransportKind transport, string host, int port, byte[] frame, int ackMs, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (transport == TransportKind.Udp)
            {
                using var udp = new UdpClient();
                udp.Connect(host, port);
                await udp.SendAsync(frame, ct);
                if (ackMs <= 0) return Array.Empty<byte>();
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(ackMs);
                try { return (await udp.ReceiveAsync(cts.Token)).Buffer; }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return Array.Empty<byte>(); }
                catch (SocketException) { return Array.Empty<byte>(); }
            }

            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    if (!Alive())
                    {
                        Close();
                        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        cts.CancelAfter(TimeSpan.FromSeconds(5));
                        var tcp = new TcpClient { NoDelay = true };
                        try { await tcp.ConnectAsync(host, port, cts.Token); }
                        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { tcp.Dispose(); throw new IOException($"verbinden met {host}:{port} mislukt: time-out"); }
                        catch { tcp.Dispose(); throw; }
                        _tcp = tcp;
                    }
                    var ns = _tcp!.GetStream();
                    await ns.WriteAsync(frame, ct);
                    await ns.FlushAsync(ct);
                    return await ReadReplyAsync(ackMs, ct);
                }
                catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException && !ct.IsCancellationRequested)
                {
                    Close();
                    if (attempt >= 1) throw new IOException(ex.Message, ex);
                }
            }
        }
        finally { _gate.Release(); }
    }

    async Task<byte[]> ReadReplyAsync(int ackMs, CancellationToken ct)
    {
        if (ackMs <= 0 || _tcp is null) return Array.Empty<byte>();
        var (data, peerClosed) = await TcpReply.ReadAsync(_tcp, ackMs, ct);
        if (peerClosed) Close();                             // encoder sloot de sessie: geen fout, de volgende keer verbinden we opnieuw
        return data;
    }

    public void Dispose() { Close(); _gate.Dispose(); }
}

/// <summary>
/// Stuurt TMC-berichten (RDS-TMC, groep 8A) en de bijbehorende ODA-groepen (3A) via UECP naar de encoder.
/// AirMeta stelt de berichten zelf niet samen: de 37-bit TMC-sets komen van een TMC-dataprovider (handmatig of via een bestand).
/// </summary>
public sealed class TmcService : IDisposable
{
    const int SetsPerElement = 40;          // 40 sets = 203 bytes: past met een wis-element nog binnen een UECP-bericht van 255 bytes

    readonly AppSettings _s;
    readonly UecpLink _link = new();
    readonly SemaphoreSlim _op = new(1, 1);
    byte _sqc;
    CancellationTokenSource? _cts;
    Task? _loop;
    string? _lastHash;
    internal int PollMs = 5000;

    readonly NdwClient _ndw = new();

    public TmcService(AppSettings s) { _s = s; }

    public Task<string> FetchNdwAsync(CancellationToken ct) => _ndw.GetTextAsync(_s.TmcNdwRoads, _s.TmcNdwMax, ct);

    byte NextSqc() { _sqc = (byte)(_sqc >= 255 ? 1 : _sqc + 1); return _sqc; }   // 01..FF (00 = niet gebruikt)

    /// <summary>Geeft de reden waarom er niet verstuurd mag worden, of null als alles klopt.</summary>
    public string? Check()
    {
        if (!_s.TmcConfirmed) return "TMC-verzenden staat uit: vink 'Verzenden toestaan' aan.";
        return CheckConnection();
    }

    public string? CheckConnection()
    {
        if (string.IsNullOrWhiteSpace(_s.TmcHost)) return "Vul het IP-adres van de encoder in.";
        if (_s.TmcPort is < 1 or > 65535) return "Vul de UECP-poort van de encoder in.";
        var host = _s.TmcHost.Trim();
        foreach (var o in _s.Outputs)
            if (o.Port == _s.TmcPort && string.Equals(o.Host.Trim(), host, StringComparison.OrdinalIgnoreCase))
                return $"Poort {_s.TmcPort} is al de ASCII-poort van uitgang '{o.Name}'. TMC gaat via een UECP-poort, niet via Port AS.";
        return null;
    }

    async Task<bool> SendMessageAsync(byte[] message, string what, CancellationToken ct)
    {
        var frame = Uecp.BuildFrame(_s.TmcSite, _s.TmcEncoder, NextSqc(), message);
        try
        {
            var reply = await _link.SendAsync(_s.TmcTransport, _s.TmcHost.Trim(), _s.TmcPort, frame, _s.TmcAckMs, ct);
            Logger.Write("TMC", $"> {what}  [{Uecp.Hex(frame)}]" + (reply.Length == 0 ? "  (geen antwoord)" : $"  < {Uecp.Hex(reply)}"));
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return false; }
        catch (Exception ex) { Logger.Write("ERR", $"[TMC] verzenden mislukt: {ex.Message}"); return false; }
    }

    /// <summary>TA (en TP) zetten op de huidige dataset en hoofdzender (UECP MEC 03, DSN 0, PSN 0).</summary>
    public async Task<bool> SetTaAsync(bool ta, CancellationToken ct)
    {
        if (CheckConnection() is { } why) { Logger.Write("ERR", $"[TA] {why}"); return false; }
        return await SendMessageAsync(new byte[] { 0x03, 0x00, 0x00, (byte)((_s.TaTp ? 2 : 0) | (ta ? 1 : 0)) }, ta ? "TA aan" : "TA uit", ct);
    }

    /// <summary>Een dataset van de encoder on air zetten (UECP MEC 1C).</summary>
    public async Task<bool> SelectDataSetAsync(int dataset, CancellationToken ct)
    {
        if (dataset is < 1 or > 253) { Logger.Write("ERR", $"[Station] datasetnummer {dataset} is ongeldig (1..253)."); return false; }
        if (CheckConnection() is { } why) { Logger.Write("ERR", $"[Station] {why}"); return false; }
        return await SendMessageAsync(new byte[] { 0x1C, (byte)dataset }, $"dataset {dataset} kiezen", ct);
    }

    /// <summary>
    /// De MPX-ingang van een 2wcom-encoder kiezen. De C04 negeert het standaard UECP-commando (MEC 1D); dit is het
    /// fabrikantcommando (MEC 2D, "RS" 02 &lt;ingang&gt;) dat ARCOS Config zelf gebruikt, via de configuratiepoort (TCP).
    /// </summary>
    public async Task<bool> SelectReferenceInputAsync(int input, CancellationToken ct)
    {
        if (input is < 1 or > 2) { Logger.Write("ERR", $"[Station] MPX-ingang {input} is ongeldig (1 of 2)."); return false; }
        if (string.IsNullOrWhiteSpace(_s.TmcHost) || _s.MpxPort is < 1 or > 65535) { Logger.Write("ERR", "[Station] vul het IP-adres van de encoder en de configuratiepoort in (pagina TMC)."); return false; }
        var frame = Uecp.BuildFrame(_s.TmcSite, _s.TmcEncoder, NextSqc(), new byte[] { 0x2D, 0x04, (byte)'R', (byte)'S', 0x02, (byte)input });
        try
        {
            using var link = new UecpLink();                     // per commando verbinden en weer sluiten, zodat ARCOS de poort kan gebruiken
            var reply = await link.SendAsync(TransportKind.Tcp, _s.TmcHost.Trim(), _s.MpxPort, frame, Math.Max(_s.TmcAckMs, 1000), ct);
            bool ok = Uecp.IsAck(reply);
            Logger.Write(ok ? "TMC" : "ERR", $"> MPX-ingang {input} kiezen  [{Uecp.Hex(frame)}]" + (reply.Length == 0 ? "  (geen antwoord)" : $"  < {Uecp.Hex(reply)}") + (ok ? "  OK" : "  niet bevestigd"));
            return ok;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return false; }
        catch (Exception ex) { Logger.Write("ERR", $"[Station] MPX-ingang kiezen mislukt: {ex.Message}"); return false; }
    }

    /// <summary>Verpakt message elements in UECP-berichten van maximaal 255 bytes (een element wordt nooit gesplitst).</summary>
    static List<byte[]> Pack(IEnumerable<byte[]> elements)
    {
        var res = new List<byte[]>(); var cur = new List<byte>();
        foreach (var e in elements)
        {
            if (cur.Count + e.Length > 255) { res.Add(cur.ToArray()); cur.Clear(); }
            cur.AddRange(e);
        }
        if (cur.Count > 0) res.Add(cur.ToArray());
        return res;
    }

    /// <summary>De ODA-groepen (bijvoorbeeld 3A met de TMC-AID) in de free-format buffer van de encoder zetten.</summary>
    public async Task<bool> SendOdaAsync(CancellationToken ct)
    {
        var errs = new List<string>(); var groups = TmcParser.ParseOda(_s.TmcOdaGroups, errs);
        foreach (var e in errs) Logger.Write("ERR", $"[TMC] ODA-groepen: {e}");
        if (errs.Count > 0) return false;
        if (groups.Count == 0) { Logger.Write("INFO", "[TMC] geen ODA-groepen ingesteld; die worden dan door de encoder zelf gestuurd (ARCOS Config)."); return true; }
        if (Check() is { } why) { Logger.Write("ERR", $"[TMC] {why}"); return false; }

        await _op.WaitAsync(ct);
        try { return await SendOdaBufferAsync(groups, _s.RtPlusEnabled, ct); }
        finally { _op.Release(); }
    }

    /// <summary>
    /// TMC en RT+ delen de 3A-buffer van de encoder. Daarom wordt die altijd in zijn geheel opnieuw opgebouwd,
    /// anders wist de een de aankondiging van de ander.
    /// </summary>
    async Task<bool> SendOdaBufferAsync(List<OdaGroup> tmcGroups, bool rtPlus, CancellationToken ct, params byte[][] extra)
    {
        var groups = new List<OdaGroup>(tmcGroups);
        if (rtPlus) groups.Add(RtPlusService.Announcement);
        var elements = new List<byte[]>();
        foreach (var key in groups.Select(g => (g.GroupType, g.VersionB)).Append((3, false)).Distinct())   // eerst leegmaken: zo stapelt een herhaalde verzending niet op
            elements.Add(Uecp.FreeFormatGroup(key.Item1, key.Item2, Uecp.Buffer.RemoveAll, 0, 0, 0));
        foreach (var g in groups)
            elements.Add(Uecp.FreeFormatGroup(g.GroupType, g.VersionB, Uecp.Buffer.Cyclic, g.Block2, g.Block3, g.Block4));
        elements.AddRange(extra);
        bool ok = true; int i = 0;
        foreach (var msg in Pack(elements)) ok &= await SendMessageAsync(msg, (rtPlus || extra.Length > 0 ? "ODA/RT+" : "ODA-groepen") + $" ({groups.Count})" + (++i > 1 ? $" deel {i}" : ""), ct);
        return ok;
    }

    /// <summary>RT+ tags (groep 11A) plus de 3A-aankondiging. null = RT+ weer uit de encoder halen.</summary>
    public async Task<bool> SetRtPlusAsync((int B2, int B3, int B4)? tags, CancellationToken ct)
    {
        if (CheckConnection() is { } why) { Logger.Write("ERR", $"[RT+] {why}"); return false; }
        var tmc = _s.TmcConfirmed ? TmcParser.ParseOda(_s.TmcOdaGroups, new List<string>()) : new List<OdaGroup>();
        var extra = new List<byte[]> { Uecp.FreeFormatGroup(11, false, Uecp.Buffer.RemoveAll, 0, 0, 0) };
        if (tags is { } t) extra.Add(Uecp.FreeFormatGroup(11, false, Uecp.Buffer.Cyclic, t.B2, t.B3, t.B4));
        await _op.WaitAsync(ct);
        try { return await SendOdaBufferAsync(tmc, tags is not null, ct, extra.ToArray()); }
        finally { _op.Release(); }
    }

    /// <summary>De TMC-sets naar de encoder. Cyclisch: de buffer wordt eerst leeggemaakt en daarna volledig vervangen. Eenmalig: de sets worden toegevoegd en na de herhalingen verwijderd.</summary>
    public async Task<bool> SendTmcAsync(string? groupsText, CancellationToken ct)
    {
        var errs = new List<string>(); var sets = TmcParser.ParseGroups(groupsText ?? _s.TmcGroups, errs);
        foreach (var e in errs) Logger.Write("ERR", $"[TMC] groepen: {e}");
        if (errs.Count > 0) return false;
        if (Check() is { } why) { Logger.Write("ERR", $"[TMC] {why}"); return false; }
        if (sets.Count == 0) return await ClearAsync(ct);                     // lege lijst = buffer legen (berichten opgeheven)
        if (sets.Count > 16) Logger.Write("WARN", $"[TMC] {sets.Count} groepen: sommige encoders hebben een buffer van 16 groepen. Past het niet, dan vallen berichten weg.");

        await _op.WaitAsync(ct);
        try
        {
            bool cyclic = _s.TmcMode == TmcMode.Cyclic;
            var buffer = cyclic ? Uecp.Buffer.Cyclic : Uecp.Buffer.Once;
            var elements = new List<byte[]>();
            if (cyclic) elements.Add(Uecp.TmcClear());
            for (int i = 0; i < sets.Count; i += SetsPerElement)
                elements.Add(Uecp.TmcAdd(buffer, _s.TmcRepeats, _s.TmcUrgent, sets.Skip(i).Take(SetsPerElement).ToList()));
            bool ok = true; int part = 0;
            foreach (var msg in Pack(elements))
                ok &= await SendMessageAsync(msg, $"TMC {(cyclic ? "cyclisch" : "eenmalig")}, {sets.Count} bericht(en)" + (++part > 1 ? $" deel {part}" : ""), ct);
            return ok;
        }
        finally { _op.Release(); }
    }

    public async Task<bool> ClearAsync(CancellationToken ct)
    {
        if (Check() is { } why) { Logger.Write("ERR", $"[TMC] {why}"); return false; }
        await _op.WaitAsync(ct);
        try { return await SendMessageAsync(Uecp.TmcClear(), "TMC-buffer wissen", ct); }
        finally { _op.Release(); }
    }

    // ---- automatisch: bij Start en bij wijzigingen in het bronbestand ----
    public void Start()
    {
        Stop();
        if (!_s.TmcAutoOnStart && !_s.TmcNdw && string.IsNullOrWhiteSpace(_s.TmcFilePath)) return;
        _cts = new CancellationTokenSource(); _lastHash = null;
        var ct = _cts.Token;
        _loop = Task.Run(() => RunAsync(ct));
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _loop?.Wait(1500); } catch { }
        _cts?.Dispose(); _cts = null; _loop = null;
    }

    internal async Task RunAsync(CancellationToken ct)
    {
        bool firstDone = false;
        while (!ct.IsCancellationRequested)
        {
            bool ok = true;
            try
            {
                string? fileText = null;
                if (_s.TmcNdw)
                {
                    var text = await FetchNdwAsync(ct);             // mislukt dit, dan blijft de vorige lijst in de encoder staan
                    var h = "ndw:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
                    if (!firstDone && _s.TmcAutoOnStart) ok &= await SendOdaAsync(ct);
                    if (ok && _lastHash != h)
                    {
                        Logger.Write("TMC", $"NDW: {(text.Length == 0 ? 0 : text.Split('\n').Length)} bericht(en)");
                        ok &= await SendTmcAsync(text, ct);
                        if (ok) _lastHash = h;
                    }
                    if (ok) firstDone = true;
                    await Task.Delay(ok ? 60_000 : 30_000, ct);
                    continue;
                }
                if (!string.IsNullOrWhiteSpace(_s.TmcFilePath))
                {
                    try { if (File.Exists(_s.TmcFilePath)) fileText = File.ReadAllText(_s.TmcFilePath, Encoding.UTF8); }
                    catch (Exception ex) { Logger.Write("WARN", $"[TMC] bronbestand lezen mislukt: {ex.Message}"); }
                }
                var hash = fileText is null ? "(geen bestand)" : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fileText)));
                bool changed = _lastHash != hash;
                if (!firstDone && _s.TmcAutoOnStart) ok &= await SendOdaAsync(ct);
                if (ok && (changed || (!firstDone && _s.TmcAutoOnStart)))
                {
                    if (fileText is not null || string.IsNullOrWhiteSpace(_s.TmcFilePath))
                    {
                        if (fileText is not null) Logger.Write("TMC", $"bronbestand gewijzigd: {Path.GetFileName(_s.TmcFilePath)}");
                        ok &= await SendTmcAsync(fileText, ct);
                    }
                    if (ok) _lastHash = hash;
                }
                if (ok) firstDone = true;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) { Logger.Write("ERR", $"[TMC] {ex.Message}"); ok = false; }
            try { await Task.Delay(ok ? PollMs : Math.Max(PollMs, 15000), ct); } catch (OperationCanceledException) { return; }
        }
    }

    public void Dispose() { Stop(); _link.Dispose(); _ndw.Dispose(); }
}

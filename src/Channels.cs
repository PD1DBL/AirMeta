using System.Net.Sockets;
using System.Text;

namespace AirMeta;

public enum ConnState { Offline, Connecting, Connected, Fault }

/// <summary>De andere kant sloot de verbinding (EOF) tijdens het wachten op een antwoord.</summary>
public sealed class PeerClosedException : IOException { public PeerClosedException() : base("Verbinding door encoder gesloten.") { } }

public interface IOutputChannel : IDisposable
{
    ConnState State { get; }
    event Action<ConnState, string>? StateChanged;
    bool IsConnected { get; }
    Task ConnectAsync(string host, int port, CancellationToken ct);
    Task<List<string>> SendAsync(string host, int port, IReadOnlyList<string> lines, string terminator, int ackTimeoutMs, CancellationToken ct);
    void Disconnect();
}

/// <summary>TCP-client naar een encoder/zender. Herverbindt op verzoek; gooit nooit onverwerkt door naar de UI-thread.</summary>
public sealed class TcpChannel : IOutputChannel
{
    readonly SemaphoreSlim _gate = new(1, 1);
    TcpClient? _tcp;
    NetworkStream? _ns;

    public ConnState State { get; private set; } = ConnState.Offline;
    public event Action<ConnState, string>? StateChanged;

    void SetState(ConnState s, string detail) { State = s; StateChanged?.Invoke(s, detail); }

    public bool IsConnected
    {
        get
        {
            try
            {
                var c = _tcp?.Client;
                if (c is null || !c.Connected) return false;
                return !(c.Poll(0, SelectMode.SelectRead) && c.Available == 0); // peer heeft gesloten
            }
            catch { return false; }
        }
    }

    public async Task ConnectAsync(string host, int port, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try { await ConnectCoreAsync(host, port, ct); }
        finally { _gate.Release(); }
    }

    async Task ConnectCoreAsync(string host, int port, CancellationToken ct)
    {
        CloseCore();
        SetState(ConnState.Connecting, $"{host}:{port}");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(4));
        var tcp = new TcpClient { NoDelay = true };
        try
        {
            await tcp.ConnectAsync(host, port, cts.Token);
            tcp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
            _tcp = tcp; _ns = tcp.GetStream();
            SetState(ConnState.Connected, $"{host}:{port}");
        }
        catch (Exception ex)
        {
            tcp.Dispose();
            ct.ThrowIfCancellationRequested();
            var msg = ex is OperationCanceledException ? "time-out" : ex.Message;
            SetState(ConnState.Fault, msg);
            throw new IOException($"Verbinden met {host}:{port} mislukt: {msg}", ex);
        }
    }

    /// <summary>Verstuurt regels en geeft per regel het (optionele) antwoord terug. Eén herverbindpoging bij een dode sessie.</summary>
    public async Task<List<string>> SendAsync(string host, int port, IReadOnlyList<string> lines, string terminator, int ackTimeoutMs, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            for (int attempt = 0; ; attempt++)
            {
                bool fresh = false;
                var replies = new List<string>();
                try
                {
                    if (!IsConnected) { await ConnectCoreAsync(host, port, ct); fresh = true; }
                    DrainUnsolicited();
                    replies.Clear();
                    foreach (var line in lines)
                    {
                        var bytes = Encoding.Latin1.GetBytes(line + terminator);
                        await _ns!.WriteAsync(bytes, ct);
                        await _ns.FlushAsync(ct);
                        replies.Add(await ReadReplyAsync(ackTimeoutMs, ct));
                    }
                    return replies;
                }
                catch (PeerClosedException) when (fresh && !ct.IsCancellationRequested)
                {
                    // Net verbonden en de encoder sluit direct na ons commando: geen dode sessie, dus niet opnieuw sturen.
                    CloseCore(); SetState(ConnState.Offline, "gesloten door encoder");
                    while (replies.Count < lines.Count) replies.Add("");
                    return replies;
                }
                catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException && !ct.IsCancellationRequested)
                {
                    CloseCore();
                    SetState(ConnState.Fault, ex.Message);
                    if (attempt >= 1) throw;
                    Logger.Write("WARN", $"Sessie naar de encoder verbroken ({ex.Message}); opnieuw verbinden.");
                }
            }
        }
        finally { _gate.Release(); }
    }

    void DrainUnsolicited()
    {
        try
        {
            var buf = new byte[512];
            while (_ns is { DataAvailable: true }) _ns.Read(buf, 0, buf.Length);
        }
        catch { }
    }

    async Task<string> ReadReplyAsync(int timeoutMs, CancellationToken ct)
    {
        if (timeoutMs <= 0 || _ns is null) return "";
        var sb = new StringBuilder();
        var buf = new byte[512];
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        try
        {
            while (true)
            {
                int n = await _ns.ReadAsync(buf, cts.Token);
                if (n == 0) throw new PeerClosedException();
                sb.Append(Encoding.Latin1.GetString(buf, 0, n));
                if (!_ns.DataAvailable) { await Task.Delay(40, ct); if (!_ns.DataAvailable) break; }
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { /* geen (meer) antwoord binnen time-out */ }
        return sb.ToString().Trim();
    }

    public void Disconnect()
    {
        _gate.Wait();
        try { CloseCore(); SetState(ConnState.Offline, "verbroken"); }
        finally { _gate.Release(); }
    }

    void CloseCore()
    {
        try { _ns?.Dispose(); } catch { }
        try { _tcp?.Dispose(); } catch { }
        _ns = null; _tcp = null;
    }

    public void Dispose() { CloseCore(); _gate.Dispose(); }
}

/// <summary>UDP: verbindingsloos; elke regel is een datagram. Een antwoord wordt (indien binnen de time-out) gelogd.</summary>
public sealed class UdpChannel : IOutputChannel
{
    public ConnState State { get; private set; } = ConnState.Offline;
    public event Action<ConnState, string>? StateChanged;
    public bool IsConnected => true;   // niets te onderhouden

    public Task ConnectAsync(string host, int port, CancellationToken ct) => Task.CompletedTask;

    public async Task<List<string>> SendAsync(string host, int port, IReadOnlyList<string> lines, string terminator, int ackTimeoutMs, CancellationToken ct)
    {
        var replies = new List<string>();
        try
        {
            using var udp = new UdpClient();
            udp.Connect(host, port);
            foreach (var line in lines)
            {
                var bytes = Encoding.Latin1.GetBytes(line + terminator);
                await udp.SendAsync(bytes, ct);
                string reply = "";
                if (ackTimeoutMs > 0)
                {
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    cts.CancelAfter(ackTimeoutMs);
                    try { var r = await udp.ReceiveAsync(cts.Token); reply = Encoding.Latin1.GetString(r.Buffer).Trim(); }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
                    catch (SocketException) { /* ICMP unreachable e.d.: geen antwoord */ }
                }
                replies.Add(reply);
            }
            Set(ConnState.Connected, "UDP verzonden");
            return replies;
        }
        catch (Exception ex) when (ex is SocketException or IOException)
        {
            Set(ConnState.Fault, ex.Message);
            throw new IOException($"UDP naar {host}:{port} mislukt: {ex.Message}", ex);
        }
    }

    void Set(ConnState s, string d) { State = s; StateChanged?.Invoke(s, d); }
    public void Disconnect() { State = ConnState.Offline; StateChanged?.Invoke(State, "UDP"); }
    public void Dispose() { }
}

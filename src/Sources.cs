using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace AirMeta;

/// <summary>Bron die zelf wijzigingen aanlevert (bestand, HTTP, netwerk). null = niets/pauze/geen metadata.</summary>
public interface IPushSource
{
    string Name { get; }
    Task RunAsync(Func<PlaybackInfo?, Task> onUpdate, CancellationToken ct);
}

/// <summary>Zet tekst uit een playout-export om naar een PlaybackInfo. Ondersteund: "Artiest - Titel", "Artiest|Titel", JSON en eenvoudige XML.</summary>
public static class NowPlayingParser
{
    static readonly string[] ArtistKeys = { "artist", "performer", "interpret", "artiest" };
    static readonly string[] TitleKeys = { "title", "song", "track", "titel", "name" };
    static readonly string[] TextKeys = { "text", "nowplaying", "now_playing", "rt", "display" };

    public static PlaybackInfo? Create(string? artist, string? title, int durationMs = 0)
    {
        artist = (artist ?? "").Trim(); title = (title ?? "").Trim();
        if (artist.Length == 0 && title.Length == 0) return null;
        var id = "p:" + Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(artist + "|" + title)))[..12];
        return new PlaybackInfo { IsPlaying = true, TrackId = id, Artist = artist, Title = title, DurationMs = durationMs, ItemType = "external" };
    }

    public static PlaybackInfo? Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        raw = raw.Trim('\uFEFF', ' ', '\t', '\r', '\n');
        try
        {
            if (raw.StartsWith('{')) return FromJson(raw);
            if (raw.StartsWith('<')) return FromXml(raw);
        }
        catch (Exception ex) { Logger.Write("WARN", $"Bronformaat niet te lezen ({ex.GetType().Name}); als platte tekst behandeld."); }
        var line = raw.Replace("\r", "").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
        return FromLine(line, 0);
    }

    static PlaybackInfo? FromLine(string line, int dur)
    {
        if (line.Length == 0) return null;
        int i = line.IndexOf(" - ", StringComparison.Ordinal);
        if (i > 0) return Create(line[..i], line[(i + 3)..], dur);
        i = line.IndexOf('|');
        if (i > 0) return Create(line[..i], line[(i + 1)..], dur);
        return Create("", line, dur);
    }

    static PlaybackInfo? FromJson(string raw)
    {
        using var doc = JsonDocument.Parse(raw);
        var root = doc.RootElement;
        string? Get(string[] keys)
        {
            foreach (var p in root.EnumerateObject())
                if (keys.Contains(p.Name, StringComparer.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String) return p.Value.GetString();
            return null;
        }
        int dur = 0;
        foreach (var p in root.EnumerateObject())
        {
            if (p.Value.ValueKind != JsonValueKind.Number) continue;
            if (p.Name.Equals("duration_ms", StringComparison.OrdinalIgnoreCase)) dur = p.Value.GetInt32();
            else if (p.Name.Equals("duration", StringComparison.OrdinalIgnoreCase)) dur = p.Value.GetInt32() * 1000;
        }
        var artist = Get(ArtistKeys); var title = Get(TitleKeys);
        if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(artist) && Get(TextKeys) is { } txt) return FromLine(txt.Trim(), dur);
        return Create(artist, title, dur);
    }

    static PlaybackInfo? FromXml(string raw)
    {
        var x = XDocument.Parse(raw);
        string? Find(string[] names) => x.Descendants()
            .Where(e => !e.HasElements && names.Contains(e.Name.LocalName, StringComparer.OrdinalIgnoreCase))
            .Select(e => e.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        string? Attr(string[] names) => x.Descendants().SelectMany(e => e.Attributes())
            .Where(a => names.Contains(a.Name.LocalName, StringComparer.OrdinalIgnoreCase)).Select(a => a.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        return Create(Find(ArtistKeys) ?? Attr(ArtistKeys), Find(TitleKeys) ?? Attr(TitleKeys));
    }
}

/// <summary>Leest een bestand dat de playout bijwerkt (elke seconde gecontroleerd; werkt ook op netwerkshares).</summary>
public sealed class FileSource(string path) : IPushSource
{
    public string Name => $"bestand {path}";

    public async Task RunAsync(Func<PlaybackInfo?, Task> onUpdate, CancellationToken ct)
    {
        string? last = null; bool warned = false;
        while (!ct.IsCancellationRequested)
        {
            string? text = null;
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs, new UTF8Encoding(false), true);
                text = await sr.ReadToEndAsync(ct);
                warned = false;
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                if (!warned) { Logger.Write("ERR", $"Bronbestand niet leesbaar: {ex.Message}"); warned = true; }
            }
            if (text is not null && text != last)
            {
                last = text;
                await onUpdate(NowPlayingParser.Parse(text));
            }
            try { await Task.Delay(1000, ct); } catch (OperationCanceledException) { break; }
        }
    }
}

/// <summary>HTTP-endpoint: GET /nowplaying?artist=..&amp;title=.. of ?text=.., POST met tekst/JSON/XML, /clear wist. Optioneel token.</summary>
public sealed class HttpSource(int port, bool listenAll, string token) : IPushSource
{
    public string Name => $"HTTP :{port}";

    public async Task RunAsync(Func<PlaybackInfo?, Task> onUpdate, CancellationToken ct)
    {
        using var listener = new HttpListener();
        bool all = listenAll;
        listener.Prefixes.Add(all ? $"http://+:{port}/" : $"http://127.0.0.1:{port}/");
        try { listener.Start(); }
        catch (HttpListenerException) when (all)
        {
            Logger.Write("WARN", $"HTTP op alle interfaces vereist beheerrechten of: netsh http add urlacl url=http://+:{port}/ user=<gebruiker>. Terugval naar alleen lokaal.");
            listener.Prefixes.Clear(); listener.Prefixes.Add($"http://127.0.0.1:{port}/"); all = false;
            listener.Start();
        }
        Logger.Write("INFO", $"HTTP-bron luistert op {(all ? "alle interfaces" : "127.0.0.1")}:{port}" + (string.IsNullOrEmpty(token) ? " (zonder token)" : " (met token)"));
        using var reg = ct.Register(() => { try { listener.Stop(); } catch { } });

        while (!ct.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try { ctx = await listener.GetContextAsync(); }
            catch (Exception) when (ct.IsCancellationRequested) { break; }
            _ = Task.Run(async () =>
            {
                try { await HandleAsync(ctx, onUpdate); }
                catch (Exception ex) { Logger.Write("ERR", $"HTTP-bron: {ex.Message}"); try { ctx.Response.StatusCode = 500; ctx.Response.Close(); } catch { } }
            }, ct);
        }
    }

    async Task HandleAsync(HttpListenerContext ctx, Func<PlaybackInfo?, Task> onUpdate)
    {
        var req = ctx.Request;
        if (token.Length > 0 && req.QueryString["token"] != token && req.Headers["X-Token"] != token)
        { await Reply(ctx, 401, "unauthorized"); return; }

        var path = req.Url?.AbsolutePath.TrimEnd('/').ToLowerInvariant() ?? "";
        if (path == "/clear") { await onUpdate(null); await Reply(ctx, 200, "cleared"); return; }
        if (path != "/nowplaying" && path != "") { await Reply(ctx, 404, "not found"); return; }

        PlaybackInfo? pb;
        var q = req.QueryString;
        if (q["artist"] is not null || q["title"] is not null) pb = NowPlayingParser.Create(q["artist"], q["title"]);
        else if (q["text"] is not null) pb = NowPlayingParser.Parse(q["text"]);
        else if (req.HasEntityBody)
        {
            using var sr = new StreamReader(req.InputStream, req.ContentEncoding ?? Encoding.UTF8);
            var body = await sr.ReadToEndAsync();
            if (body.Length > 8192) { await Reply(ctx, 413, "too large"); return; }
            pb = NowPlayingParser.Parse(body);
        }
        else { await Reply(ctx, 400, "geef artist/title, text of een body"); return; }
        await onUpdate(pb);
        await Reply(ctx, 200, "ok");
    }

    static async Task Reply(HttpListenerContext ctx, int code, string text)
    {
        var b = Encoding.UTF8.GetBytes(text);
        ctx.Response.StatusCode = code; ctx.Response.ContentType = "text/plain; charset=utf-8"; ctx.Response.ContentLength64 = b.Length;
        await ctx.Response.OutputStream.WriteAsync(b);
        ctx.Response.Close();
    }
}

/// <summary>Netwerkbron: regels tekst via TCP en/of UDP (poort gedeeld). Elke regel = een update; lege regel = wissen.</summary>
public sealed class NetSource(int port, bool listenAll) : IPushSource
{
    public string Name => $"netwerk :{port}";

    public async Task RunAsync(Func<PlaybackInfo?, Task> onUpdate, CancellationToken ct)
    {
        var ip = listenAll ? IPAddress.Any : IPAddress.Loopback;
        var tcp = new TcpListener(ip, port);
        tcp.Start();
        var udp = new UdpClient(new IPEndPoint(ip, port));
        Logger.Write("INFO", $"Netwerkbron luistert (TCP+UDP) op {(listenAll ? "alle interfaces" : "127.0.0.1")}:{port}");
        using var reg = ct.Register(() => { try { tcp.Stop(); } catch { } try { udp.Close(); } catch { } });

        var udpTask = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try { var r = await udp.ReceiveAsync(ct); await onUpdate(NowPlayingParser.Parse(Encoding.UTF8.GetString(r.Buffer))); }
                catch (Exception) when (ct.IsCancellationRequested) { break; }
                catch (Exception ex) { Logger.Write("ERR", $"UDP-bron: {ex.Message}"); await Task.Delay(1000, ct); }
            }
        }, ct);

        while (!ct.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await tcp.AcceptTcpClientAsync(ct); }
            catch (Exception) when (ct.IsCancellationRequested) { break; }
            _ = Task.Run(async () =>
            {
                using (c)
                {
                    try
                    {
                        using var sr = new StreamReader(c.GetStream(), new UTF8Encoding(false));
                        while (!ct.IsCancellationRequested && await sr.ReadLineAsync(ct) is { } line)
                            await onUpdate(NowPlayingParser.Parse(line));
                    }
                    catch (Exception ex) when (!ct.IsCancellationRequested) { Logger.Write("WARN", $"TCP-bron: {ex.Message}"); }
                }
            }, ct);
        }
        try { await udpTask; } catch { }
    }
}

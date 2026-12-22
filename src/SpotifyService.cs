using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AirMeta;

public sealed class SpotifyAuthException(string message) : Exception(message);
public sealed class SpotifyRateLimitException(TimeSpan retryAfter) : Exception($"Spotify rate limit, wacht {retryAfter.TotalSeconds:0}s")
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}

public sealed class PlaybackInfo
{
    public bool IsPlaying { get; init; }
    public string? TrackId { get; init; }
    public string Artist { get; init; } = "";
    public string Title { get; init; } = "";
    public int DurationMs { get; init; }
    public int ProgressMs { get; init; }
    public string ItemType { get; init; } = "";   // track | episode | ad | unknown
    public string? DeviceName { get; init; }
    public bool HasMetadata => !string.IsNullOrWhiteSpace(TrackId) && !string.IsNullOrWhiteSpace(Title);
}

sealed record TokenData(string AccessToken, string? RefreshToken, DateTimeOffset ExpiresAt);

/// <summary>Spotify Authorization Code + PKCE (geen client secret). Tokens DPAPI-beschermd in %LOCALAPPDATA%\AirMeta.</summary>
public sealed class SpotifyService : IDisposable
{
    public const string RedirectUri = "http://127.0.0.1:8888/callback";
    const string Scopes = "user-read-currently-playing user-read-playback-state";
    static string TokenPath => Path.Combine(AppSettings.Dir, "spotify.tokens");

    readonly AppSettings _settings;
    readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };
    readonly SemaphoreSlim _tokenLock = new(1, 1);
    TokenData? _tokens;

    public string? AccountName { get; private set; }
    public bool IsAuthorized => _tokens?.RefreshToken is not null;

    public SpotifyService(AppSettings settings)
    {
        _settings = settings;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("AirMeta-Bridge/0.4");
        LoadTokens();
    }

    // ---------- login ----------
    public async Task LoginAsync(CancellationToken ct)
    {
        var clientId = _settings.SpotifyClientId.Trim();
        if (clientId.Length == 0) throw new InvalidOperationException("Vul eerst je Spotify Client ID in (Spotify Developer Dashboard).");

        var verifier = Base64Url(RandomNumberGenerator.GetBytes(64));
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var state = Base64Url(RandomNumberGenerator.GetBytes(16));

        var url = "https://accounts.spotify.com/authorize?" + Form(new()
        {
            ["client_id"] = clientId,
            ["response_type"] = "code",
            ["redirect_uri"] = RedirectUri,
            ["scope"] = Scopes,
            ["code_challenge_method"] = "S256",
            ["code_challenge"] = challenge,
            ["state"] = state,
        });

        using var listener = new HttpListener();
        listener.Prefixes.Add("http://127.0.0.1:8888/");
        try { listener.Start(); }
        catch (HttpListenerException ex) { throw new InvalidOperationException($"Poort 8888 niet beschikbaar voor de OAuth-callback: {ex.Message}"); }

        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        using var reg = timeout.Token.Register(() => { try { listener.Stop(); } catch { } });

        string? code = null, error = null;
        while (code is null && error is null)
        {
            HttpListenerContext ctx;
            try { ctx = await listener.GetContextAsync(); }
            catch (Exception) when (timeout.IsCancellationRequested)
            {
                ct.ThrowIfCancellationRequested();
                throw new TimeoutException("Spotify-login time-out (3 minuten).");
            }
            var q = ctx.Request.QueryString;
            if (ctx.Request.Url?.AbsolutePath != "/callback") { ctx.Response.StatusCode = 404; ctx.Response.Close(); continue; }
            if (q["state"] != state) error = "Ongeldige state in callback.";
            else if (q["error"] is { Length: > 0 } e) error = e;
            else code = q["code"];
            await Respond(ctx, code is not null ? "Spotify gekoppeld. Je kunt dit venster sluiten." : $"Login mislukt: {error}");
        }
        if (code is null) throw new SpotifyAuthException($"Spotify-autorisatie geweigerd: {error}");

        var json = await PostTokenAsync(new()
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = RedirectUri,
            ["client_id"] = clientId,
            ["code_verifier"] = verifier,
        }, ct);
        _tokens = ParseToken(json, null);
        SaveTokens();
        await TryLoadAccountAsync(ct);
    }

    public void Logout()
    {
        _tokens = null; AccountName = null;
        try { File.Delete(TokenPath); } catch { }
    }

    // ---------- playback ----------
    /// <summary>Null = geen actieve playback (HTTP 204).</summary>
    public async Task<PlaybackInfo?> GetPlaybackAsync(CancellationToken ct)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            var token = await GetAccessTokenAsync(ct, force: attempt > 0);
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.spotify.com/v1/me/player/currently-playing?additional_types=track,episode");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resp = await _http.SendAsync(req, ct);

            switch (resp.StatusCode)
            {
                case HttpStatusCode.NoContent: return null;
                case HttpStatusCode.OK: return Parse(await resp.Content.ReadAsStringAsync(ct));
                case HttpStatusCode.Unauthorized when attempt == 0: continue; // één keer verversen
                case HttpStatusCode.Unauthorized: throw new SpotifyAuthException("Spotify-autorisatie ongeldig. Verbind opnieuw.");
                case HttpStatusCode.Forbidden:
                    throw new SpotifyAuthException("Spotify 403: account niet toegestaan voor deze app (Developer Dashboard > User Management) of scopes ontbreken.");
                case HttpStatusCode.TooManyRequests:
                    var ra = resp.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(10);
                    throw new SpotifyRateLimitException(ra);
                default:
                    throw new HttpRequestException($"Spotify API-fout {(int)resp.StatusCode} {resp.ReasonPhrase}");
            }
        }
        throw new SpotifyAuthException("Spotify-autorisatie mislukt.");
    }

    static PlaybackInfo Parse(string body)
    {
        using var doc = JsonDocument.Parse(body);
        var r = doc.RootElement;
        bool playing = r.TryGetProperty("is_playing", out var ip) && ip.GetBoolean();
        int progress = r.TryGetProperty("progress_ms", out var pm) && pm.ValueKind == JsonValueKind.Number ? pm.GetInt32() : 0;
        string type = r.TryGetProperty("currently_playing_type", out var cpt) ? cpt.GetString() ?? "unknown" : "unknown";

        if (!r.TryGetProperty("item", out var item) || item.ValueKind != JsonValueKind.Object)
            return new PlaybackInfo { IsPlaying = playing, ProgressMs = progress, ItemType = type };

        string id = item.TryGetProperty("id", out var idp) && idp.ValueKind == JsonValueKind.String ? idp.GetString()! : "";
        string title = item.TryGetProperty("name", out var np) ? np.GetString() ?? "" : "";
        int dur = item.TryGetProperty("duration_ms", out var dp) ? dp.GetInt32() : 0;
        string artist = "";
        if (item.TryGetProperty("artists", out var arts) && arts.ValueKind == JsonValueKind.Array)
            artist = string.Join(", ", arts.EnumerateArray().Select(a => a.TryGetProperty("name", out var n) ? n.GetString() : null).Where(n => !string.IsNullOrWhiteSpace(n)));
        else if (item.TryGetProperty("show", out var show) && show.TryGetProperty("name", out var sn))
            artist = sn.GetString() ?? "";   // podcast: showtitel

        return new PlaybackInfo { IsPlaying = playing, TrackId = id, Artist = artist, Title = title, DurationMs = dur, ProgressMs = progress, ItemType = type };
    }

    // ---------- tokens ----------
    async Task<string> GetAccessTokenAsync(CancellationToken ct, bool force = false)
    {
        await _tokenLock.WaitAsync(ct);
        try
        {
            if (_tokens is null) throw new SpotifyAuthException("Niet ingelogd bij Spotify.");
            if (!force && _tokens.ExpiresAt > DateTimeOffset.UtcNow.AddSeconds(60)) return _tokens.AccessToken;
            if (_tokens.RefreshToken is null) throw new SpotifyAuthException("Geen refresh token. Verbind opnieuw.");

            try
            {
                var json = await PostTokenAsync(new()
                {
                    ["grant_type"] = "refresh_token",
                    ["refresh_token"] = _tokens.RefreshToken,
                    ["client_id"] = _settings.SpotifyClientId.Trim(),
                }, ct);
                _tokens = ParseToken(json, _tokens.RefreshToken);
                SaveTokens();
                Logger.Write("INFO", "Spotify-token vernieuwd.");
            }
            catch (SpotifyAuthException) { Logout(); throw; }
            return _tokens.AccessToken;
        }
        finally { _tokenLock.Release(); }
    }

    async Task<JsonElement> PostTokenAsync(Dictionary<string, string> form, CancellationToken ct)
    {
        using var resp = await _http.PostAsync("https://accounts.spotify.com/api/token", new FormUrlEncodedContent(form), ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
        {
            if ((int)resp.StatusCode is 400 or 401)
                throw new SpotifyAuthException($"Spotify token-fout: {body}");
            throw new HttpRequestException($"Spotify token-endpoint {(int)resp.StatusCode}");
        }
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.Clone();
    }

    static TokenData ParseToken(JsonElement j, string? oldRefresh)
    {
        var access = j.GetProperty("access_token").GetString()!;
        var refresh = j.TryGetProperty("refresh_token", out var r) ? r.GetString() : oldRefresh;
        int exp = j.TryGetProperty("expires_in", out var e) ? e.GetInt32() : 3600;
        return new TokenData(access, refresh, DateTimeOffset.UtcNow.AddSeconds(exp));
    }

    async Task TryLoadAccountAsync(CancellationToken ct)
    {
        try
        {
            var token = await GetAccessTokenAsync(ct);
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.spotify.com/v1/me");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            AccountName = doc.RootElement.TryGetProperty("display_name", out var dn) && dn.ValueKind == JsonValueKind.String
                ? dn.GetString() : doc.RootElement.GetProperty("id").GetString();
        }
        catch { /* alleen cosmetisch */ }
    }

    public Task RefreshAccountAsync(CancellationToken ct) => IsAuthorized ? TryLoadAccountAsync(ct) : Task.CompletedTask;

    void SaveTokens()
    {
        if (_tokens is null) return;
        Directory.CreateDirectory(AppSettings.Dir);
        var plain = JsonSerializer.SerializeToUtf8Bytes(new { _tokens.AccessToken, _tokens.RefreshToken, _tokens.ExpiresAt });
        File.WriteAllBytes(TokenPath, ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser));
    }

    void LoadTokens()
    {
        try
        {
            if (!File.Exists(TokenPath)) return;
            var plain = ProtectedData.Unprotect(File.ReadAllBytes(TokenPath), null, DataProtectionScope.CurrentUser);
            using var doc = JsonDocument.Parse(plain);
            var r = doc.RootElement;
            _tokens = new TokenData(r.GetProperty("AccessToken").GetString()!, r.GetProperty("RefreshToken").GetString(), r.GetProperty("ExpiresAt").GetDateTimeOffset());
        }
        catch (Exception ex) { Logger.Write("WARN", $"Opgeslagen Spotify-tokens onbruikbaar ({ex.Message}); opnieuw inloggen."); _tokens = null; }
    }

    // ---------- helpers ----------
    static string Form(Dictionary<string, string> d) => string.Join("&", d.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));
    static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    static async Task Respond(HttpListenerContext ctx, string msg)
    {
        var html = $"<!doctype html><meta charset=utf-8><title>AirMeta</title><body style=\"background:#12141a;color:#e6e8ee;font-family:Segoe UI,sans-serif;text-align:center;padding-top:20vh\"><h1>AirMeta</h1><p>{WebUtility.HtmlEncode(msg)}</p>";
        var bytes = Encoding.UTF8.GetBytes(html);
        ctx.Response.ContentType = "text/html; charset=utf-8";
        ctx.Response.ContentLength64 = bytes.Length;
        await ctx.Response.OutputStream.WriteAsync(bytes);
        ctx.Response.Close();
    }

    public void Dispose() { _http.Dispose(); _tokenLock.Dispose(); }
}

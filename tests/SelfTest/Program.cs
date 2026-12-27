using System.Net;
using System.Net.Sockets;
using System.Text;
using AirMeta;

int fail = 0;
void Eq(string name, object? exp, object? act) { if (!Equals(exp, act)) { fail++; Console.WriteLine($"FAIL {name}: verwacht [{exp}] kreeg [{act}]"); } else Console.WriteLine($"ok   {name}"); }

// ---------- RT-compositie ----------
var s = new AppSettings { Prefix = "GURU852 | ", EndText = "GURU852", FallbackText = "GURU852" };
Eq("basis", "GURU852 | Daft Punk - One More Time", RtComposer.Compose(s, "Daft Punk", "One More Time", out _));
Eq("diakrieten", "GURU852 | Beyonce - Halo", RtComposer.Compose(s, "Beyoncé", "Halo", out _));
Eq("typografie", "GURU852 | A - It's \"x\" - y", RtComposer.Compose(s, "A", "It’s “x” – y", out _));
Eq("CRLF-injectie", "GURU852 | X - a b", RtComposer.Compose(s, "X", "a\r\nb", out _));
Eq("CJK", "GURU852 | ? - ?", RtComposer.Compose(s, "東京", "日本", out _));
var long1 = RtComposer.Compose(s, "Artist With A Very Long Name Indeed", "A Title That Is Also Quite Long To Test Cutting", out var tr);
Eq("lengte<=64", true, long1.Length <= 64); Eq("trunc-flag", true, tr);
Eq("template", "DYNRT=hallo", ProtocolFormatter.Render("DYNRT={text}\r\n\r\n", "hallo", "", "", 0)[0]);

// ---------- neutrale standaardwaarden (publieke versie) ----------
Eq("default-prefix-leeg", "", new AppSettings().Prefix);
Eq("default-eindtekst-leeg", "", new AppSettings().EndText);
Eq("default-fallback-leeg", "", new AppSettings().FallbackText);
Eq("default-host-leeg", "", new OutputProfile().Host);

// ---------- twee regels ----------
var tl = new AppSettings { Prefix = "GURU852 | ", EndText = "GURU852", FallbackText = "GURU852", TwoLineMode = true, Line1 = "{artist}", Line2 = "{title}" };
var two = RtComposer.ComposeTwoLines(tl, "Daft Punk", "One More Time", out _);
Eq("2regels-lengte", 32 + "One More Time".Length, two.Length);
Eq("2regels-split", "Daft Punk|One More Time", two[..32].TrimEnd() + "|" + two[32..]);
tl.Line1 = "On air: Muziek"; tl.Line2 = "GURU852";
Eq("2regels-vast", "On air: Muziek".PadRight(32) + "GURU852", RtComposer.ComposeTwoLines(tl, "x", "y", out _));
Eq("2regels-slogan", "BOOST".PadRight(32) + "YOUR LIFE!", RtComposer.FormatFixed(tl, "BOOST | YOUR LIFE!"));
Eq("2regels-lang", true, RtComposer.ComposeTwoLines(new AppSettings { Prefix = "GURU852 | ", EndText = "GURU852", FallbackText = "GURU852", TwoLineMode = true, Line1 = "{artist} - {title}", Line2 = "" }, new string('A', 50), new string('B', 50), out var tr2).Length <= 64 && tr2);
var ov = new AppSettings { Prefix = "GURU852 | ", EndText = "GURU852", FallbackText = "GURU852", TwoLineMode = true };      // standaard: regel 1 = artiest - titel
Eq("regel1-compleet-overloop", "Heel Lange Artiestennaam - Ook Een Lange Titel", RtComposer.ComposeTwoLinesWith(ov, "Heel Lange Artiestennaam", "Ook Een Lange Titel", "SLOGAN", out _));
Eq("regel1-past-met-slogan", "Daft Punk - One More Time".PadRight(32) + "BOOST YOUR LIFE!", RtComposer.ComposeTwoLinesWith(ov, "Daft Punk", "One More Time", "BOOST YOUR LIFE!", out _));
var tl3 = new AppSettings { Prefix = "GURU852 | ", EndText = "GURU852", FallbackText = "GURU852", TwoLineMode = true, Line1 = "On air: {artist} - {title}", Line2 = "GURU852" };
var track3 = RtComposer.ComposeTwoLines(tl3, "Daft Punk", "One More", out _);
var slog3 = RtComposer.FormatFixed(tl3, "On air: {artist} - {title} | BOOST YOUR LIFE!", "Daft Punk", "One More");
Eq("slogan-regel1-gelijk", track3[..32], slog3[..32]);
Eq("slogan-regel2-wisselt", "GURU852|BOOST YOUR LIFE!", track3[32..] + "|" + slog3[32..]);
Eq("1regel-slogan-ongemoeid", "A | B", RtComposer.FormatFixed(new AppSettings { Prefix = "GURU852 | ", EndText = "GURU852", FallbackText = "GURU852" }, "A | B"));

// ---------- simulator ----------
var sim = new AppSettings { Prefix = "GURU852 | ", EndSwitchSeconds = 10, EndText = "GURU852", RotationEnabled = true, TrackSeconds = 20, SloganSeconds = 6, Slogans = "BOOST YOUR LIFE!\nSTATION", OnPause = PauseBehavior.SendFallbackText, FallbackText = "GURU852 FM" };
var ss = RtSimulator.Build(sim, "Daft Punk", "One More Time", 60);
Eq("sim-eerste-track", "GURU852 | Daft Punk - One More Time", ss[0].Text);
Eq("sim-slogan-op-20s", true, ss.Any(g => g.Kind == SimKind.Slogan && g.Text == "BOOST YOUR LIFE!" && g.Start == 20));
Eq("sim-slogan-6s", true, ss.First(g => g.Kind == SimKind.Slogan).End - ss.First(g => g.Kind == SimKind.Slogan).Start == 6);
Eq("sim-einde-eigen-tekst", true, ss.Any(g => g.Kind == SimKind.EndText && g.Text == "GURU852" && g.Start == 50));
Eq("sim-pauze-fallback", "GURU852 FM", ss[^1].Text);
Eq("sim-commando", "DYNRT=GURU852 FM", RtSimulator.Commands(ss[^1], null)[0]);
var s2 = RtSimulator.Build(new AppSettings { Prefix = "GURU852 | ", EndText = "GURU852", FallbackText = "GURU852", TwoLineMode = true, RotationEnabled = true, SloganSeconds = 99, TwoLineSeconds = 5, Slogans = "STATION\nBOOST", EndSwitchSeconds = 0, OnPause = PauseBehavior.DoNothing }, "Daft Punk", "One More Time", 20);
Eq("sim-2regels", "Daft Punk - One More Time|STATION", s2[0].Text[..32].TrimEnd() + "|" + s2[0].Text[32..]);
Eq("sim-2regels-wissel", "BOOST", s2[1].Text[32..]);
Eq("sim-geen-commando-bij-niets", 0, RtSimulator.Commands(s2[^1], null).Count);
Eq("sim-nieuwe-track-vertraging", SimKind.EndText, RtSimulator.Build(new AppSettings { Prefix = "GURU852 | ", FallbackText = "GURU852", NewTrackDelaySeconds = 3, EndText = "X", EndSwitchSeconds = 0 }, "A", "B", 100)[0].Kind);

// ---------- bronformaten ----------
var pp = NowPlayingParser.Parse("Daft Punk - One More Time\r\nvolgende regel");
Eq("parse-tekst", "Daft Punk|One More Time", pp?.Artist + "|" + pp?.Title);
pp = NowPlayingParser.Parse("Artiest|Titel"); Eq("parse-pipe", "Artiest|Titel", pp?.Artist + "|" + pp?.Title);
pp = NowPlayingParser.Parse("Alleen titel"); Eq("parse-titel", "|Alleen titel", pp?.Artist + "|" + pp?.Title);
pp = NowPlayingParser.Parse("{\"Artist\":\"A\",\"Title\":\"B\",\"duration\":200}"); Eq("parse-json", "A|B|200000", pp?.Artist + "|" + pp?.Title + "|" + pp?.DurationMs);
pp = NowPlayingParser.Parse("{\"text\":\"X - Y\"}"); Eq("parse-json-text", "X|Y", pp?.Artist + "|" + pp?.Title);
pp = NowPlayingParser.Parse("<?xml version=\"1.0\"?><np><item><artist>Foo</artist><title>Bar</title></item></np>"); Eq("parse-xml", "Foo|Bar", pp?.Artist + "|" + pp?.Title);
Eq("parse-leeg", true, NowPlayingParser.Parse("  \r\n") is null);
Eq("parse-zelfde-id", NowPlayingParser.Parse("A - B")?.TrackId, NowPlayingParser.Parse("A - B")?.TrackId);

// ---------- migratie oude (vlakke) instellingen ----------
var legacy = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{\"EncoderIp\":\"1.2.3.4\",\"PortAs\":7000,\"CommandTemplate\":\"X={text}\",\"ProtocolVerified\":true}")!;
typeof(AppSettings).GetMethod("MigrateLegacy", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(legacy, null);
Eq("migratie", "1.2.3.4:7000|X={text}|True", legacy.Outputs[0].Host + ":" + legacy.Outputs[0].Port + "|" + legacy.Outputs[0].CommandTemplate + "|" + legacy.Outputs[0].ProtocolVerified);

// ---------- TCP-kanaal ----------
var lst = new TcpListener(IPAddress.Loopback, 0); lst.Start(); int port = ((IPEndPoint)lst.LocalEndpoint).Port;
var got = new List<string>();
_ = Task.Run(async () => { while (true) { var c = await lst.AcceptTcpClientAsync(); _ = Task.Run(async () => { var ns = c.GetStream(); var b = new byte[256]; int n; while ((n = await ns.ReadAsync(b)) > 0) { lock (got) got.Add(Encoding.ASCII.GetString(b, 0, n)); await ns.WriteAsync(Encoding.ASCII.GetBytes("OK\r\n")); } }); } });
using var cl = new TcpChannel();
var r = await cl.SendAsync("127.0.0.1", port, new[] { "DYNRT=hi" }, "\r\n", 300, CancellationToken.None);
Eq("ack", "OK", r[0]); Eq("tx", "DYNRT=hi\r\n", got[0]); Eq("state", ConnState.Connected, cl.State);
lst.Stop(); cl.Disconnect();
lst = new TcpListener(IPAddress.Loopback, port); lst.Start();
_ = Task.Run(async () => { var c = await lst.AcceptTcpClientAsync(); var ns = c.GetStream(); var b = new byte[256]; int n = await ns.ReadAsync(b); await ns.WriteAsync(Encoding.ASCII.GetBytes("OK\r\n")); });
r = await cl.SendAsync("127.0.0.1", port, new[] { "DYNRT=again" }, "\r\n", 300, CancellationToken.None);
Eq("reconnect", "OK", r[0]);
lst.Stop(); cl.Disconnect();
try { await cl.SendAsync("127.0.0.1", port, new[] { "x" }, "\r\n", 100, CancellationToken.None); Eq("onbereikbaar", "exception", "geen"); }
catch (IOException) { Eq("onbereikbaar", 1, 1); }

// ---------- UDP-kanaal ----------
using var us = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)); int uport = ((IPEndPoint)us.Client.LocalEndPoint!).Port;
var uTask = us.ReceiveAsync();
using var uc = new UdpChannel();
await uc.SendAsync("127.0.0.1", uport, new[] { "ASCII=hoi" }, "\n", 0, CancellationToken.None);
Eq("udp", "ASCII=hoi\n", Encoding.ASCII.GetString((await uTask).Buffer));

// ---------- engine: meerdere uitgangen, rotatie, einde, pauze (echte TCP-opvang) ----------
(int Port, List<string> Lines) Capture()
{
    var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
    var lines = new List<string>();
    _ = Task.Run(async () =>
    {
        while (true)
        {
            var c = await l.AcceptTcpClientAsync();
            _ = Task.Run(async () =>
            {
                var ns = c.GetStream(); var buf = new byte[1024]; var pend = new StringBuilder(); int n;
                while ((n = await ns.ReadAsync(buf)) > 0)
                {
                    pend.Append(Encoding.ASCII.GetString(buf, 0, n));
                    var all = pend.ToString(); int i;
                    while ((i = all.IndexOf("\r\n", StringComparison.Ordinal)) >= 0) { lock (lines) lines.Add(all[..i]); all = all[(i + 2)..]; }
                    pend.Clear().Append(all);
                    await ns.WriteAsync(Encoding.ASCII.GetBytes("OK\r\n"));
                }
            });
        }
    });
    return (((IPEndPoint)l.LocalEndpoint).Port, lines);
}
List<string> Snap(List<string> l) { lock (l) return l.ToList(); }

var capA = Capture(); var capB = Capture(); var capOff = Capture();
var rs = new AppSettings { Prefix = "GURU852 | ", EndText = "GURU852", FallbackText = "GURU852", EndSwitchSeconds = 0, RotationEnabled = true, TrackSeconds = 5, SloganSeconds = 5, Slogans = "SLOGAN EEN\nSLOGAN TWEE" };
rs.Outputs.Add(new OutputProfile { Name = "A", Host = "127.0.0.1", Port = capA.Port, ProtocolVerified = true });
rs.Outputs.Add(new OutputProfile { Name = "B", Host = "127.0.0.1", Port = capB.Port, ProtocolVerified = true, CommandTemplate = "ARTIST={artist}\nTITLE={title}" });
rs.Outputs.Add(new OutputProfile { Name = "UIT", Enabled = false, Host = "127.0.0.1", Port = capOff.Port, ProtocolVerified = true });
rs.Outputs.Add(new OutputProfile { Name = "ONBEVESTIGD", Host = "127.0.0.1", Port = capOff.Port, ProtocolVerified = false });
using var sp = new SpotifyService(rs);
using var eng = new BridgeEngine(rs, sp);
using var cts = new CancellationTokenSource();
var loop = eng.RotationLoopAsync(cts.Token);
await eng.HandlePlaybackAsync(NowPlayingParser.Create("Daft Punk", "One More Time", 200000), cts.Token);
await Task.Delay(300);
Eq("multi-A", true, Snap(capA.Lines).Contains("DYNRT=GURU852 | Daft Punk - One More Time"));
Eq("multi-B", "ARTIST=Daft Punk|TITLE=One More Time", string.Join("|", Snap(capB.Lines)));
Eq("uitgeschakeld+onbevestigd", 0, Snap(capOff.Lines).Count);
await Task.Delay(11500);   // 5 s track, 5 s slogan1, dan weer track
var a1 = Snap(capA.Lines);
Eq("rot-slogan1", true, a1.Contains("DYNRT=SLOGAN EEN"));
Eq("rot-terug", "DYNRT=GURU852 | Daft Punk - One More Time", a1.LastOrDefault());
await eng.HandlePlaybackAsync(NowPlayingParser.Create("A", "B", 100000), cts.Token);
Eq("trackwissel", "DYNRT=GURU852 | A - B", Snap(capA.Lines).Last());
rs.OnPause = PauseBehavior.SendFallbackText; rs.FallbackText = "GURU852";
await eng.HandlePlaybackAsync(null, cts.Token);
Eq("leeg-fallback", "DYNRT=GURU852", Snap(capA.Lines).Last());
cts.Cancel(); try { await loop; } catch { }

// twee regels + rotatie: regel 1 blijft de track, regel 2 wisselt tussen de slogans
var capT = Capture();
var ts = new AppSettings { Prefix = "GURU852 | ", EndText = "GURU852", FallbackText = "GURU852", TwoLineMode = true, EndSwitchSeconds = 0, RotationEnabled = true, SloganSeconds = 99, TwoLineSeconds = 5, Slogans = "STATION\nBOOST YOUR LIFE!" };
ts.Outputs.Add(new OutputProfile { Name = "A", Host = "127.0.0.1", Port = capT.Port, ProtocolVerified = true });
using var eng3 = new BridgeEngine(ts, sp);
using var cts3 = new CancellationTokenSource();
var loop3 = eng3.RotationLoopAsync(cts3.Token);
await eng3.HandlePlaybackAsync(NowPlayingParser.Create("Daft Punk", "One More Time", 200000), cts3.Token);
await Task.Delay(300);
await Task.Delay(5700);
var tl2 = Snap(capT.Lines);
string L1(string l) => l.Substring("DYNRT=".Length, 32).TrimEnd(); string L2(string l) => l.Substring("DYNRT=".Length + 32);
Eq("2r-rot-eerste", "Daft Punk - One More Time|STATION", L1(tl2[0]) + "|" + L2(tl2[0]));
Eq("2r-rot-tweede", "Daft Punk - One More Time|BOOST YOUR LIFE!", L1(tl2.Last()) + "|" + L2(tl2.Last()));
cts3.Cancel(); try { await loop3; } catch { }

// einde van de plaat: 14 s, 5 s voor einde eigen tekst, nieuwe track pas na 3 s
var capE = Capture();
var es = new AppSettings { Prefix = "GURU852 | ", FallbackText = "GURU852", EndSwitchSeconds = 5, EndText = "EIGEN TEKST", NewTrackDelaySeconds = 3 };
es.Outputs.Add(new OutputProfile { Name = "A", Host = "127.0.0.1", Port = capE.Port, ProtocolVerified = true });
using var eng2 = new BridgeEngine(es, sp);
using var cts2 = new CancellationTokenSource();
var loop2 = eng2.RotationLoopAsync(cts2.Token);
await eng2.HandlePlaybackAsync(new PlaybackInfo { IsPlaying = true, TrackId = "e1", Artist = "X", Title = "Y", DurationMs = 14000, ProgressMs = 4000, ItemType = "track" }, cts2.Token);
await Task.Delay(1500);
Eq("end-1 track", "DYNRT=GURU852 | X - Y", Snap(capE.Lines).Last());
await Task.Delay(4000);
Eq("end-2 eindtekst", "DYNRT=EIGEN TEKST", Snap(capE.Lines).Last());
await eng2.HandlePlaybackAsync(new PlaybackInfo { IsPlaying = true, TrackId = "e2", Artist = "N", Title = "M", DurationMs = 200000, ProgressMs = 500, ItemType = "track" }, cts2.Token);
Eq("end-3 hold", "DYNRT=EIGEN TEKST", Snap(capE.Lines).Last());
await Task.Delay(3000);
Eq("end-4 nieuwe track", "DYNRT=GURU852 | N - M", Snap(capE.Lines).Last());
cts2.Cancel(); try { await loop2; } catch { }

// ---------- bronnen: bestand en HTTP ----------
var upd = new List<PlaybackInfo?>(); var gate = new object();
Task Collect(PlaybackInfo? pb) { lock (gate) upd.Add(pb); return Task.CompletedTask; }
var tmp = Path.Combine(Path.GetTempPath(), "dblmeta_np_" + Guid.NewGuid().ToString("N") + ".txt");
File.WriteAllText(tmp, "Artiest - Titel");
using var fcts = new CancellationTokenSource();
var ft = new FileSource(tmp).RunAsync(Collect, fcts.Token);
await Task.Delay(1500); File.WriteAllText(tmp, "Ander - Nummer"); await Task.Delay(1800); File.WriteAllText(tmp, ""); await Task.Delay(1800);
fcts.Cancel(); try { await ft; } catch { } File.Delete(tmp);
lock (gate) Eq("bestand", "Artiest-Titel|Ander-Nummer|leeg", string.Join("|", upd.Select(u => u is null ? "leeg" : u.Artist + "-" + u.Title)));

lock (gate) upd.Clear();
int hp = ((IPEndPoint)new Func<IPEndPoint>(() => { var t = new TcpListener(IPAddress.Loopback, 0); t.Start(); var e = (IPEndPoint)t.LocalEndpoint; t.Stop(); return e; })()).Port;
using var hcts = new CancellationTokenSource();
var ht = new HttpSource(hp, false, "geheim").RunAsync(Collect, hcts.Token);
await Task.Delay(800);
using var hc = new HttpClient();
var resp = await hc.GetAsync($"http://127.0.0.1:{hp}/nowplaying?artist=H&title=T"); Eq("http-401", 401, (int)resp.StatusCode);
resp = await hc.GetAsync($"http://127.0.0.1:{hp}/nowplaying?artist=H&title=T&token=geheim"); Eq("http-200", 200, (int)resp.StatusCode);
resp = await hc.PostAsync($"http://127.0.0.1:{hp}/nowplaying?token=geheim", new StringContent("P - Q")); Eq("http-post", 200, (int)resp.StatusCode);
resp = await hc.GetAsync($"http://127.0.0.1:{hp}/clear?token=geheim"); Eq("http-clear", 200, (int)resp.StatusCode);
hcts.Cancel(); try { await ht; } catch { }
lock (gate) Eq("http-updates", "H-T|P-Q|leeg", string.Join("|", upd.Select(u => u is null ? "leeg" : u.Artist + "-" + u.Title)));

// ---------- encoder die de verbinding direct sluit (geen hamering) ----------
{
    var l = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); l.Start();
    int conns = 0; var osGot = new List<string>();
    var acc = Task.Run(async () =>
    {
        while (true)
        {
            System.Net.Sockets.TcpClient c;
            try { c = await l.AcceptTcpClientAsync(); } catch { return; }
            Interlocked.Increment(ref conns);
            _ = Task.Run(async () =>
            {
                try
                {
                    var buf = new byte[512]; int n = await c.GetStream().ReadAsync(buf);
                    if (n > 0) lock (osGot) osGot.Add(Encoding.ASCII.GetString(buf, 0, n).Trim());
                } catch { }
                c.Close();                                 // one-shot: sluit direct na het commando, geen antwoord
            });
        }
    });
    var os = new AppSettings { Prefix = "", EndSwitchSeconds = 0 };
    os.Outputs.Add(new OutputProfile { Name = "ONESHOT", Host = "127.0.0.1", Port = ((IPEndPoint)l.LocalEndpoint).Port, ProtocolVerified = true, AckTimeoutMs = 300 });
    using var oe = new BridgeEngine(os, sp);
    using var octs = new CancellationTokenSource();
    var keep = oe.KeepAliveAsync(octs.Token); var rotl = oe.RotationLoopAsync(octs.Token);
    await oe.HandlePlaybackAsync(NowPlayingParser.Create("Abba", "Waterloo", 200000), octs.Token);
    await Task.Delay(6500);
    int c1 = Volatile.Read(ref conns);
    await oe.HandlePlaybackAsync(NowPlayingParser.Create("Queen", "Bohemian Rhapsody", 200000), octs.Token);
    await Task.Delay(2500);
    int c2 = Volatile.Read(ref conns);
    octs.Cancel(); try { await keep; } catch { } try { await rotl; } catch { } l.Stop();
    Eq("oneshot-weinig-verbindingen", true, c1 <= 2);
    Eq("oneshot-nieuwe-rt-wordt-verstuurd", true, c2 > c1 && c2 <= c1 + 2);
    List<string> g2; lock (osGot) g2 = osGot.ToList();
    Eq("oneshot-eerste-tekst", true, g2.Contains("DYNRT=Abba - Waterloo"));
    Eq("oneshot-tweede-tekst", true, g2.Contains("DYNRT=Queen - Bohemian Rhapsody"));
    Eq("oneshot-geen-herhaling", true, g2.Count(x => x == "DYNRT=Abba - Waterloo") <= 2);
}

// ---------- lange artiestenlijst: titel blijft zichtbaar ----------
{
    var ls = new AppSettings { Prefix = "", MaxRtLength = 24 };
    Eq("artiestenlijst-inkorten", "Artist A - Title", RtComposer.Compose(ls, "Artist A, Artist B, Artist C", "Title", out _));
    var big = new AppSettings { Prefix = "" };
    var rt = RtComposer.Compose(big, "Seamus Haji, Stephen Granville, DJ Spen, Michele Chiavarini", "Race Of Survival - DJ Spen Michele Chiavarini Praise Party Mix", out _);
    Eq("lange-lijst-titel-zichtbaar", true, rt.Contains("Race Of Survival") && rt.Length <= 64);
    var one = RtComposer.Compose(new AppSettings { Prefix = "" }, new string('A', 60), "Titel", out _);
    Eq("geen-hangend-scheidingsteken", false, one.EndsWith("-") || one.EndsWith(" "));
}

// ---------- UECP: framing/CRC/MEC 30/MEC 24 tegen echte frames (Pira P132 handleiding §14.2.3) ----------
{
    static string FrameHex(byte sqc, byte[] msg) => Uecp.Hex(Uecp.BuildFrame(0, 0, sqc, msg));
    var g1 = Convert.FromHexString("07C8014689");
    Eq("uecp-tmc-1", "FE 00 00 D1 08 30 06 06 07 C8 01 46 89 94 54 FF", FrameHex(0xD1, Uecp.TmcAdd(Uecp.Buffer.Once, 3, false, new[] { g1 })));
    Eq("uecp-tmc-2", "FE 00 00 D2 08 30 06 06 07 49 84 60 00 F2 5C FF", FrameHex(0xD2, Uecp.TmcAdd(Uecp.Buffer.Once, 3, false, new[] { Convert.FromHexString("0749846000") })));
    Eq("uecp-tmc-3", "FE 00 00 D5 08 30 06 06 01 88 3D 1A 74 5F DC FF", FrameHex(0xD5, Uecp.TmcAdd(Uecp.Buffer.Once, 3, false, new[] { Convert.FromHexString("01883D1A74") })));
    Eq("uecp-tmc-4", "FE 00 00 D7 08 30 06 06 02 8F 50 15 DD D3 6E FF", FrameHex(0xD7, Uecp.TmcAdd(Uecp.Buffer.Once, 3, false, new[] { Convert.FromHexString("028F5015DD") })));
    Eq("uecp-tmc-5", "FE 00 00 DA 08 30 06 06 05 49 7C 80 00 A6 D5 FF", FrameHex(0xDA, Uecp.TmcAdd(Uecp.Buffer.Once, 3, false, new[] { Convert.FromHexString("05497C8000") })));
    Eq("uecp-oda-3A-v0", "FE 00 00 D0 07 24 06 10 06 46 CD 46 B9 68 FF", FrameHex(0xD0, Uecp.FreeFormatGroup(3, false, Uecp.Buffer.Once, 0x10, 0x0646, 0xCD46)));
    Eq("uecp-oda-3A-v1", "FE 00 00 D3 07 24 06 10 40 80 CD 46 49 7E FF", FrameHex(0xD3, Uecp.FreeFormatGroup(3, false, Uecp.Buffer.Once, 0x10, 0x4080, 0xCD46)));
    // voorbeelden uit de UECP-specificatie zelf (§3.3.23 en §3.3.24)
    Eq("uecp-spec-mec30", "30 0B 04 01 23 65 B0 E3 11 23 45 67 89",
        Uecp.Hex(Uecp.TmcAdd(Uecp.Buffer.Once, 2, false, new[] { Convert.FromHexString("012365B0E3"), Convert.FromHexString("1123456789") })));
    Eq("uecp-spec-mec24", "24 07 0C 00 00 AB DE", Uecp.Hex(Uecp.FreeFormatGroup(3, true, Uecp.Buffer.Once, 0x0C, 0x0000, 0xABDE)));
    Eq("uecp-tmc-config-urgent-cyclic", 0xC6, (int)Uecp.TmcConfig(Uecp.Buffer.Cyclic, 3, true));
    Eq("uecp-clear", "30 01 60", Uecp.Hex(Uecp.TmcClear()));
    // byte-stuffing: FD/FE/FF in de payload worden FD 00 / FD 01 / FD 02 en de lengte (MFL) blijft die van het ongestuffte bericht
    var stuffed = Uecp.BuildFrame(0, 0, 0x01, new byte[] { 0xFD, 0xFE, 0xFF });
    Eq("uecp-stuffing", true, stuffed[0] == 0xFE && stuffed[^1] == 0xFF && stuffed.Skip(1).Take(stuffed.Length - 2).All(b => b != 0xFE && b != 0xFF) && stuffed.Length >= 12);
    Eq("uecp-adres", "FE 04 03 01 00", Uecp.Hex(Uecp.BuildFrame(0x10, 0x03, 0x01, ReadOnlySpan<byte>.Empty)).Substring(0, 14));
    // parser
    var perr = new List<string>();
    var pg = TmcParser.ParseGroups("# test\n8A: 07 C801 4689\n0749846000  # nog een\n\nXYZ\n3F00000000\n", perr);
    Eq("tmc-parse-aantal", 2, pg.Count); Eq("tmc-parse-fouten", 2, perr.Count);
    Eq("tmc-parse-inhoud", "07 C8 01 46 89", Uecp.Hex(pg[0]));
    var oerr = new List<string>(); var og = TmcParser.ParseOda("3A: 10 0646 CD46\n3B: 0C 0000 ABDE\nfout\n", oerr);
    Eq("oda-parse", "3A: 10 0646 CD46|3B: 0C 0000 ABDE", string.Join("|", og.Select(x => x.ToString()))); Eq("oda-parse-fouten", 1, oerr.Count);
}

// ---------- TMC-service tegen een nagebootste UECP-encoder ----------
{
    (int port, List<string> frames, Func<int> conns, Action closeAfterEach) UecpServer(bool closeAfterFrame)
    {
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        var frames = new List<string>(); int conns = 0;
        _ = Task.Run(async () =>
        {
            while (true)
            {
                TcpClient c; try { c = await l.AcceptTcpClientAsync(); } catch { return; }
                Interlocked.Increment(ref conns);
                _ = Task.Run(async () =>
                {
                    var ns = c.GetStream(); var buf = new byte[1024]; var cur = new List<byte>();
                    try
                    {
                        while (true)
                        {
                            int n = await ns.ReadAsync(buf); if (n == 0) break;
                            for (int i = 0; i < n; i++)
                            {
                                cur.Add(buf[i]);
                                if (buf[i] == 0xFF) { lock (frames) frames.Add(Uecp.Hex(cur.ToArray())); cur.Clear(); if (closeAfterFrame) { c.Close(); return; } }
                            }
                        }
                    } catch { }
                    c.Close();
                });
            }
        });
        return (((IPEndPoint)l.LocalEndpoint).Port, frames, () => Volatile.Read(ref conns), () => { });
    }
    List<string> Fr(List<string> f) { lock (f) return f.ToList(); }
    string Msg(byte sqc, string hexMsg) => Uecp.Hex(Uecp.BuildFrame(0, 0, sqc, Convert.FromHexString(hexMsg.Replace(" ", ""))));

    var srv = UecpServer(false);
    var tmcS = new AppSettings { TmcConfirmed = true, TmcHost = "127.0.0.1", TmcPort = srv.port, TmcMode = TmcMode.Cyclic, TmcRepeats = 3, TmcGroups = "8A: 07 C801 4689\n0749846000" };
    using var tmc = new TmcService(tmcS);
    using var tcts = new CancellationTokenSource();
    Eq("tmc-cyclisch-ok", true, await tmc.SendTmcAsync(null, tcts.Token)); await Task.Delay(200);
    Eq("tmc-cyclisch-frame", Msg(1, "30 01 60 30 0B 46 07 C8 01 46 89 07 49 84 60 00"), string.Join("|", Fr(srv.frames)));
    tmcS.TmcMode = TmcMode.Once; tmcS.TmcUrgent = true;
    Eq("tmc-eenmalig-ok", true, await tmc.SendTmcAsync("0749846000", tcts.Token)); await Task.Delay(200);
    Eq("tmc-eenmalig-frame", Msg(2, "30 06 86 07 49 84 60 00"), Fr(srv.frames).Last());
    Eq("tmc-wis", true, await tmc.ClearAsync(tcts.Token)); await Task.Delay(200);
    Eq("tmc-wis-frame", Msg(3, "30 01 60"), Fr(srv.frames).Last());
    Eq("tmc-lege-lijst-wist", true, await tmc.SendTmcAsync("# alles opgeheven\n", tcts.Token)); await Task.Delay(200);
    Eq("tmc-lege-lijst-frame", Msg(4, "30 01 60"), Fr(srv.frames).Last());
    tmcS.TmcOdaGroups = "3A: 10 0646 CD46\n3A: 10 4080 CD46";
    Eq("tmc-oda-ok", true, await tmc.SendOdaAsync(tcts.Token)); await Task.Delay(200);
    Eq("tmc-oda-frame", Msg(5, "24 06 60 00 00 00 00 24 06 50 06 46 CD 46 24 06 50 40 80 CD 46"), Fr(srv.frames).Last());
    Eq("tmc-tcp-een-verbinding", 1, srv.conns());

    // veel groepen: opgeknipt in meerdere berichten van maximaal 255 bytes
    tmcS.TmcMode = TmcMode.Cyclic; tmcS.TmcUrgent = false;
    var many = string.Join("\n", Enumerable.Range(0, 60).Select(i => "05497C" + i.ToString("X2") + "00"));
    int before = Fr(srv.frames).Count;
    Eq("tmc-veel-ok", true, await tmc.SendTmcAsync(many, tcts.Token)); await Task.Delay(300);
    Eq("tmc-veel-twee-frames", 2, Fr(srv.frames).Count - before);

    // veiligheid: niets versturen zonder 'verzenden toestaan', zonder host of naar de ASCII-poort van een uitgang
    var srv2 = UecpServer(false);
    var guard = new AppSettings { TmcConfirmed = false, TmcHost = "127.0.0.1", TmcPort = srv2.port, TmcGroups = "0749846000" };
    using var tmcG = new TmcService(guard);
    Eq("tmc-niet-bevestigd", false, await tmcG.SendTmcAsync(null, tcts.Token));
    guard.TmcConfirmed = true; guard.Outputs.Add(new OutputProfile { Name = "ASCII", Host = "127.0.0.1", Port = srv2.port });
    Eq("tmc-poort-van-uitgang", false, await tmcG.SendTmcAsync(null, tcts.Token));
    guard.TmcGroups = "FF00000000";
    guard.Outputs.Clear();
    Eq("tmc-ongeldig-blok2", false, await tmcG.SendTmcAsync(null, tcts.Token));
    await Task.Delay(200); Eq("tmc-guard-niets-verzonden", 0, Fr(srv2.frames).Count);

    // encoder die de sessie na elk frame sluit: de service verbindt opnieuw
    var srv3 = UecpServer(true);
    var cs = new AppSettings { TmcConfirmed = true, TmcHost = "127.0.0.1", TmcPort = srv3.port, TmcGroups = "0749846000" };
    using var tmcC = new TmcService(cs);
    Eq("tmc-sluit-1", true, await tmcC.SendTmcAsync(null, tcts.Token)); await Task.Delay(150);
    Eq("tmc-sluit-2", true, await tmcC.SendTmcAsync(null, tcts.Token)); await Task.Delay(150);
    Eq("tmc-sluit-3", true, await tmcC.ClearAsync(tcts.Token)); await Task.Delay(150);
    Eq("tmc-sluit-frames", 3, Fr(srv3.frames).Count); Eq("tmc-sluit-verbindingen", true, srv3.conns() >= 3);

    // UDP
    using var uls = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)); int tmcUport = ((IPEndPoint)uls.Client.LocalEndPoint!).Port;
    var us2 = new AppSettings { TmcConfirmed = true, TmcHost = "127.0.0.1", TmcPort = tmcUport, TmcTransport = TransportKind.Udp, TmcGroups = "0749846000", TmcAckMs = 100 };
    using var tmcU = new TmcService(us2);
    var rx = uls.ReceiveAsync();
    Eq("tmc-udp-ok", true, await tmcU.SendTmcAsync(null, tcts.Token));
    Eq("tmc-udp-frame", Msg(1, "30 01 60 30 06 46 07 49 84 60 00"), Uecp.Hex((await rx.WaitAsync(TimeSpan.FromSeconds(3))).Buffer));

    // bronbestand: elke wijziging wordt doorgestuurd, een ongewijzigd bestand niet
    var srv4 = UecpServer(false);
    var tf = Path.Combine(Path.GetTempPath(), "airmeta-tmc-" + Guid.NewGuid().ToString("N") + ".txt");
    File.WriteAllText(tf, "0749846000\n");
    var fs = new AppSettings { TmcConfirmed = true, TmcHost = "127.0.0.1", TmcPort = srv4.port, TmcFilePath = tf };
    using var tmcF = new TmcService(fs); tmcF.PollMs = 200;
    using var tmcFcts = new CancellationTokenSource();
    var floop = tmcF.RunAsync(tmcFcts.Token);
    await Task.Delay(900); Eq("tmc-bestand-eerste", 1, Fr(srv4.frames).Count);
    await Task.Delay(700); Eq("tmc-bestand-ongewijzigd", 1, Fr(srv4.frames).Count);
    File.WriteAllText(tf, "0749846000\n05497C8000\n");
    await Task.Delay(900); Eq("tmc-bestand-gewijzigd", 2, Fr(srv4.frames).Count);
    Eq("tmc-bestand-inhoud", Msg(2, "30 01 60 30 0B 46 07 49 84 60 00 05 49 7C 80 00"), Fr(srv4.frames).Last());
    tmcFcts.Cancel(); try { await floop; } catch { } File.Delete(tf);
}

// ---------- ASCII-kanaal: een stille encoder (geen antwoord, sluit niet) mag niet tot opnieuw verbinden leiden ----------
{
    var sl = new TcpListener(IPAddress.Loopback, 0); sl.Start(); int sconns = 0; var held = new List<TcpClient>();
    _ = Task.Run(async () => { while (true) { TcpClient c; try { c = await sl.AcceptTcpClientAsync(); } catch { return; } Interlocked.Increment(ref sconns); lock (held) held.Add(c); } });
    using var sch = new TcpChannel();
    int sport = ((IPEndPoint)sl.LocalEndpoint).Port;
    for (int i = 0; i < 4; i++) { await sch.SendAsync("127.0.0.1", sport, new[] { "DYNRT=test" + i }, "\r\n", 300, CancellationToken.None); await Task.Delay(100); }
    Eq("ascii-stil-een-verbinding", 1, Volatile.Read(ref sconns));
    Eq("ascii-stil-nog-verbonden", true, sch.IsConnected);
    sl.Stop();
}

// ---------- TMC-testgenerator ----------
Eq("gen-8a", "09 5065 04D2", TmcComposer.SingleGroup(101, 1234, true, 2, 1, false));
Eq("gen-8a-max", "0F BFFF FFFF", TmcComposer.SingleGroup(2047, 65535, false, 7, 7, true));
Eq("gen-8a-parse", 1, TmcParser.ParseGroups("8A: " + TmcComposer.SingleGroup(101, 1234, true, 2, 1, false)).Count);
Eq("gen-3a", "3A: 10 0646 CD46\n3A: 10 4080 CD46", TmcComposer.SystemGroups(25, 2, 6, false, 0));
Eq("gen-3a-parse", 2, TmcParser.ParseOda(TmcComposer.SystemGroups(25, 2, 6, false, 0)).Count);

// ---------- NDW -> TMC ----------
{
    var vild = new Dictionary<int, VildPoint> { [10] = new(11, 0, "A12", "Gouda"), [11] = new(12, 10, "A12", "Reeuwijk"), [12] = new(0, 11, "A12", "Bodegraven"), [50] = new(0, 0, "A4", "Schiphol") };
    static string Rec(string type, string extra, string loc, string end = "2030-01-01T00:00:00Z") =>
        $"<s:situationRecord xsi:type='s:{type}'><s:validity><s:validityStatus>definedByValidityTimeSpec</s:validityStatus><s:overallStartTime>2020-01-01T00:00:00Z</s:overallStartTime><s:overallEndTime>{end}</s:overallEndTime></s:validity>{loc}{extra}</s:situationRecord>";
    static string Lin(string dir, int a, int b) => $"<s:alertCLinear><s:alertCDirectionCoded>{dir}</s:alertCDirectionCoded><s:specificLocation>{a}</s:specificLocation><s:specificLocation>{b}</s:specificLocation></s:alertCLinear>";
    static string Pt(string dir, int a) => $"<s:alertCPoint><s:alertCDirectionCoded>{dir}</s:alertCDirectionCoded><s:specificLocation>{a}</s:specificLocation></s:alertCPoint>";
    var xml = System.Xml.Linq.XDocument.Parse("<r xmlns:s='x' xmlns:xsi='http://www.w3.org/2001/XMLSchema-instance'>"
        + Rec("AbnormalTraffic", "<s:abnormalTrafficType>stationaryTraffic</s:abnormalTrafficType>", Lin("negative", 10, 12))
        + Rec("Accident", "", Pt("positive", 50))
        + Rec("Accident", "", Pt("positive", 50))                                  // dubbel
        + Rec("Accident", "", Pt("positive", 999))                                 // onbekende locatie
        + Rec("Accident", "", Pt("positive", 11), "2021-01-01T00:00:00Z")          // verlopen
        + Rec("SpeedManagement", "", Pt("positive", 10)) + "</r>");
    var now = DateTimeOffset.Parse("2026-01-01T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
    var m = NdwTmc.Convert(new[] { xml }, vild, now, "", 16);
    Eq("ndw-aantal", 2, m.Count);
    Eq("ndw-ongeval-eerst", "201/50/True/0", $"{m[0].Event}/{m[0].Location}/{m[0].Negative}/{m[0].Extent}");
    Eq("ndw-file-richting-omvang", "101/10/False/2", $"{m[1].Event}/{m[1].Location}/{m[1].Negative}/{m[1].Extent}");
    Eq("ndw-regel-leesbaar", 2, TmcParser.ParseGroups(string.Join("\n", m.Select(x => x.Line))).Count);
    Eq("ndw-wegfilter", 1, NdwTmc.Convert(new[] { xml }, vild, now, "a12", 16).Count);
    Eq("ndw-max", 1, NdwTmc.Convert(new[] { xml }, vild, now, "", 1).Count);
}

// ---------- TA ----------
{
    Eq("ta-match", true, TaService.Matches("ANWB, verkeer", "Jingle - ANWB Verkeersinfo"));
    Eq("ta-match-hoofdletters", true, TaService.Matches("verkeer", "VERKEER 17:00"));
    Eq("ta-geen-deelwoord", false, TaService.Matches("verkeer", "Verkeerd Verbonden"));
    Eq("ta-leeg", false, TaService.Matches("", "ANWB"));

    var sent = new List<bool>(); bool fail1 = false;
    var taS = new AppSettings { TaEnabled = true };
    using var ta = new TaService(taS, (on, _) => { if (fail1) return Task.FromResult(false); lock (sent) sent.Add(on); return Task.FromResult(true); });
    string Got() { lock (sent) return string.Join(",", sent.Select(x => x ? "1" : "0")); }
    PlaybackInfo P(string title, bool playing = true) => new() { IsPlaying = playing, TrackId = title, Artist = "Studio", Title = title };
    ta.Start(); await Task.Delay(500); Eq("ta-start-uit", "0", Got());
    ta.OnPlayback(P("ANWB verkeer")); await Task.Delay(500); Eq("ta-aan", "0,1", Got());
    ta.OnPlayback(P("ANWB verkeer")); await Task.Delay(500); Eq("ta-niet-herhaald", "0,1", Got());
    ta.OnPlayback(P("Muziek")); await Task.Delay(500); Eq("ta-uit", "0,1,0", Got());
    ta.OnPlayback(P("Traffic")); await Task.Delay(500);
    ta.OnPlayback(P("Traffic", false)); await Task.Delay(500); Eq("ta-uit-bij-pauze", "0,1,0,1,0", Got());
    ta.OnPlayback(P("ANWB")); await Task.Delay(500); ta.Stop(); Eq("ta-uit-bij-stop", "0,1,0,1,0,1,0", Got());

    lock (sent) sent.Clear(); ta.MaxSecondsOverride = 0.8;
    ta.Start(); ta.OnPlayback(P("ANWB")); await Task.Delay(1600); ta.OnPlayback(P("ANWB")); await Task.Delay(500);
    var na = Got(); Eq("ta-max-duur", true, na.EndsWith("1,0") && na.Count(c => c == '1') == 1);
    ta.MaxSecondsOverride = null;

    lock (sent) sent.Clear(); ta.OnPlayback(P("Muziek")); await Task.Delay(300); ta.OnPlayback(P("ANWB")); await Task.Delay(500);
    fail1 = true; ta.OnPlayback(P("Muziek")); await Task.Delay(500); fail1 = false; await Task.Delay(2500);
    Eq("ta-uit-herhaald-na-fout", "1,0", Got()); ta.Stop();

    var none = new List<bool>(); using var off = new TaService(new AppSettings(), (on, _) => { none.Add(on); return Task.FromResult(true); });
    off.Start(); off.OnPlayback(P("ANWB")); await Task.Delay(500); off.Stop(); Eq("ta-uitgeschakeld-stuurt-niets", 0, none.Count);

    // UECP-frame
    var l = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)); var taPort = ((IPEndPoint)l.Client.LocalEndPoint!).Port;
    var taUs = new AppSettings { TmcHost = "127.0.0.1", TmcPort = taPort, TmcTransport = TransportKind.Udp, TmcAckMs = 0 };
    using var tm = new TmcService(taUs);
    var rx = l.ReceiveAsync();
    Eq("ta-frame-ok", true, await tm.SetTaAsync(true, CancellationToken.None));
    Eq("ta-frame-aan", Uecp.Hex(Uecp.BuildFrame(0, 0, 1, new byte[] { 3, 0, 0, 3 })), Uecp.Hex((await rx.WaitAsync(TimeSpan.FromSeconds(3))).Buffer));
    rx = l.ReceiveAsync(); await tm.SetTaAsync(false, CancellationToken.None);
    Eq("ta-frame-uit", Uecp.Hex(Uecp.BuildFrame(0, 0, 2, new byte[] { 3, 0, 0, 2 })), Uecp.Hex((await rx.WaitAsync(TimeSpan.FromSeconds(3))).Buffer));
    l.Dispose();
}

// ---------- RT+ ----------
{
    var tg = RtPlusService.Tags("Onair: Artiest X - Titel Y", "Artiest X", "Titel Y", "Onair:", true);
    static string Dec((int B2, int B3, int B4) g)
    {
        int c1 = ((g.B2 & 7) << 3) | (g.B3 >> 13), s1 = (g.B3 >> 7) & 63, l1 = ((g.B3 >> 1) & 63) + 1;
        int c2 = ((g.B3 & 1) << 5) | (g.B4 >> 11), s2 = (g.B4 >> 5) & 63, l2 = (g.B4 & 31) + 1;
        return $"{(g.B2 >> 4) & 1}{(g.B2 >> 3) & 1} {c1}:{s1}+{l1} {c2}:{s2}+{l2}";
    }
    Eq("rtp-tags", "11 4:7+9 1:19+7", Dec(tg));
    Eq("rtp-slogan", "00 0:0+1 0:0+1", Dec(RtPlusService.Tags("Jouw slogan", "Jouw slogan", "", "", false)));
    Eq("rtp-ingekort", "01 1:12+9 4:0+9", Dec(RtPlusService.Tags("Artiest X - Lange Tit", "Artiest X, Nog Iemand", "Lange Titel Die Niet Past", "", false)));

    var rtpGot = new List<(int, int, int)?>();
    var rtpSet = new AppSettings { RtPlusEnabled = true, Prefix = "Onair:" };
    using var rp = new RtPlusService(rtpSet, (g, _) => { lock (rtpGot) rtpGot.Add(g); return Task.FromResult(true); });
    rp.Start(); await Task.Delay(400); Eq("rtp-niets-zonder-rt", 0, rtpGot.Count);
    rp.OnRt("Onair: A - Een", "A", "Een"); await Task.Delay(400);
    rp.OnRt("Slogan", "Slogan", ""); await Task.Delay(400);
    rp.OnRt("Onair: A - Een", "A", "Een"); await Task.Delay(400);
    rp.OnRt("Onair: B - Twee", "B", "Twee"); await Task.Delay(400);
    rp.Stop();
    lock (rtpGot) Eq("rtp-volgorde", "11,10-off,11,01,null", string.Join(",", rtpGot.Select(g => g is { } v ? (((v.Item1 >> 4) & 1) + "" + ((v.Item1 >> 3) & 1)) + (((v.Item1 >> 3) & 1) == 0 ? "-off" : "") : "null")));

    // slogan tijdens dezelfde plaat: nummer blijft 'running' (ontvanger wist niets); na een nieuwe plaat of pauze niet
    {
        var r2got = new List<(int B2, int B3, int B4)?>();
        using var r2 = new RtPlusService(new AppSettings { RtPlusEnabled = true }, (g, _) => { lock (r2got) r2got.Add(g); return Task.FromResult(true); });
        PlaybackInfo Pl(string id) => new() { IsPlaying = true, TrackId = id, Artist = "A", Title = id };
        string Bits((int B2, int B3, int B4) g) => $"{(g.B2 >> 4) & 1}{(g.B2 >> 3) & 1}";
        r2.Start();
        r2.OnPlayback(Pl("1")); r2.OnRt("A - 1", "A", "1"); await Task.Delay(400);
        r2.OnPlayback(Pl("1")); r2.OnRt("Slogan", "Slogan", ""); await Task.Delay(400);
        Eq("rtp-slogan-blijft-running", "11:0", Bits(r2got[^1]!.Value) + ":" + (r2got[^1]!.Value.B3 >> 13));
        r2.OnPlayback(Pl("2")); r2.OnRt("Eigen tekst", "Eigen tekst", ""); await Task.Delay(400);
        Eq("rtp-nieuwe-plaat-niet-running", "10", Bits(r2got[^1]!.Value));
        r2.OnRt("A - 2", "A", "2"); await Task.Delay(400); r2.OnPlayback(null); await Task.Delay(400);
        Eq("rtp-pauze-niet-running", "00", Bits(r2got[^1]!.Value));
        r2.Stop();
    }

    var lu = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
    var rpCfg = new AppSettings { TmcHost = "127.0.0.1", TmcPort = ((IPEndPoint)lu.Client.LocalEndPoint!).Port, TmcTransport = TransportKind.Udp, TmcAckMs = 0 };
    using var rpTmc = new TmcService(rpCfg);
    var rrx = lu.ReceiveAsync();
    Eq("rtp-frame-ok", true, await rpTmc.SetRtPlusAsync((0x1C, 0x1234, 0x5678), CancellationToken.None));
    Eq("rtp-frame", Uecp.Hex(Uecp.BuildFrame(0, 0, 1, Convert.FromHexString("24066000000000" + "24065600004BD7" + "24166000000000" + "24165C12345678"))),
        Uecp.Hex((await rrx.WaitAsync(TimeSpan.FromSeconds(3))).Buffer));
    lu.Dispose();
}

// ---------- stationsprofielen ----------
{
    var cap = Capture();
    var cfg = new AppSettings { Prefix = "A: ", EndSwitchSeconds = 0, EndText = "STATION-A", FallbackText = "FB-A", OnPause = PauseBehavior.SendFallbackText };
    cfg.Outputs.Add(new OutputProfile { Name = "A", Host = "127.0.0.1", Port = cap.Port, ProtocolVerified = true });
    var a = new StationProfile { Name = "A" }; a.CaptureFrom(cfg);
    var b = new StationProfile { Name = "B", Dataset = 6, Prefix = "B: ", EndText = "STATION-B", FallbackText = "FB-B" };
    cfg.Stations.Add(a); cfg.Stations.Add(b);
    Eq("st-naam", "B  (dataset 6)", b.ToString());

    using var se = new BridgeEngine(cfg, sp);
    await se.HandlePlaybackAsync(NowPlayingParser.Create("X", "Y", 200000), CancellationToken.None);
    await Task.Delay(300);
    int before = -1;
    var ok = await se.SwitchAsync(async () => { await Task.Delay(100); before = Snap(cap.Lines).Count; return true; }, () => b.ApplyTo(cfg), CancellationToken.None, resend: true);
    await Task.Delay(300);
    Eq("st-wissel", true, ok);
    Eq("st-niets-voor-dataset", 1, before);
    Eq("st-nieuwe-teksten", "DYNRT=B: X - Y", Snap(cap.Lines).Last());

    var fail2 = await se.SwitchAsync(() => Task.FromResult(false), () => a.ApplyTo(cfg), CancellationToken.None, resend: true);
    Eq("st-mislukt", false, fail2); Eq("st-mislukt-houdt-teksten", "B: ", cfg.Prefix);

    await se.HandlePlaybackAsync(null, CancellationToken.None);
    await se.SwitchAsync(() => Task.FromResult(true), () => a.ApplyTo(cfg), CancellationToken.None, resend: true);
    await Task.Delay(300);
    Eq("st-gepauzeerd-fallback", "DYNRT=FB-A", Snap(cap.Lines).Last());

    int n = Snap(cap.Lines).Count;
    await se.SwitchAsync(() => Task.FromResult(true), () => b.ApplyTo(cfg), CancellationToken.None);   // niet gestart: niets versturen
    await Task.Delay(300);
    Eq("st-gestopt-stuurt-niets", n, Snap(cap.Lines).Count);

    var ul = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
    var dcfg = new AppSettings { TmcHost = "127.0.0.1", TmcPort = ((IPEndPoint)ul.Client.LocalEndPoint!).Port, TmcTransport = TransportKind.Udp, TmcAckMs = 0 };
    using var dt = new TmcService(dcfg);
    var drx = ul.ReceiveAsync();
    Eq("ds-ok", true, await dt.SelectDataSetAsync(23, CancellationToken.None));
    Eq("ds-frame", Uecp.Hex(Uecp.BuildFrame(0, 0, 1, new byte[] { 0x1C, 0x17 })), Uecp.Hex((await drx.WaitAsync(TimeSpan.FromSeconds(3))).Buffer));
    Eq("ds-ongeldig", false, await dt.SelectDataSetAsync(254, CancellationToken.None));
    // precies de bytes uit de capture van ARCOS Config
    Eq("mpx-frame-arcos", "FE 00 00 02 06 2D 04 52 53 02 02 1B E5 FF", Uecp.Hex(Uecp.BuildFrame(0, 0, 2, new byte[] { 0x2D, 0x04, 0x52, 0x53, 0x02, 0x02 })));
    Eq("ack-arcos", true, Uecp.IsAck(Convert.FromHexString("FE000099021800 20BDFF".Replace(" ", ""))));
    Eq("ack-fout", false, Uecp.IsAck(Uecp.BuildFrame(0, 0, 1, new byte[] { 0x18, 0x03 })));
    var ml = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); ml.Start();
    var mpxSrv = Task.Run(async () =>
    {
        using var c = await ml.AcceptTcpClientAsync(); var buf = new byte[64]; int n = await c.GetStream().ReadAsync(buf);
        await c.GetStream().WriteAsync(Uecp.BuildFrame(0, 0, 0x99, new byte[] { 0x18, 0x00 })); await Task.Delay(300);
        return Uecp.Hex(buf[..n]);
    });
    var mcfg = new AppSettings { TmcHost = "127.0.0.1", MpxPort = ((IPEndPoint)ml.LocalEndpoint).Port };
    using var mt = new TmcService(mcfg);
    Eq("mpx-ok", true, await mt.SelectReferenceInputAsync(2, CancellationToken.None));
    Eq("mpx-frame", Uecp.Hex(Uecp.BuildFrame(0, 0, 1, new byte[] { 0x2D, 0x04, 0x52, 0x53, 0x02, 0x02 })), await mpxSrv.WaitAsync(TimeSpan.FromSeconds(3)));
    ml.Stop();
    Eq("mpx-geen-server", false, await mt.SelectReferenceInputAsync(1, CancellationToken.None));
    Eq("mpx-ongeldig", false, await mt.SelectReferenceInputAsync(3, CancellationToken.None));
    Eq("mpx-naam", "C  (dataset 5, MPX 2)", new StationProfile { Name = "C", Dataset = 5, MpxInput = 2 }.ToString());
    ul.Dispose();
}

Console.WriteLine(fail == 0 ? "ALLES OK" : $"{fail} FOUTEN"); return fail;

namespace AirMeta;

public enum SimKind { Track, Slogan, TwoLine, EndText, Fallback, Cleared, Silent }

/// <summary>Eén stuk tijdlijn waarin dezelfde tekst wordt uitgezonden. Artist/Title/DurS zijn de waarden die naar de template gaan.</summary>
public sealed record SimSegment(double Start, double End, SimKind Kind, string Text, string Artist, string Title, int DurS);

/// <summary>
/// Berekent zonder iets te verzenden wat de bridge voor een testnummer zou uitzenden: dezelfde regels als BridgeEngine
/// (rotatie, twee regels, einde van de plaat, nieuwe-track-vertraging, pauze). Tijdstap 0,5 s zoals de rotatieklok van de engine.
/// </summary>
public static class RtSimulator
{
    public const double Tick = 0.5;
    public const double PauseShown = 10;      // hoe lang de pauze-toestand in de tijdlijn getoond wordt

    public static List<SimSegment> Build(AppSettings s, string? artist, string? title, int durationSeconds, bool includePause = true)
    {
        var res = new List<SimSegment>();
        int max = Math.Clamp(s.MaxRtLength, 8, 64);
        var a = RtComposer.Sanitize(artist, s.AsciiFold); var t = RtComposer.Sanitize(title, s.AsciiFold);
        bool trunc;
        var trackText = s.TwoLineMode ? RtComposer.ComposeTwoLines(s, artist, title, out trunc) : RtComposer.Compose(s, artist, title, out trunc);
        double dur = Math.Max(1, durationSeconds);

        var slogans = s.RotationEnabled
            ? s.Slogans.Replace("\r", "").Split('\n').Select(x => RtComposer.FormatFixed(s, x, a, t)).Where(x => x.Length > 0).Select(x => x.Length > max ? x[..max].TrimEnd() : x).ToList()
            : new List<string>();
        var plain = s.TwoLineMode && s.RotationEnabled ? s.Slogans.Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList() : new List<string>();
        var endText = RtComposer.FormatFixed(s, s.EndText);

        bool inSlogan = false; int idx = 0; double phaseStart = 0;
        void Add(double at, SimKind k, string text, string ar, string ti, int d)
        {
            if (res.Count > 0 && res[^1].Kind == k && res[^1].Text == text) return;
            res.Add(new SimSegment(at, at, k, text, ar, ti, d));
        }

        for (double now = 0; now < dur; now += Tick)
        {
            double remaining = dur - now;
            bool endMode = false;
            if (endText.Length > 0 && (s.EndSwitchSeconds > 0 || s.NewTrackDelaySeconds > 0))
            {
                bool atEnd = s.EndSwitchSeconds > 0 && dur * 1000 > s.EndSwitchSeconds * 2000 && remaining <= s.EndSwitchSeconds;
                bool atStart = s.NewTrackDelaySeconds > 0 && now < s.NewTrackDelaySeconds;
                endMode = atEnd || atStart;
            }

            if (endMode) { inSlogan = false; phaseStart = now; Add(now, SimKind.EndText, endText, endText, "", 0); }
            else if (plain.Count > 0)
            {
                if (now - phaseStart >= Math.Max(5, s.TwoLineSeconds)) { idx++; phaseStart = now; }
                var txt = RtComposer.ComposeTwoLinesWith(s, artist, title, plain[idx % plain.Count], out _);
                Add(now, SimKind.TwoLine, txt, a, t, (int)dur);
            }
            else
            {
                if (slogans.Count == 0) inSlogan = false;
                else
                {
                    double el = now - phaseStart;
                    if (!inSlogan && el >= Math.Max(5, s.TrackSeconds)) { inSlogan = true; phaseStart = now; }
                    else if (inSlogan && el >= Math.Max(5, s.SloganSeconds)) { inSlogan = false; idx++; phaseStart = now; }
                }
                if (inSlogan) { var sl = slogans[idx % slogans.Count]; Add(now, SimKind.Slogan, sl, sl, "", 0); }
                else Add(now, SimKind.Track, trackText, a, t, (int)dur);
            }
        }

        // eindtijden vastleggen
        for (int i = 0; i < res.Count; i++)
            res[i] = res[i] with { End = i + 1 < res.Count ? res[i + 1].Start : dur };

        if (includePause)
        {
            switch (s.OnPause)
            {
                case PauseBehavior.SendFallbackText when !string.IsNullOrWhiteSpace(s.FallbackText):
                    var fb = RtComposer.FormatFixed(s, s.FallbackText);
                    res.Add(new SimSegment(dur, dur + PauseShown, SimKind.Fallback, fb, fb, "", 0)); break;
                case PauseBehavior.SendClearCommand:
                    res.Add(new SimSegment(dur, dur + PauseShown, SimKind.Cleared, "(gewist: encoder valt terug op vaste RT)", "", "", 0)); break;
                default:
                    res.Add(new SimSegment(dur, dur + PauseShown, SimKind.Silent, "(niets verzonden: encoder houdt laatste RT)", "", "", 0)); break;
            }
        }
        return res;
    }

    /// <summary>De regels die naar de uitgang gaan voor dit segment (eerste commando-template), zoals BridgeEngine.SendToAsync.</summary>
    public static List<string> Commands(SimSegment seg, OutputProfile? profile)
    {
        var tpl = profile is null ? "DYNRT={text}" : seg.Kind == SimKind.Cleared ? profile.ClearCommand : profile.CommandTemplate;
        if (seg.Kind == SimKind.Silent) return new List<string>();
        return ProtocolFormatter.Render(tpl, seg.Text, seg.Artist, seg.Title, seg.DurS);
    }

    public static SimSegment? At(List<SimSegment> segs, double t)
    {
        for (int i = segs.Count - 1; i >= 0; i--) if (t >= segs[i].Start) return segs[i];
        return segs.Count > 0 ? segs[0] : null;
    }
}

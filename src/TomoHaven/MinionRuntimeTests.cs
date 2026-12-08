using System;

namespace TomoHaven;

internal static class MinionRuntimeTests
{
    internal static void Run()
    {
        static void Check(bool value, string name)
        {
            if (!value) throw new InvalidOperationException("Minion runtime: " + name);
        }
        static TimeSpan S(double n) => TimeSpan.FromSeconds(n);

        var art = new RuntimePose[] { new("idle.png","idle",1), new("idle-2.png","idle",9),
            new("curious.png","curious",3), new("happy.png","happy",1), new("gaming.png","gaming",5),
            new("mic-muted.png","mic-muted",1), new("sleep.png","sleep",7) };
        var c = new MinionContext("Everyday", false, false, false, false, true, false, true, true, false);
        var noon = new TimeOnly(12, 0);
        var a = new MinionRuntime(new Random(301));
        var b = new MinionRuntime(new Random(301));
        a.SetArt(art); b.SetArt(art);
        for (int i = 0; i < 200; i++)
            Check(a.Tick(S(i), noon, c) == b.Tick(S(i), noon, c), "seed produces same weighted sequence");
        // Compare first steady-state weighted picks across independent seeded sessions.
        int weighted = 0;
        for (int i = 0; i < 128; i++)
        {
            var r = new MinionRuntime(new Random(i));
            r.SetArt([art[0], art[1]]);
            if (r.Tick(S(0), noon, c).File == "idle-2.png") weighted++;
        }
        Check(weighted > 95 && weighted < 127, "idle variant weights are applied");

        var t = new MinionRuntime(new Random(9));
        t.SetArt(art);
        t.Tick(S(0), noon, c);
        Check(t.Offer(MinionCue.Hover, S(0), noon, c) && t.Tick(S(0), noon, c).State == "curious",
            "hover starts transient");
        var gaming = c with { Profile = "Gaming", MicMuted = true, QuietProfile = true };
        Check(t.Offer(MinionCue.Test, S(.5), noon, gaming) && t.Tick(S(.5), noon, gaming) is
            { State: "happy", Text: null, File: "happy.png" }, "priority, quiet profile, and profile/mic change during interruption");
        Check(!t.Offer(MinionCue.Test, S(1), noon, gaming), "per-cue cooldown");
        Check(t.Offer(MinionCue.Click, S(1), noon, gaming), "lower-priority click can wait");
        Check(t.Tick(S(3.5), noon, gaming) is { State: "happy", Text: null }, "queued visual still allowed in quiet profile");
        Check(t.Tick(S(7), noon, gaming).State == "mic-muted", "recompute persistent context after interruption");
        Check(t.Tick(S(8), noon, gaming with { MicMuted = false }).State is "gaming" or "idle", "profile detaches from old mic state");

        var few = new MinionRuntime(new Random(3));
        few.SetArt([art[0]]);
        Check(few.Offer(MinionCue.Test, S(0), noon, c), "single art still reacts");
        Check(few.Tick(S(0), noon, c) is { File:"idle.png", Text:not null, Emphasis:true }, "missing pose fallback");
        Check(few.Tick(S(1), noon, c with { ReducedMotion = true, Private = true }) is
            { File:"idle.png", Text:null, Emphasis:false }, "privacy and reduced motion independent");
        Check(few.Tick(S(2), noon, c).Text is null, "old dialogue doesn't reappear");
        Check(few.Offer(MinionCue.Click, S(2), noon, c), "pending before resume");
        Check(few.Tick(S(160), noon, c) is { State:"idle", Text:null, Emphasis:false }, "resume drops old events");
        Check(few.Offer(MinionCue.Test, S(161), noon, c with { Visual = false }) &&
              few.Tick(S(161), noon, c with { Visual = false }) is { State:"idle", Text:not null, Emphasis:false },
            "text only, no visual reaction");
        Check(few.Tick(S(162), noon, c with { Paused = true }) is { Text:null, Emphasis:false }, "pause drops reactions");

        var late = new TimeOnly(23, 55);
        var morning = new TimeOnly(6, 55);
        var quiet = new MinionRuntime(new Random(1));
        Check(quiet.Offer(MinionCue.Test,S(0),late,c) && quiet.Tick(S(0),late,c).Text is null &&
              quiet.Offer(MinionCue.Test,S(8),morning,c) && quiet.Tick(S(8),morning,c).Text is null, "overnight quiet hours");
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
        var first = TimeZoneInfo.ConvertTime(new DateTimeOffset(2026, 11, 1, 5, 30, 0, TimeSpan.Zero), zone);
        var repeated = TimeZoneInfo.ConvertTime(new DateTimeOffset(2026, 11, 1, 6, 30, 0, TimeSpan.Zero), zone);
        Check(first.Offset != repeated.Offset && TimeOnly.FromDateTime(first.DateTime) == TimeOnly.FromDateTime(repeated.DateTime) &&
            MinionRuntime.InHours(TimeOnly.FromDateTime(first.DateTime), new TimeOnly(22,0), new TimeOnly(7,0)),
            "repeated DST wall time follows the same overnight window");
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace TomoHaven;

internal enum MinionCue { Test, Click, Hover, CpuLoad, RamLoad, GpuLoad, VramLoad, TimerStarted, TimerSoon, TimerFinished, AgendaToday }
internal readonly record struct MinionContext(string Profile, bool MicMuted, bool Idle, bool Paused, bool QuietProfile,
    bool QuietHours, bool Private, bool Text, bool Visual, bool ReducedMotion, bool Visible = true, bool Chatter = false, bool SuppressGpuLoad = false);
internal readonly record struct RuntimePose(string File, string State, int Weight);
internal readonly record struct MinionFrame(string State, string? File, string? Text, bool Emphasis);

internal sealed class MinionRuntime(Random random)
{
    private readonly record struct Cue(string State, string Line, int Priority, int Hold, int Cooldown);
    private readonly record struct Pending(MinionCue Kind, Cue Config, TimeSpan Until, bool Text);
    private readonly Dictionary<MinionCue, TimeSpan> allowed = new();
    private readonly List<Pending> pending = new(3);
    private RuntimePose[] art = [];
    private MinionBehavior behavior = MinionBehavior.Default;
    private MinionCue? active;
    private Cue activeConfig;
    private TimeSpan end, lastTick, nextLine, routineEnd, bubbleUntil;
    private string? bubble, file, routine, route, state;
    private bool initialized, redraw;

    private static Cue Describe(MinionCue kind) => kind switch
    {
        MinionCue.Test => new("happy", "Companion reaction: hello!", 3, 3, 4),
        MinionCue.Click => new("happy", "Yes? I was busy doing absolutely nothing.", 2, 3, 8),
        _ => new("curious", "Hmm?", 1, 2, 20)
    };

    internal void SetArt(IEnumerable<RuntimePose> poses, MinionBehavior? behavior = null)
    {
        art = poses.Take(32).ToArray();
        var incoming = behavior ?? MinionBehavior.Default;
        if (incoming != this.behavior)
        {
            this.behavior = incoming;
            pending.Clear();
            active = null;
            bubble = null;
            route = null;
        }
        redraw = true;
        file = null;
    }

    internal static bool InHours(TimeOnly now, TimeOnly from, TimeOnly to) =>
        from < to ? now >= from && now < to : from > to && (now >= from || now < to);

    private bool CanSpeak(MinionContext c, TimeOnly local) => c.Visible && c.Text && !c.Paused &&
        !c.QuietProfile && !c.Private &&
        (!c.QuietHours || !InHours(local, new TimeOnly(22, 0), new TimeOnly(7, 0)));

    internal bool Offer(MinionCue kind, TimeSpan now, TimeOnly local, MinionContext c)
    {
        var reply = behavior.For(kind);
        return Offer(kind, Describe(kind) with { State = reply.Pose, Line = reply.Text }, now, local, c);
    }

    internal void OfferClickReport(string report, TimeSpan now, TimeOnly local, MinionContext c)
    {
        // Direct clicks are answers, not background chatter: neither a hover nor
        // a speech cooldown should cause a reading to be delayed or dropped.
        if (!c.Visible || c.Paused || (!c.Visual && !CanSpeak(c, local))) return;
        pending.RemoveAll(p => p.Kind is MinionCue.Click or MinionCue.Hover);
        Start(MinionCue.Click, new(behavior.Click.Pose, report, 4, 5, 0), now, local, c, immediateText: true);
    }

    internal bool OfferResource(ResourceAlert resource, TimeSpan now, TimeOnly local, MinionContext c)
    {
        var key = resource.Kind switch
        {
            ResourceKind.Cpu => MinionCue.CpuLoad, ResourceKind.Ram => MinionCue.RamLoad,
            ResourceKind.Gpu => MinionCue.GpuLoad, _ => MinionCue.VramLoad
        };
        if (c.SuppressGpuLoad && IsGpu(key)) return false;
        return Offer(key, new(resource.Rule.Pose, resource.Rule.Text, 4, 3, 5), now, local, c);
    }

    internal bool OfferSchedule(CompanionEvent kind, string message, TimeSpan now, TimeOnly local, MinionContext c)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > 120 || message.Any(char.IsControl) ||
            !CanSpeak(c, local)) return false;
        return kind switch
        {
            CompanionEvent.TimerStarted => Offer(MinionCue.TimerStarted, new("curious", message, 3, 4, 4), now, local, c),
            CompanionEvent.TimerSoon => Offer(MinionCue.TimerSoon, new("curious", message, 5, 5, 4), now, local, c),
            CompanionEvent.TimerFinished => Offer(MinionCue.TimerFinished, new("happy", message, 6, 6, 4), now, local, c),
            CompanionEvent.AgendaToday => Offer(MinionCue.AgendaToday, new("read", message, 3, 5, 60), now, local, c),
            _ => false
        };
    }

    private static bool IsGpu(MinionCue kind) => kind is MinionCue.GpuLoad or MinionCue.VramLoad;

    private bool Offer(MinionCue kind, Cue cue, TimeSpan now, TimeOnly local, MinionContext c)
    {
        if (!c.Visible || c.Paused || (!c.Visual && !CanSpeak(c, local)) ||
            (allowed.TryGetValue(kind, out var after) && now < after)) return false;
        allowed[kind] = now.Add(TimeSpan.FromSeconds(cue.Cooldown));
        Expire(now);
        if (active is null || cue.Priority > activeConfig.Priority)
        {
            Start(kind, cue, now, local, c); // higher priority replaces, doesn't replay interrupted reaction
        }
        else
        {
            if (pending.Count == 3 || pending.Any(p => p.Kind == kind) || active == kind) return false;
            pending.Add(new(kind, cue, now.Add(TimeSpan.FromSeconds(4)), CanSpeak(c, local)));
        }
        return true;
    }

    private void Start(MinionCue kind, Cue cue, TimeSpan now, TimeOnly local, MinionContext c, bool allowText = true, bool immediateText = false)
    {
        active = kind;
        activeConfig = cue;
        end = now.Add(TimeSpan.FromSeconds(cue.Hold));
        redraw = true;
        bubble = null;
        if (allowText && cue.Line.Length != 0 && (immediateText || now >= nextLine || cue.Priority >= 5) && CanSpeak(c, local))
        {
            bubble = cue.Line;
            bubbleUntil = end;
            nextLine = now.Add(TimeSpan.FromSeconds(6));
        }
    }

    private void Expire(TimeSpan now)
    {
        pending.RemoveAll(p => now >= p.Until);
        if (active is null || now < end) return;
        active = null;
        redraw = true;
        bubble = null;
    }

    internal MinionFrame Tick(TimeSpan now, TimeOnly local, MinionContext c)
    {
        // A sleep/resume or dashboard hide should not replay stale reactions.
        if (!c.Visible || c.Paused || (initialized && (now < lastTick || now - lastTick > TimeSpan.FromSeconds(6))))
        {
            pending.Clear();
            if (active is not null) redraw = true;
            active = null;
            bubble = null;
            routineEnd = now;
            if (now < lastTick) { allowed.Clear(); nextLine = now; }
        }
        initialized = true;
        lastTick = now;
        Expire(now);
        if (c.SuppressGpuLoad)
        {
            pending.RemoveAll(p => IsGpu(p.Kind));
            if (active is { } kind && IsGpu(kind))
            {
                active = null;
                bubble = null;
                redraw = true;
            }
        }
        if (now >= bubbleUntil) bubble = null;
        if (!CanSpeak(c, local))
        {
            bubble = null; // turning a privacy control off must not resurrect old dialogue
            for (int i = 0; i < pending.Count; i++) pending[i] = pending[i] with { Text = false };
        }
        if (active is null && c.Visible && !c.Paused && pending.Count != 0)
        {
            var next = pending.OrderByDescending(p => p.Config.Priority).First();
            pending.Remove(next);
            Start(next.Kind, next.Config, now, local, c, next.Text);
        }

        string desired = c.Paused || !c.Visual ? "idle" :
            active is not null ? activeConfig.State :
            c.MicMuted ? "mic-muted" : Baseline(now, local, c);
        if (redraw || state != desired)
        {
            redraw = false;
            state = desired;
            file = c.Paused || !c.Visual
                ? art.FirstOrDefault(a => a.File == "idle.png").File
                : ChoosePose(desired, file);
        }
        return new(desired, file, bubble, c.Visual && !c.ReducedMotion && active is not null);
    }

    private string Baseline(TimeSpan now, TimeOnly local, MinionContext c)
    {
        if (behavior.Routine == "idle") return "idle";
        bool night = behavior.Routine == "night-owl"
            ? InHours(local, new TimeOnly(2, 0), new TimeOnly(10, 0))
            : InHours(local, new TimeOnly(23, 0), new TimeOnly(6, 0));
        string nextRoute = c.Idle || night ? "night"
            : c.Profile == "Gaming" ? "gaming" : c.Profile == "Relax" ? "relax"
            : InHours(local, new TimeOnly(6, 0), new TimeOnly(11, 0)) ? "morning" : "day";
        if (route != nextRoute || now >= routineEnd)
        {
            (string State, int Weight)[] pool = nextRoute switch
            {
                "night" => [("sleep", 9), ("idle", 1)],
                "gaming" => [("gaming", 8), ("read", 1), ("idle", 2)],
                "relax" => [("read", 5), ("music", 5), ("idle", 2)],
                "morning" => [("idle", 5), ("happy", 3), ("curious", 2)],
                _ => [("read", 5), ("idle", 4), ("curious", 2)]
            };
            var eligible = pool.Where(p => p.State == "idle" || art.Any(a => a.State == p.State)).ToArray();
            if (eligible.Length > 1) eligible = eligible.Where(p => p.State != routine).ToArray();
            bool hadRoutine = route is not null;
            routine = Pick(eligible, p => p.Weight).State;
            if (hadRoutine && c.Chatter && c.Visual && CanSpeak(c, local) && now >= nextLine && random.Next(4) == 0)
            {
                bubble = routine == "sleep" ? "Even superior intelligences require downtime." :
                    "Still here. Judging the uptime.";
                bubbleUntil = now.Add(TimeSpan.FromSeconds(4));
                nextLine = now.Add(TimeSpan.FromSeconds(30));
            }
            route = nextRoute;
            routineEnd = now.Add(TimeSpan.FromSeconds(random.Next(22, 53)));
            redraw = true;
        }
        return routine ?? "idle";
    }

    private string? ChoosePose(string name, string? previous)
    {
        var variants = art.Where(a => a.State == name).ToArray();
        if (variants.Length == 0) variants = art.Where(a => a.State == "idle").ToArray();
        if (variants.Length == 0) return null;
        if (variants.Length > 1) variants = variants.Where(a => a.File != previous).ToArray();
        return Pick(variants, a => a.Weight).File;
    }

    private T Pick<T>(T[] options, Func<T, int> weight)
    {
        int draw = random.Next(options.Sum(weight));
        foreach (T option in options)
        {
            draw -= weight(option);
            if (draw < 0) return option;
        }
        return options[^1];
    }
}

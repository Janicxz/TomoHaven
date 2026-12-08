using System;
using System.Linq;

namespace TomoHaven;

internal static class ResourceRulesTests
{
    internal static void Run()
    {
        static void Check(bool yes, string name)
        {
            if (!yes) throw new InvalidOperationException("Resource rules: " + name);
        }
        var p = LoadPreferences.Defaults();
        Check(p.Valid() && p.Rules.All(r => r.Enabled) && !LoadPreferences.AllDisabled().Rules.Any(r => r.Enabled),
            "fresh defaults enable sustained load reactions, unreadable preferences can fail closed");
        p = p with { Rules = p.Rules.Select(r => r with
        { Enabled = true, Threshold = r.Kind == ResourceKind.Vram ? 4096 : 80, Seconds = 4 }).ToArray() };
        Check(p.Valid(), "custom limits");
        var tracker = new ResourceRules();
        ResourceAlert[] Sample(int at, double? cpu, int? ram, double? first, double? second = null,
            string profile = "Everyday", double? vram = null)
            => tracker.Sample(new(cpu, (uint?)ram, [new("Adapter A",first,vram),new("Adapter B",second,null)], []),
                p, profile, TimeSpan.FromSeconds(at));
        Check(Sample(0, 100, null, null).Length == 0 && Sample(2, 20, null, null).Length == 0 &&
            Sample(4, 100, null, null).Length == 0, "short spikes ignored");
        Check(Sample(6, 90, null, null).Length == 0 && Sample(8, 95, null, null).Single().Kind == ResourceKind.Cpu,
            "sustained load only");
        Check(Sample(10, null, null, null).Length == 0 && Sample(12, 75, null, null).Length == 0 &&
            Sample(14, 99, null, null).Length == 0 && Sample(16, 99, null, null).Length == 0 &&
            Sample(18, 99, null, null).Length == 0, "gap and hysteresis do not rearm");
        Sample(20, 30, null, null);
        Sample(22, 99, null, null);
        Sample(24, 99, null, null);
        Check(Sample(26, 99, null, null).Length == 0, "cooldown after genuine recovery");
        Check(Sample(80, 99, null, null).Length == 0 && Sample(82, 99, null, null).Length == 0 &&
            Sample(84, 99, null, null).Single().Kind == ResourceKind.Cpu, "resume requires fresh sustained interval");

        tracker.Reset();
        Sample(0, null, 86, 90, 97, "Gaming", 5000);
        Sample(2, null, 86, 91, 97, "Gaming", 5000);
        Check(Sample(4, null, 86, 99, 99, "Gaming", 5000).Single().Kind == ResourceKind.Ram,
            "Gaming suppression applies only to GPU/VRAM");
        Sample(6, null, null, 92, 96, vram: 5000);
        Sample(8, null, null, null, 99, vram: null);
        var b = Sample(10, null, null, 92, 99, vram: 5000).Single();
        Check(b.Kind == ResourceKind.Gpu && b.Adapter == "Adapter B", "independent adapters and missing counters");
        Sample(12, null, null, 94, 99, vram: 5001);
        var next = Sample(14, null, null, 99, 99, vram: 5002);
        Check(next.Length == 2 && next.All(e => e.Adapter == "Adapter A") &&
            next.Any(e => e.Kind == ResourceKind.Vram && e.Value == 5002), "dedicated VRAM in MiB");

        var runtime = new MinionRuntime(new Random(5));
        runtime.SetArt([new("idle.png","idle",1), new("warning.png","warning",1)]);
        var c = new MinionContext("Everyday", false, false, false, false, false, false, false, true, true);
        var time = new TimeOnly(12, 0);
        Check(runtime.OfferResource(b, TimeSpan.Zero, time, c) &&
            runtime.Tick(TimeSpan.Zero, time, c) is { State:"warning", File:"warning.png", Text:null, Emphasis:false },
            "configured pose works with text and effects off");
        var schedule = new MinionRuntime(new Random(5));
        var speaking = c with { Text = true };
        Check(schedule.OfferSchedule(CompanionEvent.TimerSoon, "Make tea: 10 seconds left.", TimeSpan.Zero, time, speaking)
            && schedule.Tick(TimeSpan.Zero, time, speaking).Text == "Make tea: 10 seconds left.", "upcoming timer appears");
        Check(schedule.OfferSchedule(CompanionEvent.TimerFinished, "Make tea: done.", TimeSpan.FromSeconds(1), time, speaking)
            && schedule.Tick(TimeSpan.FromSeconds(1), time, speaking).Text == "Make tea: done.",
            "completion interrupts an almost-done message instead of vanishing under its cooldown");
        Check(schedule.Tick(TimeSpan.FromSeconds(2), time, speaking with { Private = true }).Text is null &&
            !schedule.OfferSchedule(CompanionEvent.AgendaToday, "There are two items today.", TimeSpan.FromSeconds(3), time,
                speaking with { Private = true }), "calendar and timer comments obey Minion privacy");
        c = c with { Profile = "Gaming", SuppressGpuLoad = true };
        Check(runtime.Tick(TimeSpan.FromSeconds(1), time, c).State == "idle" &&
            !runtime.OfferResource(b, TimeSpan.FromSeconds(10), time, c), "active GPU reactions stop when switching to Gaming");
    }
}

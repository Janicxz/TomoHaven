using System;
using System.Collections.Generic;
using System.Linq;

namespace TomoHaven;

internal enum ResourceKind { Cpu, Ram, Gpu, Vram }
internal sealed record LoadRule(ResourceKind Kind, bool Enabled, int Threshold, int Seconds, string Pose, string Text)
{
    internal static int Max(ResourceKind kind) => kind == ResourceKind.Vram ? 262144 : 100;
    internal static string Label(ResourceKind kind) => kind switch
    {
        ResourceKind.Cpu => "CPU", ResourceKind.Ram => "RAM", ResourceKind.Gpu => "GPU",
        _ => "dedicated VRAM"
    };
    internal bool IsValid() => Enum.IsDefined(Kind) && Threshold >= 1 && Threshold <= Max(Kind)
        && Seconds is >= 4 and <= 300 && Pose is { Length: > 0 and <= 32 }
        && Pose[0] is >= 'a' and <= 'z' && Pose.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-')
        && Text is { Length: <= 120 } && !Text.Any(char.IsControl);
}
internal sealed record LoadPreferences(int Version, bool QuietGpuInGaming, LoadRule[] Rules)
{
    internal bool Valid() => Version == 1 && Rules is { Length: 4 } && Rules.All(r => r is not null && r.IsValid()) &&
        Rules.Select(r => r.Kind).Distinct().Count() == 4;
    internal static LoadPreferences Defaults() => new(1, true,
    [
        new(ResourceKind.Cpu, true, 90, 16, "warning", "The CPU is working overtime."),
        new(ResourceKind.Ram, true, 90, 16, "warning", "RAM is getting crowded."),
        new(ResourceKind.Gpu, true, 95, 20, "warning", "The GPU has been flat out for a while."),
        new(ResourceKind.Vram, true, 6144, 20, "warning", "Dedicated VRAM use is above the configured limit.")
    ]);
    internal static LoadPreferences AllDisabled()
    {
        var defaults = Defaults();
        return defaults with { Rules = defaults.Rules.Select(rule => rule with { Enabled = false }).ToArray() };
    }
    internal bool Allowed(ResourceKind kind, string profile) =>
        !QuietGpuInGaming || profile != "Gaming" || kind is not (ResourceKind.Gpu or ResourceKind.Vram);
}
internal sealed record ResourceAlert(ResourceKind Kind, string? Adapter, double Value, LoadRule Rule);

internal sealed class ResourceRules
{
    private sealed class State
    {
        internal TimeSpan Seen, Next;
        internal TimeSpan? Above;
        internal bool Latched;
    }
    private readonly Dictionary<(ResourceKind, string?), State> states = new();
    private TimeSpan? previous;

    internal void Suspend()
    {
        foreach (var state in states.Values) state.Above = null;
        previous = null;
    }
    internal void Reset() { states.Clear(); previous = null; }

    internal ResourceAlert[] Sample(SystemSample sample, LoadPreferences p, string profile, TimeSpan now)
    {
        if (previous is { } last && (now <= last || now - last > TimeSpan.FromSeconds(5))) Suspend();
        previous = now;
        var seen = new HashSet<(ResourceKind, string?)>();
        var fired = new List<ResourceAlert>();
        foreach (var rule in p.Rules)
        {
            if (!rule.Enabled) continue;
            switch (rule.Kind)
            {
                case ResourceKind.Cpu: Feed(rule, null, sample.Cpu); break;
                case ResourceKind.Ram: Feed(rule, null, sample.Ram); break;
                case ResourceKind.Gpu:
                case ResourceKind.Vram:
                    foreach (var gpu in sample.Adapters.Take(16))
                        Feed(rule, gpu.Id, rule.Kind == ResourceKind.Gpu ? gpu.Busy : gpu.DedicatedMiB);
                    break;
            }
        }
        foreach (var key in states.Keys.Where(k => !seen.Contains(k)).ToArray())
        {
            var state = states[key];
            state.Above = null;
            if (now - state.Seen > TimeSpan.FromMinutes(10)) states.Remove(key);
        }
        return fired.ToArray();

        void Feed(LoadRule rule, string? adapter, double? value)
        {
            var key = (rule.Kind, adapter);
            if (!seen.Add(key)) return;
            if (!states.TryGetValue(key, out var s))
            {
                if (states.Count >= 64)
                {
                    var oldest = states.MinBy(x => x.Value.Seen);
                    if (now - oldest.Value.Seen <= TimeSpan.FromSeconds(5)) return;
                    states.Remove(oldest.Key);
                }
                states.Add(key, s = new());
            }
            s.Seen = now;
            if (value is not double load || !double.IsFinite(load) || load < 0 ||
                (rule.Kind != ResourceKind.Vram && load > 100)) { s.Above = null; return; }
            double recovery = rule.Threshold * .9;
            if (load < recovery)
            {
                s.Above = null;
                s.Latched = false;
                return;
            }
            if (load < rule.Threshold) { s.Above = null; return; }
            if (s.Latched || !p.Allowed(rule.Kind, profile)) { s.Above = null; return; }
            s.Above ??= now;
            if (now - s.Above.Value < TimeSpan.FromSeconds(rule.Seconds) || now < s.Next) return;
            s.Latched = true;
            s.Next = now.Add(TimeSpan.FromSeconds(60));
            fired.Add(new(rule.Kind, adapter, load, rule));
        }
    }
}

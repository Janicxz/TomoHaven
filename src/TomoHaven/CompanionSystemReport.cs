using System;
using System.Collections.Generic;
using System.Linq;

namespace TomoHaven;

internal static class CompanionSystemReport
{
    internal static readonly TimeSpan MaxSampleAge = TimeSpan.FromSeconds(6);

    internal static string Create(SystemSample? sample, LoadPreferences preferences, string profile, string greeting)
    {
        if (sample is null) return "Checking the system. Try me again in a sec.";
        var readings = new List<(string Label, string Value, bool High)>();
        Add(ResourceKind.Ram, "RAM", sample.Ram, "%");
        Add(ResourceKind.Cpu, "CPU", sample.Cpu, "%");
        Add(ResourceKind.Gpu, "GPU", sample.Adapters.Select(a => a.Busy).Where(x => Valid(x) && x <= 100).Max(), "%");
        // Compare the limit per adapter, just like the sustained alert. Report the
        // highest per-adapter dedicated memory, never a percent of capacity.
        double? vram = sample.Adapters.Select(a => a.DedicatedMiB).Where(Valid).Max();
        Add(ResourceKind.Vram, "VRAM", vram, " MiB");
        if (readings.Count == 0) return "System readings aren’t available right now.";

        var high = readings.Where(x => x.High).ToArray();
        var normal = readings.Where(x => !x.High).ToArray();
        string warning = string.Join(" · ", high.Select(x => $"{x.Label} high ({x.Value})"));
        string rest = string.Join(" · ", normal.Select(x => $"{x.Label} {x.Value}"));
        if (high.Length > 0) return rest.Length == 0 ? warning : $"{warning}. {rest}";
        return greeting.Length > 0 && greeting.Length + rest.Length + 1 <= 120 ? $"{greeting} {rest}" : rest;

        static bool Valid(double? value) => value is double d && double.IsFinite(d) && d >= 0;
        void Add(ResourceKind kind, string label, double? value, string units)
        {
            if (!Valid(value) || value is not double load ||
                (kind != ResourceKind.Vram && load > 100)) return;
            var rule = preferences.Rules.FirstOrDefault(r => r.Kind == kind);
            bool high = rule is { Enabled: true } && preferences.Allowed(kind, profile) && load >= rule.Threshold;
            // Keep percentages below the nominal threshold from rounding up to it.
            readings.Add((label, $"{Math.Floor(load):0}{units}", high));
        }
    }

    internal static void Verify()
    {
        var p = LoadPreferences.Defaults();
        var sample = new SystemSample(17, 96, [new("A", 98, 6200), new("B", 25, 800)], []);
        var high = Create(sample, p, "Everyday", "Codec check!");
        var gaming = Create(sample, p, "Gaming", "");
        var calm = Create(new SystemSample(20, 42, [], []), p, "Everyday", "Codec check!");
        var missing = Create(new SystemSample(null, null, [], []), p, "Everyday", "");
        if (!high.StartsWith("RAM high (96%)", StringComparison.Ordinal) ||
            !high.Contains("GPU high (98%)") || !high.Contains("VRAM high (6200 MiB)") ||
            !high.Contains("CPU 17%") || gaming.Contains("GPU high") || gaming.Contains("VRAM high") ||
            !gaming.Contains("GPU 98%") || calm != "Codec check! RAM 42% · CPU 20%" ||
            !missing.Contains("aren’t available") || !Create(null, p, "Everyday", "").StartsWith("Checking "))
            throw new InvalidOperationException("Companion system report did not reflect the available samples and rules.");
    }
}

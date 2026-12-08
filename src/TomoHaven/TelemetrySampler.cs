using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;

namespace TomoHaven;

internal sealed record ProcessReading(int Id, long? Started, string Name, double? CpuSeconds, long? WorkingSet);
internal sealed record RankedProcess(string Name, int Id, double? Cpu, long? WorkingSet);
internal sealed record AdapterLoad(string Id, double? Busy, double? DedicatedMiB);
internal sealed record SystemSample(double? Cpu, uint? Ram, AdapterLoad[] Adapters, RankedProcess[] Processes)
{
    internal double? Gpu => Adapters.Select(x => x.Busy).Max();
    internal double? DedicatedMiB => Adapters.Any(x => x.DedicatedMiB.HasValue)
        ? Adapters.Sum(x => x.DedicatedMiB ?? 0) : null;
}

internal sealed class TelemetrySampler : IDisposable
{
    private readonly GpuCounters gpu = new();
    private (ulong Idle, ulong Total)? previousSystem;
    private ProcessReading[] previous = [];
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private double lastTime;

    internal SystemSample Sample(bool includeProcesses = true)
    {
        double seconds = clock.Elapsed.TotalSeconds;
        var readings = new List<ProcessReading>();
        foreach (Process proc in includeProcesses ? Process.GetProcesses() : Array.Empty<Process>())
        {
            using (proc)
            {
                string name;
                try { name = proc.ProcessName; }
                catch (Exception ex) when (Unavailable(ex)) { continue; }
                long? started = null;
                double? cpu = null;
                long? memory = null;
                try { started = proc.StartTime.ToUniversalTime().Ticks; cpu = proc.TotalProcessorTime.TotalSeconds; }
                catch (Exception ex) when (Unavailable(ex)) { }
                try { memory = proc.WorkingSet64; }
                catch (Exception ex) when (Unavailable(ex)) { }
                if (cpu.HasValue || memory.HasValue) readings.Add(new(proc.Id, started, name, cpu, memory));
            }
        }
        var snapshot = readings.ToArray();
        var ranked = Rank(previous, snapshot, seconds - lastTime, Environment.ProcessorCount);
        previous = snapshot;
        lastTime = seconds;
        var next = WindowsNative.Cpu();
        var load = WindowsNative.CpuPercent(previousSystem, next);
        previousSystem = next;
        return new SystemSample(load, WindowsNative.Memory(), gpu.Sample(), ranked);
    }

    private static bool Unavailable(Exception ex) => ex is Win32Exception or InvalidOperationException or NotSupportedException;

    internal static RankedProcess[] Rank(ProcessReading[] before, ProcessReading[] after, double interval, int processors)
    {
        var known = before.ToDictionary(x => x.Id);
        return after.Select(p =>
        {
            double? percent = null;
            if (interval > 0 && processors > 0 && p.Started is not null && known.TryGetValue(p.Id, out var old)
                && old.Started == p.Started && p.CpuSeconds is double cpu && old.CpuSeconds is double prior && cpu >= prior)
                percent = Math.Clamp(100 * (cpu - prior) / interval / processors, 0, 100);
            return new RankedProcess(p.Name, p.Id, percent, p.WorkingSet);
        }).ToArray();
    }

    public void Dispose() => gpu.Dispose();
}

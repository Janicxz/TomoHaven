using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace TomoHaven;

internal sealed partial class GpuCounters : IDisposable
{
    private nint query;
    private nint engines;
    private nint memory;
    private const uint MoreData = 0x800007d2;
    private const uint DoubleNoCap = 0x00008200;

    internal GpuCounters()
    {
        if (PdhOpenQuery(null, 0, out query) != 0) { query = 0; return; }
        if (PdhAddEnglishCounter(query, @"\GPU Engine(*)\Utilization Percentage", 0, out engines) != 0) engines = 0;
        if (PdhAddEnglishCounter(query, @"\GPU Adapter Memory(*)\Dedicated Usage", 0, out memory) != 0) memory = 0;
    }

    internal AdapterLoad[] Sample() => query != 0 && (engines != 0 || memory != 0) && PdhCollectQueryData(query) == 0
        ? Aggregate(Read(engines), Read(memory)) : [];

    [GeneratedRegex(@"^(?:pid_(?<pid>\d+)_)?(?<id>luid_0x[0-9a-f]+_0x[0-9a-f]+_phys_\d+)(?:_eng_(?<engine>\d+)(?:_.*)?)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InstanceName();

    internal static AdapterLoad[] Aggregate((string Name, double Value)[] engineRows, (string Name, double Value)[] memRows)
    {
        var perEngine = new Dictionary<(string Adapter, string Engine), double>();
        var memoryById = new Dictionary<string, double>();
        var seen = new HashSet<(string Adapter, string Engine, string Process)>();
        foreach (var row in engineRows)
        {
            var match = InstanceName().Match(row.Name);
            if (!match.Success || !match.Groups["engine"].Success || !double.IsFinite(row.Value) || row.Value < 0) continue;
            var id = match.Groups["id"].Value.ToLowerInvariant();
            var engine = match.Groups["engine"].Value;
            if (!seen.Add((id, engine, match.Groups["pid"].Value))) continue;
            var key = (id, engine);
            perEngine[key] = perEngine.GetValueOrDefault(key) + row.Value;
        }
        foreach (var row in memRows)
        {
            var match = InstanceName().Match(row.Name);
            if (!match.Success || match.Groups["engine"].Success || !double.IsFinite(row.Value) || row.Value < 0) continue;
            var id = match.Groups["id"].Value.ToLowerInvariant();
            memoryById[id] = Math.Max(memoryById.GetValueOrDefault(id), row.Value / (1024 * 1024));
        }
        var busyById = perEngine.GroupBy(pair => pair.Key.Adapter)
            .ToDictionary(g => g.Key, g => Math.Clamp(g.Max(pair => pair.Value), 0, 100));
        return busyById.Keys.Union(memoryById.Keys).Order().Select(id => new AdapterLoad(id,
            busyById.TryGetValue(id, out var busy) ? busy : null,
            memoryById.TryGetValue(id, out var dedicated) ? dedicated : null)).ToArray();
    }

    private static (string Name, double Value)[] Read(nint counter)
    {
        uint bytes = 0;
        if (counter == 0 || PdhGetFormattedCounterArray(counter, DoubleNoCap, ref bytes, out _, 0) != MoreData
            || bytes == 0 || bytes > 8 * 1024 * 1024) return [];
        nint buffer = Marshal.AllocHGlobal((int)bytes);
        try
        {
            uint capacity = bytes;
            if (PdhGetFormattedCounterArray(counter, DoubleNoCap, ref bytes, out uint count, buffer) != 0) return [];
            int stride = Marshal.SizeOf<CounterItem>();
            if (count > capacity / stride || count > 65536) return [];
            var result = new List<(string, double)>();
            for (int i = 0; i < (int)count; i++)
            {
                var item = Marshal.PtrToStructure<CounterItem>(buffer + stride * i);
                // PDH_CSTATUS_VALID_DATA and PDH_CSTATUS_NEW_DATA only.
                if (item.Value.Status is not (0 or 1) || item.Name == 0) continue;
                if (Marshal.PtrToStringUni(item.Name) is { Length: > 0 and <= 256 } label)
                    result.Add((label, item.Value.Number));
            }
            return result.ToArray();
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public void Dispose()
    {
        if (query == 0) return;
        PdhCloseQuery(query);
        query = engines = memory = 0;
    }

    [StructLayout(LayoutKind.Sequential)] private struct CounterValue { public uint Status; public double Number; }
    [StructLayout(LayoutKind.Sequential)] private struct CounterItem { public nint Name; public CounterValue Value; }
    [DllImport("pdh.dll", EntryPoint = "PdhOpenQueryW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhOpenQuery(string? source, nuint userData, out nint query);
    [DllImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhAddEnglishCounter(nint query, string path, nuint userData, out nint counter);
    [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(nint query);
    [DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW", ExactSpelling = true)]
    private static extern uint PdhGetFormattedCounterArray(nint counter, uint format, ref uint bytes, out uint count, nint buffer);
}

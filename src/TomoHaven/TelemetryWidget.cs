using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TomoHaven;

internal sealed class TelemetryWidget : StackPanel
{
    private readonly Expander details = new() { Header = "_Graphs and top processes", Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBlock adapters = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11 };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ListBox cpuRanks = new() { MaxHeight = 210, MinWidth = 160 };
    private readonly ListBox ramRanks = new() { MaxHeight = 210, MinWidth = 160 };
    private readonly ComboBox rankCount = new() { ItemsSource = new[] { 5, 10 }, SelectedIndex = 0, MinWidth = 60,
        HorizontalAlignment = HorizontalAlignment.Left };
    private readonly (TextBlock Label, Canvas Graph)[] lines = new (TextBlock, Canvas)[4];
    private readonly Queue<(double? Cpu, double? Ram, double? Gpu, double? Vram)> history = new();
    private const int HistoryLimit = 60;
    private TelemetrySampler? sampler;
    private bool busy;
    private int generation;
    private readonly Stopwatch sampleClock = Stopwatch.StartNew();
    private TimeSpan? nextRead;
    private RankedProcess[] latestRank = [];
    private bool ended;

    internal TelemetryWidget()
    {
        Children.Add(new TextBlock { Text = "System overview", FontSize = 16, FontWeight = FontWeights.SemiBold });
        var graphs = new StackPanel();
        var summary = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 4, 0, 0) };
        Children.Add(summary);
        for (int i = 0; i < lines.Length; i++)
        {
            var label = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 5, 2) };
            var graph = new Canvas { Width = 180, Height = 28, HorizontalAlignment = HorizontalAlignment.Left,
                IsHitTestVisible = false, Margin = new Thickness(0, 0, 0, 4) };
            lines[i] = (label, graph);
            summary.Children.Add(label);
            graphs.Children.Add(new TextBlock { Text = (new[] { "CPU", "RAM", "GPU", "Dedicated VRAM" })[i] });
            graphs.Children.Add(graph);
        }
        details.Content = graphs;
        details.Expanded += (_, _) => nextRead = default;
        Children.Add(details);
        graphs.Children.Add(adapters);
        graphs.Children.Add(new Label { Content = "Show _top processes", Target = rankCount });
        graphs.Children.Add(rankCount);
        graphs.Children.Add(new Label { Content = "Top CPU · % of machine capacity", Target = cpuRanks });
        AutomationProperties.SetName(cpuRanks, "Top CPU processes");
        graphs.Children.Add(cpuRanks);
        graphs.Children.Add(new Label { Content = "Top RAM · working set", Target = ramRanks });
        AutomationProperties.SetName(ramRanks, "Top RAM processes");
        graphs.Children.Add(ramRanks);
        var taskManager = new Button { Content = "_Open Task Manager", HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 6, 0, 0) };
        taskManager.Click += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "Taskmgr.exe"))
                    { UseShellExecute = true })?.Dispose();
                status.Text = "";
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            { status.Text = "Windows Task Manager could not be opened."; }
        };
        graphs.Children.Add(taskManager);
        graphs.Children.Add(status);
        rankCount.SelectionChanged += (_, _) => RenderRanks();
        Render(new SystemSample(null, null, [], []), captureHistory: false);
    }

    internal async Task RefreshAsync(bool companionNeedsSamples, Action<SystemSample> forward)
    {
        if (!IsVisible && !companionNeedsSamples) { if (nextRead.HasValue) Suspend(); return; }
        var now = sampleClock.Elapsed;
        if (busy || ended || (nextRead is { } next && now < next)) return;
        bool includeProcesses = IsVisible && details.IsExpanded;
        nextRead = now.Add(TimeSpan.FromSeconds(2));
        busy = true;
        int revision = generation;
        var active = sampler;
        try
        {
            var reading = await Task.Run(() =>
            {
                active ??= new TelemetrySampler();
                return active.Sample(includeProcesses);
            });
            if (generation == revision && !ended) Deliver(reading);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            if (generation == revision && !ended)
                Deliver(new SystemSample(null, null, [], []));
        }
        finally
        {
            busy = false;
            if (generation == revision && !ended) sampler = active;
            else { active?.Dispose(); sampler = null; }
        }

        void Deliver(SystemSample sample)
        {
            if (IsVisible) Render(sample);
            // The companion doesn't need a process list; forward only aggregate counters.
            forward(sample with { Processes = [] });
        }
    }

    internal void Suspend()
    {
        generation++;
        nextRead = default;
        if (!busy) { sampler?.Dispose(); sampler = null; }
    }

    internal void Close() { ended = true; Suspend(); }

    internal void Render(SystemSample sample, bool captureHistory = true)
    {
        if (captureHistory)
        {
            history.Enqueue((sample.Cpu, sample.Ram, sample.Gpu, sample.DedicatedMiB));
            if (history.Count > HistoryLimit) history.Dequeue();
        }
        Draw(0, "CPU", sample.Cpu, "%", history.Select(x => x.Cpu).ToArray(), 100);
        Draw(1, "RAM", sample.Ram, "%", history.Select(x => x.Ram).ToArray(), 100);
        Draw(2, "GPU", sample.Gpu, "%", history.Select(x => x.Gpu).ToArray(), 100);
        Draw(3, "VRAM", sample.DedicatedMiB, " MiB",
            history.Select(x => x.Vram).ToArray(), Math.Max(1, history.Select(x => x.Vram).Max() ?? 1));
        adapters.Text = sample.Adapters.Length == 0 ? "" : string.Join(Environment.NewLine, sample.Adapters.Take(8)
            .Select(x => $"{x.Id}: {Format(x.Busy, "%")} · {Format(x.DedicatedMiB, " MiB")}"));
        latestRank = sample.Processes;
        RenderRanks();
    }

    private static string Format(double? value, string suffix) => value.HasValue ? $"{value:0.#}{suffix}" : "unavailable";

    private void Draw(int index, string title, double? value, string suffix, double?[] samples, double bound)
    {
        var (label, graph) = lines[index];
        label.Text = $"{title}: {Format(value, suffix)}";
        graph.Children.Clear();
        Polyline? line = null;
        for (int i = 0; i < samples.Length; i++)
        {
            if (samples[i] is not double point) { line = null; continue; }
            if (line is null)
            {
                line = new Polyline { StrokeThickness = 1.5 };
                line.SetResourceReference(Shape.StrokeProperty, ThemeVisual.AccentKey);
                graph.Children.Add(line);
            }
            line.Points.Add(new Point((HistoryLimit - samples.Length + i) * 179.0 / (HistoryLimit - 1),
                27 - Math.Clamp(point / bound, 0, 1) * 26));
        }
    }

    private void RenderRanks()
    {
        int count = rankCount.SelectedItem is int size ? size : 5;
        cpuRanks.ItemsSource = RankLines(latestRank.Where(x => x.Cpu.HasValue).OrderByDescending(x => x.Cpu)
            .ThenBy(x => x.Id).Take(count).Select(x => $"{x.Name} ({x.Id}) · {x.Cpu:0.0}%"));
        ramRanks.ItemsSource = RankLines(latestRank.Where(x => x.WorkingSet.HasValue).OrderByDescending(x => x.WorkingSet)
            .ThenBy(x => x.Id).Take(count).Select(x => $"{x.Name} ({x.Id}) · {x.WorkingSet!.Value / 1048576.0:0.#} MiB"));
    }

    private static string[] RankLines(IEnumerable<string> lines)
    {
        var result = lines.ToArray();
        return result.Length == 0 ? ["No readable samples yet"] : result;
    }

    internal bool IsRendered => lines[0].Label.Text.StartsWith("CPU:", StringComparison.Ordinal) && cpuRanks.Items.Count >= 1;
    internal int HistoryCount => history.Count;
}

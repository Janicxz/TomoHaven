using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace TomoHaven;

internal sealed class TelemetryWidget : StackPanel
{
    private readonly Expander details = new() { Header = "_Top processes", Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ListBox cpuRanks = new() { MaxHeight = 150 };
    private readonly ListBox ramRanks = new() { MaxHeight = 150 };
    private readonly ComboBox rankCount = new() { ItemsSource = new[] { 5, 10 }, SelectedIndex = 0, Width = 64,
        HorizontalAlignment = HorizontalAlignment.Left };
    private readonly (TextBlock Label, Sparkline Graph)[] lines = new (TextBlock, Sparkline)[4];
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
        var processes = new StackPanel();
        var summary = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 4, 0, 0) };
        Children.Add(summary);
        for (int i = 0; i < lines.Length; i++)
        {
            var label = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
            var graph = new Sparkline { Height = 23, IsHitTestVisible = false, Margin = new Thickness(0, 3, 0, 0) };
            graph.SetResourceReference(Sparkline.InkProperty, ThemeVisual.AccentKey);
            var tile = new StackPanel { Margin = new Thickness(0, 0, i % 2 == 0 ? 8 : 0, 5) };
            tile.Children.Add(label);
            tile.Children.Add(graph);
            lines[i] = (label, graph);
            summary.Children.Add(tile);
        }
        details.Content = processes;
        details.Expanded += (_, _) => nextRead = default;
        Children.Add(details);
        ScrollViewer.SetHorizontalScrollBarVisibility(cpuRanks, ScrollBarVisibility.Disabled);
        ScrollViewer.SetHorizontalScrollBarVisibility(ramRanks, ScrollBarVisibility.Disabled);
        processes.Children.Add(new Label { Content = "Show _top processes", Target = rankCount });
        processes.Children.Add(rankCount);
        processes.Children.Add(new Label { Content = "Top CPU", ToolTip = "Percentage of machine capacity", Target = cpuRanks });
        AutomationProperties.SetName(cpuRanks, "Top CPU processes");
        processes.Children.Add(cpuRanks);
        processes.Children.Add(new Label { Content = "Top RAM · working set", Target = ramRanks });
        AutomationProperties.SetName(ramRanks, "Top RAM processes");
        processes.Children.Add(ramRanks);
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
        processes.Children.Add(taskManager);
        processes.Children.Add(status);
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
        if (sample.Adapters.Length > 0)
        {
            var adapterDetails = string.Join(Environment.NewLine, sample.Adapters.Take(8)
                .Select(x => $"{x.Id}: {Format(x.Busy, "%")} · {Format(x.DedicatedMiB, " MiB")}"));
            lines[2].Label.ToolTip = $"{lines[2].Label.Text}{Environment.NewLine}{adapterDetails}";
            lines[3].Label.ToolTip = $"{lines[3].Label.Text}{Environment.NewLine}{adapterDetails}";
        }
        latestRank = sample.Processes;
        RenderRanks();
    }

    private static string Format(double? value, string suffix) => value.HasValue ? $"{value:0.#}{suffix}" : "unavailable";

    private void Draw(int index, string title, double? value, string suffix, double?[] samples, double bound)
    {
        var (label, graph) = lines[index];
        label.Text = $"{title}: {Format(value, suffix)}";
        label.ToolTip = label.Text;
        graph.Update(samples, bound);
    }

    private sealed class Sparkline : FrameworkElement
    {
        internal static readonly DependencyProperty InkProperty = DependencyProperty.Register(
            "Ink", typeof(Brush), typeof(Sparkline),
            new FrameworkPropertyMetadata(SystemColors.HighlightBrush, FrameworkPropertyMetadataOptions.AffectsRender));

        private double?[] samples = [];
        private double bound = 1;

        internal void Update(double?[] history, double upperBound)
        {
            samples = history;
            bound = upperBound;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawing)
        {
            base.OnRender(drawing);
            if (ActualWidth <= 3 || ActualHeight <= 3 || GetValue(InkProperty) is not Brush ink) return;
            double width = ActualWidth - 2;
            double height = ActualHeight - 2;
            var border = new Pen(ink, 1);
            drawing.PushOpacity(0.35);
            drawing.DrawLine(border, new Point(1, height), new Point(width, height));
            drawing.Pop();

            var pen = new Pen(ink, 1.5);
            Point? previous = null;
            for (int i = 0; i < samples.Length; i++)
            {
                if (samples[i] is not double value)
                {
                    previous = null;
                    continue;
                }
                var point = new Point(
                    1 + (HistoryLimit - samples.Length + i) * (width - 1) / (HistoryLimit - 1),
                    height - Math.Clamp(value / bound, 0, 1) * (height - 1));
                if (previous is { } start) drawing.DrawLine(pen, start, point);
                else drawing.DrawEllipse(ink, null, point, 0.9, 0.9);
                previous = point;
            }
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
    internal bool GraphsVisibleByDefault => !details.IsExpanded && lines.All(x => x.Graph.IsVisible && x.Graph.ActualWidth > 0);
    internal int HistoryCount => history.Count;
}

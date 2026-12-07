using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace TomoHaven;

internal sealed partial class Dashboard
{
    private readonly LayoutFiles layoutFiles = LayoutFiles.User();
    private LayoutDocument layout = LayoutDocument.Preset("Sidekick columns");
    private readonly TextBlock layoutWarning = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBlock profileCaption = new() { FontSize = 16, Margin = new Thickness(0, 0, 0, 16) };
    private readonly Grid widgetArea = new();
    private readonly Border[] widgetBorders = [new(), new(), new()];
    private readonly DispatcherTimer layoutDebounce = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private FileSystemWatcher? layoutWatcher;
    private FrameworkElement? companionWidget;
    private FrameworkElement? clockWidget;
    private WindowsNative.Display[] availableDisplays = [];
    private DateTimeOffset displayRefreshAt;
    private int layoutGeneration;
    private bool layoutClosed;

    private void InitLayout(StackPanel panel)
    {
        if (!smoke)
        {
            var boot = layoutFiles.Startup();
            layout = boot.Layout;
            layoutWarning.Text = boot.Warning ?? "";
            if (boot.IsFirstRun)
                Loaded += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                    new Action(() => ShowLayoutSettings(firstRun: true)));
            layoutDebounce.Tick += (_, _) => _ = ReloadLayoutAsync();
            Closed += (_, _) =>
            {
                layoutClosed = true;
                layoutGeneration++;
                layoutDebounce.Stop();
                layoutWatcher?.Dispose();
            };
            StartLayoutWatcher();
        }

        panel.Children.Add(new TextBlock { Text = "TomoHaven", FontSize = 38, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(profileCaption);
        var actions = new WrapPanel();
        AddButton(actions, "_Layout settings", () => ShowLayoutSettings(firstRun: false));
        AddButton(actions, "_Hide to tray", Hide);
        AddButton(actions, "E_xit", () => Application.Current.Shutdown());
        panel.Children.Add(actions);
        panel.Children.Add(status);
        panel.Children.Add(layoutWarning);
        InitProfiles(panel);

        var pet = new StackPanel();
        pet.Children.Add(companion);
        pet.Children.Add(reactionText);
        var petActions = new WrapPanel();
        AddButton(petActions, "_Open PNG", Import);
        AddButton(petActions, "_Test reaction", Trigger);
        pet.Children.Add(petActions);
        companionWidget = pet;
        clockWidget = new Expander { Header = "Clock, calendar and timer", Content = localTime, IsExpanded = true };

        panel.Children.Add(widgetArea);
        RenderLayout();
    }

    private void ShowLayoutSettings(bool firstRun)
    {
        if (layoutClosed || !IsVisible || smoke) return;
        availableDisplays = WindowsNative.Displays();
        var dialog = new LayoutSettings(layoutFiles, layout, availableDisplays, firstRun) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.Saved is { } saved)
        {
            layoutGeneration++;
            layoutWarning.Text = "";
            ApplyLayout(saved);
            QueueLayoutReload(); // confirm current on-disk state after any concurrent editor write
        }
    }

    private void StartLayoutWatcher()
    {
        try
        {
            Directory.CreateDirectory(layoutFiles.Folder);
            var watcher = new FileSystemWatcher(layoutFiles.Folder, "layout.json")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName
            };
            layoutWatcher = watcher;
            watcher.Changed += (_, _) => SignalLayout();
            watcher.Created += (_, _) => SignalLayout();
            watcher.Deleted += (_, _) => SignalLayout();
            watcher.Renamed += (_, _) => SignalLayout();
            watcher.Error += (_, _) => SignalLayout();
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { layoutWarning.Text = "Layout auto-reload is unavailable."; }
    }

    private void SignalLayout()
    {
        if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(new Action(QueueLayoutReload));
    }

    private void QueueLayoutReload()
    {
        if (layoutClosed) return;
        layoutGeneration++;
        layoutDebounce.Stop();
        layoutDebounce.Start();
    }

    private async Task ReloadLayoutAsync()
    {
        layoutDebounce.Stop();
        int snapshot = layoutGeneration;
        var (next, warning) = await Task.Run(layoutFiles.Read);
        if (layoutClosed || snapshot != layoutGeneration) return;
        if (next is null)
        {
            layoutWarning.Text = warning ?? "Layout file is missing. Keeping the last valid layout.";
            return;
        }
        layoutWarning.Text = "";
        if (next == layout) return; // A settings save already applied this revision.
        ApplyLayout(next);
        layoutFiles.Remember(next);
    }

    private void ApplyLayout(LayoutDocument next)
    {
        if (layout == next) return;
        layout = next;
        RenderLayout();
        applied = null;
        displayRefreshAt = default;
        PlaceOnDisplay();
    }

    private void RenderLayout()
    {
        profileCaption.Text = $"{layout.Profile} · {layout.Template}";
        RefreshProfile();
        widgetArea.LayoutTransform = new ScaleTransform(layout.Scale, layout.Scale);
        foreach (var border in widgetBorders) border.Child = null;
        widgetArea.Children.Clear();
        widgetArea.ColumnDefinitions.Clear();
        widgetArea.RowDefinitions.Clear();
        string[] names = [layout.First, layout.Second, layout.Third];
        bool columns = layout.Template == "Sidekick columns" && names[0] != "Empty" &&
            names.Skip(1).Any(name => name != "Empty");
        if (columns)
        {
            widgetArea.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(layout.Split, GridUnitType.Star), MinWidth = 250 });
            widgetArea.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - layout.Split, GridUnitType.Star), MinWidth = 280 });
        }
        for (int i = 0; i < names.Length; i++)
        {
            widgetArea.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var card = widgetBorders[i];
            card.Child = names[i] switch
            {
                "System overview" => metrics,
                "Clock and timer" => clockWidget,
                "Companion" => companionWidget,
                _ => null
            };
            if (card.Child is null) continue;
            card.SetResourceReference(Border.BorderBrushProperty, SystemColors.ActiveBorderBrushKey);
            card.BorderThickness = new Thickness(1);
            card.Padding = new Thickness(12);
            card.Margin = new Thickness(4);
            card.HorizontalAlignment = layout.Template == "Center stage" ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            Grid.SetRow(card, columns && i > 0 ? i - 1 : i);
            Grid.SetColumn(card, columns && i > 0 ? 1 : 0);
            Grid.SetRowSpan(card, columns && i == 0 ? 3 : 1);
            widgetArea.Children.Add(card);
        }
    }

    internal bool LayoutRendered => widgetArea.Children.Count == 3 && profileCaption.Text.Contains("Everyday", StringComparison.Ordinal);
}

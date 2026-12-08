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
    private LayoutDocument layout = LayoutDocument.Preset("Right sidebar");
    private readonly TextBlock layoutWarning = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    private readonly Grid settingsFallback = new() { Margin = new Thickness(4) };
    private readonly Grid petCogSlot = new();
    private readonly StackPanel settingsPanel = new() { Margin = new Thickness(18) };
    private readonly Button settingsCog = new() { Content = "⚙", FontSize = 18, Width = 34, Height = 32, Padding = new Thickness(0),
        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, ToolTip = "Dashboard settings" };
    private Window? settingsWindow;
    private Window SettingsOwner => settingsWindow ?? this;
    private bool firstRunTheme;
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
            firstRunTheme = boot.IsFirstRun;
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

        var actions = new WrapPanel();
        AddButton(actions, "_Layout and monitor", () => ShowLayoutSettings(firstRun: false));
        InitTheme(settingsPanel, actions);
        if (firstRunTheme && !File.Exists(new ThemeFiles(layoutFiles.Folder).Location) && string.IsNullOrEmpty(themeNotice.Text))
            themes = ThemeDocument.FirstRun;
        AddButton(actions, "_Info…", ShowBuildInfo);
        AddButton(actions, "_Hide to tray", () => { settingsWindow?.Close(); Hide(); });
        AddButton(actions, "E_xit", () => Application.Current.Shutdown());
        settingsPanel.Children.Add(actions);
        settingsPanel.Children.Add(status);
        InitProfiles(settingsPanel);

        System.Windows.Automation.AutomationProperties.SetName(settingsCog, "Dashboard settings");
        settingsCog.Click += (_, _) => ShowDashboardSettings();
        panel.Children.Add(settingsFallback);
        panel.Children.Add(layoutWarning);

        var pet = new StackPanel();
        pet.Children.Add(petCogSlot);
        var petSettings = new StackPanel();
        InitMinions(pet, new WrapPanel(), petSettings);
        settingsPanel.Children.Add(new Expander { Header = "Companion", Content = petSettings, Margin = new Thickness(0, 8, 0, 0) });
        companionWidget = pet;
        clockWidget = localTime;

        panel.Children.Add(widgetArea);
        RenderLayout();
    }

    private void ShowDashboardSettings()
    {
        if (settingsWindow is not null || !IsVisible) return;
        var scroll = new ScrollViewer { Content = settingsPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var dialog = new Window
        {
            Owner = this, Title = "Dashboard settings", Width = 420, Height = 520, MinWidth = 300, MinHeight = 260,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = scroll
        };
        settingsWindow = dialog;
        StyleDialog(dialog);
        try { dialog.ShowDialog(); }
        finally { scroll.Content = null; settingsWindow = null; }
    }

    private void SaveFirstRunTheme(string name)
    {
        var next = themes with { Selected = name };
        new ThemeFiles(layoutFiles.Folder).Save(next);
        themes = next;
        themeNotice.Text = "";
        ApplyProfileTheme();
    }

    private void ShowLayoutSettings(bool firstRun)
    {
        if (layoutClosed || !IsVisible || smoke) return;
        availableDisplays = WindowsNative.Displays();
        var dialog = new LayoutSettings(layoutFiles, layout, availableDisplays, firstRun,
            themes.Selected, themes.Customs.Select(x => x.Name), firstRun ? SaveFirstRunTheme : null) { Owner = SettingsOwner };
        StyleDialog(dialog);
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
        RefreshProfile();
        widgetArea.LayoutTransform = new ScaleTransform(layout.Scale, layout.Scale);
        foreach (var border in widgetBorders) border.Child = null;
        widgetArea.Children.Clear();
        widgetArea.ColumnDefinitions.Clear();
        widgetArea.RowDefinitions.Clear();
        string[] names = [layout.First, layout.Second, layout.Third];
        petCogSlot.Children.Clear();
        settingsFallback.Children.Clear();
        bool hasCompanion = names.Contains("Companion");
        settingsFallback.Visibility = hasCompanion ? Visibility.Collapsed : Visibility.Visible;
        (hasCompanion ? petCogSlot : settingsFallback).Children.Add(settingsCog);
        for (int i = 0; i < names.Length; i++)
        {
            widgetArea.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var card = widgetBorders[i];
            card.Child = names[i] switch
            {
                "System overview" => metrics,
                "Clock and timer" => clockWidget,
                "Media and audio" => media,
                "Companion" => companionWidget,
                _ => null
            };
            if (card.Child is null) continue;
            card.SetResourceReference(Border.BorderBrushProperty, ThemeVisual.BorderKey);
            card.SetResourceReference(Border.BackgroundProperty, ThemeVisual.SurfaceKey);
            card.BorderThickness = new Thickness(1);
            card.Padding = new Thickness(9);
            card.CornerRadius = new CornerRadius(8);
            card.Margin = new Thickness(4);
            card.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetRow(card, i);
            widgetArea.Children.Add(card);
        }
        ApplyProfileTheme();
    }

    internal bool LayoutRendered => widgetArea.Children.Count == 3
        && ReferenceEquals(widgetBorders[0].Child, companionWidget) && ReferenceEquals(widgetBorders[1].Child, localTime)
        && ReferenceEquals(widgetBorders[2].Child, metrics);
    internal void VerifySidebar()
    {
        if (!LayoutRendered) throw new InvalidOperationException("Sidebar widget order");
        PlaceOnDisplay();
        if (WindowsNative.ResolveDisplay(availableDisplays, layout.Monitor)?.Screen?.WorkingArea is { Width: > 0, Height: > 0 } area &&
            (applied is not { } placed || !area.Contains(placed) || placed.Width >= area.Width || placed.Height >= area.Height))
            throw new InvalidOperationException($"Sidebar native placement: area {area}, applied {applied}");
        if (WindowState != WindowState.Normal || ShowInTaskbar || !settingsCog.IsVisible || settingsPanel.Parent is not null ||
            !ReferenceEquals(settingsCog.Parent, petCogSlot) || settingsFallback.Visibility != Visibility.Collapsed)
            throw new InvalidOperationException("Sidebar visibility or settings cog placement");
        if (Content is not ScrollViewer scroll || scroll.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled ||
            scroll.ScrollableWidth > 0.1)
            throw new InvalidOperationException("Sidebar must fit the viewport horizontally");

        UpdateLayout();
        if (!metrics.GraphsVisibleByDefault || !localTime.SidebarCalendarReady || poseStage.ActualHeight <= 160)
            throw new InvalidOperationException("The graph tiles, calendar, and expanded companion view must be visible by default");

        var previous = layout;
        try
        {
            layout = LayoutDocument.Preset("Utility only");
            RenderLayout();
            if (!ReferenceEquals(settingsCog.Parent, settingsFallback) || settingsFallback.Visibility != Visibility.Visible)
                throw new InvalidOperationException("Utility-only layout must retain a visible settings cog");
        }
        finally { layout = previous; RenderLayout(); }
    }
}

using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace TomoHaven;

internal sealed class Dashboard : Window
{
    private readonly TextBlock metrics = new() { FontSize = 24 };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock reactionText = new() { FontSize = 20 };
    private readonly Image companion = new() { Width = 224, Height = 160, Stretch = Stretch.Uniform };
    private readonly LocalTimeWidgets localTime = new();
    private readonly Reaction reaction = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly ComboBox displays = new() { MinWidth = 250, Margin = new Thickness(0, 4, 0, 10) };
    private readonly bool smoke;
    private (ulong Idle, ulong Total)? lastCpu;
    private string? preferredDisplay;
    private string[] displayedDevices = [];
    private bool syncingDisplays;
    private Drawing.Rectangle? applied;
    private HwndSource? source;
    private bool registered;
    private const int ToggleId = 1;

    internal Dashboard(bool smoke = false)
    {
        this.smoke = smoke;
        Title = "TomoHaven";
        Width = 600;
        Height = 480;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Topmost = false;
        ShowActivated = false;

        using (var stock = Pose.StockPng()) companion.Source = Pose.Load(stock);
        RenderOptions.SetBitmapScalingMode(companion, BitmapScalingMode.NearestNeighbor);
        var panel = new StackPanel { Margin = new Thickness(28) };
        panel.Children.Add(new TextBlock { Text = "TomoHaven", FontSize = 38, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock { Text = "M0 · Dashboard prototype", FontSize = 16, Margin = new Thickness(0, 0, 0, 16) });
        panel.Children.Add(metrics);
        panel.Children.Add(new Label { Content = "_Monitor", Target = displays });
        panel.Children.Add(displays);
        displays.SelectionChanged += (_, _) =>
        {
            if (syncingDisplays || displays.SelectedItem is not string name) return;
            preferredDisplay = name;
            PlaceOnDisplay();
        };
        panel.Children.Add(status);
        panel.Children.Add(companion);
        panel.Children.Add(reactionText);
        var buttons = new WrapPanel();
        AddButton(buttons, "_Open PNG", Import);
        AddButton(buttons, "_Test reaction", Trigger);
        AddButton(buttons, "_Hide to tray", Hide);
        AddButton(buttons, "E_xit", () => Application.Current.Shutdown());
        panel.Children.Add(buttons);
        panel.Children.Add(new Expander { Header = "Clock, calendar and timer", Content = localTime,
            IsExpanded = true, Margin = new Thickness(0, 20, 0, 0) });
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        SourceInitialized += (_, _) =>
        {
            source = (HwndSource)PresentationSource.FromVisual(this);
            source.AddHook(HandleMessage);
            if (!smoke) registered = WindowsNative.RegisterHotKey(source.Handle, ToggleId,
                WindowsNative.HotkeyModifiers, WindowsNative.ToggleKey);
            status.Text = registered ? "Ctrl+Shift+F12 toggles the dashboard." :
                "Hotkey unavailable. Use the tray icon to show or hide the dashboard.";
        };
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                lastCpu = WindowsNative.Cpu();
                Refresh();
                if (!smoke) timer.Start();
            }
            else
            {
                timer.Stop();
                applied = null;
            }
        };
        timer.Tick += (_, _) => Refresh();
        Closed += (_, _) =>
        {
            timer.Stop();
            if (source is { IsDisposed: false })
            {
                if (registered) WindowsNative.UnregisterHotKey(source.Handle, ToggleId);
                source.RemoveHook(HandleMessage);
            }
        };
        RefreshReaction();
    }

    private static void AddButton(Panel panel, string title, Action run)
    {
        var button = new Button { Content = title, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 12, 8, 0) };
        button.Click += (_, _) => run();
        panel.Children.Add(button);
    }

    internal void Toggle()
    {
        if (IsVisible && WindowState != WindowState.Minimized) Hide();
        else
        {
            WindowState = WindowState.Normal;
            Show();
            PlaceOnDisplay();
        }
    }

    private IntPtr HandleMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WindowsNative.HotkeyMessage && wParam.ToInt32() == ToggleId)
        {
            handled = true;
            Dispatcher.BeginInvoke(new Action(Toggle));
        }
        else if (message == WindowsNative.DisplayChange && IsVisible)
            Dispatcher.BeginInvoke(new Action(PlaceOnDisplay));
        return IntPtr.Zero;
    }

    private void PlaceOnDisplay()
    {
        if (source is not { IsDisposed: false }) return;
        var screens = Forms.Screen.AllScreens;
        var screen = WindowsNative.ResolveDisplay(screens, preferredDisplay);
        var names = screens.Select(s => s.DeviceName).ToArray();
        syncingDisplays = true;
        try
        {
            if (!names.SequenceEqual(displayedDevices))
            {
                displays.ItemsSource = names;
                displayedDevices = names;
            }
            displays.SelectedItem = screen?.DeviceName;
        }
        finally { syncingDisplays = false; }

        if (screen is not null && screen.WorkingArea is var area && area.Width > 0 && area.Height > 0
            && applied != area && WindowsNative.Place(source.Handle, area))
            applied = area;
    }

    private void Refresh()
    {
        PlaceOnDisplay();
        var cpu = WindowsNative.Cpu();
        var load = WindowsNative.CpuPercent(lastCpu, cpu);
        lastCpu = cpu;
        var ram = WindowsNative.Memory();
        metrics.Text = $"CPU {Percent(load)}    RAM {Percent(ram)}";
        RefreshReaction();
    }

    private static string Percent(double? value) => value.HasValue ? $"{value:0}%" : "unavailable";

    private void Import()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "PNG image (*.png)|*.png", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            using var png = File.OpenRead(dialog.FileName);
            companion.Source = Pose.Load(png);
            status.Text = "PNG loaded for this session.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException
            or ArgumentException or FormatException or System.Runtime.InteropServices.COMException)
        {
            status.Text = "Could not load that PNG. Choose a valid image under 12 MiB and 8 megapixels.";
        }
    }

    internal void Trigger()
    {
        reaction.Trigger(DateTimeOffset.UtcNow);
        RefreshReaction();
    }

    private void RefreshReaction()
    {
        bool active = reaction.Active(DateTimeOffset.UtcNow);
        companion.Opacity = active ? 0.65 : 1;
        reactionText.Text = active ? "Companion reaction: hello!" : "Companion idle";
    }

    internal bool LocalTimeRendered => localTime.IsLive;

    internal bool ReactionRendered => companion.Source is not null && reactionText.Text == "Companion reaction: hello!";
}

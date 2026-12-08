using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace TomoHaven;

internal sealed partial class Dashboard : Window
{
    private readonly TelemetryWidget metrics = new();
    private readonly MediaPane media = new(new WindowsMediaAudio());
    private bool? microphoneMuted;
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock reactionText = new() { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
    private readonly StackPanel reactionBubble = new()
    {
        Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Center,
        MaxWidth = 292, Margin = new Thickness(4, 3, 4, 3)
    };
    private readonly Image companion = new() { Width = PoseStageWidth, Height = PoseStageHeight, Stretch = Stretch.Uniform };
    private readonly LocalTimeWidgets localTime = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly bool smoke;
    private Drawing.Rectangle? applied;
    private HwndSource? source;
    private bool registered, draggingSidebar;
    private const int ToggleId = 1;

    internal Dashboard(bool smoke = false)
    {
        this.smoke = smoke;
        Title = "TomoHaven";
        Width = WindowsNative.SidebarWidth;
        Height = WindowsNative.SidebarHeight;
        ShowInTaskbar = false;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ResizeMode = ResizeMode.NoResize;
        ShowActivated = false;

        using (var stock = Pose.StockPng()) companion.Source = Pose.Load(stock);
        RenderOptions.SetBitmapScalingMode(companion, BitmapScalingMode.NearestNeighbor);
        var panel = new StackPanel { Margin = new Thickness(8) };
        media.MuteChanged += muted => { microphoneMuted = muted; RefreshReaction(); };
        localTime.StyleSettingsWindow = StyleDialog;
        if (!smoke) localTime.SetAgendaStore(new LocalAgendaStore(Path.Combine(layoutFiles.Folder, "agenda.json")));
        localTime.CompanionMessage += OfferCompanionEvent;
        InitLayout(panel);
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

        SourceInitialized += (_, _) =>
        {
            source = (HwndSource)PresentationSource.FromVisual(this);
            source.AddHook(HandleMessage);
            if (!smoke) registered = WindowsNative.RegisterHotKey(source.Handle, ToggleId,
                WindowsNative.HotkeyModifiers, WindowsNative.ToggleKey);
            RegisterProfileKey();
            status.Text = registered ? "Ctrl+Shift+F12 toggles the dashboard." :
                "Hotkey unavailable. Use the tray icon to show or hide the dashboard.";
        };
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                Refresh();
                if (!smoke) timer.Start();
            }
            else
            {
                timer.Stop();
                metrics.Suspend();
                media.Suspend();
                resourceRules.Suspend();
                ClearCompanionSample();
                applied = null;
                RefreshReaction();
            }
        };
        Loaded += (_, _) => PlaceOnDisplay();
        StateChanged += (_, _) => Refresh();
        timer.Tick += (_, _) => Refresh();
        Closed += (_, _) =>
        {
            timer.Stop();
            metrics.Close();
            media.Close();
            if (source is { IsDisposed: false })
            {
                UnregisterProfileKey();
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
            displayRefreshAt = default;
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
        else if (message == WindowsNative.HotkeyMessage && wParam.ToInt32() == CycleId && cycleRegistered)
        {
            handled = true;
            Dispatcher.BeginInvoke(new Action(CycleProfile));
        }
        else if (message == WindowsNative.DisplayChange)
        {
            displayRefreshAt = default;
            if (IsVisible) Dispatcher.BeginInvoke(new Action(PlaceOnDisplay));
        }
        return IntPtr.Zero;
    }

    private void PlaceOnDisplay()
    {
        if (draggingSidebar || source is not { IsDisposed: false }) return;
        var now = DateTimeOffset.UtcNow;
        if (now >= displayRefreshAt)
        {
            availableDisplays = WindowsNative.Displays();
            displayRefreshAt = now.AddSeconds(5);
        }
        var display = WindowsNative.ResolveDisplay(availableDisplays, layout.Monitor, layout.Position);
        if (display?.Screen is not { } screen || screen.WorkingArea is not { Width: > 0, Height: > 0 } area) return;
        var position = string.Equals(display.Id, layout.Position?.DisplayId, StringComparison.OrdinalIgnoreCase) ? layout.Position : null;
        var target = WindowsNative.SidebarBounds(area, WindowsNative.DisplayDpi(area), position);
        if (applied != target && WindowsNative.Place(source.Handle, target)) applied = target;
    }

    private void MoveSidebar(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed || draggingSidebar ||
            source is not { IsDisposed: false } window || WindowsNative.WindowBounds(window.Handle) is not { } before)
            return;
        e.Handled = true;
        draggingSidebar = true;
        try { DragMove(); }
        catch (InvalidOperationException) when (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) { return; }
        finally { draggingSidebar = false; }

        if (window.IsDisposed || WindowsNative.WindowBounds(window.Handle) is not { } after || after == before) return;
        availableDisplays = WindowsNative.Displays();
        var destination = Forms.Screen.FromRectangle(after);
        var display = availableDisplays.FirstOrDefault(d => d.Screen?.DeviceName == destination.DeviceName);
        if (display?.Id is not { Length: > 0 } id || destination.WorkingArea is not { Width: > 0, Height: > 0 } work)
        {
            applied = null;
            PlaceOnDisplay();
            return;
        }

        layout = layout with { Position = WindowsNative.CaptureSidebarPosition(id, work, WindowsNative.DisplayDpi(work), after.Location) };
        applied = null;
        PlaceOnDisplay(); // resize for the destination DPI and clamp to its work area
        layoutWarning.Text = "";
        if (!smoke)
        {
            try { layoutFiles.Save(layout); QueueLayoutReload(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { layoutWarning.Text = "Couldn't save the new sidebar position."; }
        }
    }

    private void Refresh()
    {
        PlaceOnDisplay();
        if (!smoke && WindowState != WindowState.Minimized)
            _ = metrics.RefreshAsync(NeedsResourceSamples() ||
                (runtimeReady && minionOptions.Click && !pausedMinion && !muteMinion && poseStage.IsVisible), ConsumeResourceSample);
        else if (!smoke) { metrics.Suspend(); resourceRules.Suspend(); ClearCompanionSample(); }
        if (!smoke && WindowState != WindowState.Minimized) _ = media.RefreshAsync();
        else if (!smoke) media.Suspend();
        RefreshReaction();
    }

    internal bool TelemetryRendered => metrics.IsRendered;

    private void Import()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "PNG image (*.png)|*.png", CheckFileExists = true };
        if (dialog.ShowDialog(SettingsOwner) != true) return;
        ImportPng(dialog.FileName);
    }

    private void ImportPng(string path)
    {
        try
        {
            using var png = File.OpenRead(MinionPackage.LocalPath(path));
            var image = Pose.Load(png);
            ClearPackage();
            companion.Source = image;
            status.Text = "PNG loaded for this session.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException
            or ArgumentException or FormatException or System.Runtime.InteropServices.COMException)
        {
            status.Text = "Could not load that PNG. Choose a valid image under 12 MiB and 8 megapixels.";
        }
    }

    internal bool LocalTimeRendered => localTime.IsLive;
}

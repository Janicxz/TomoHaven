using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace TomoHaven;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--smoke-test", var reportPath]) return Smoke(reportPath);
        if (args is ["--make-sample-companions" or "--make-sample-minions", var directory]) return SampleMinions.Write(directory);
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        var dashboard = new Dashboard();
        app.MainWindow = dashboard;
        using var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Show / hide dashboard", null, (_, _) => dashboard.Toggle());
        dashboard.AddProfileTrayMenu(menu);
        menu.Items.Add("Info…", null, (_, _) => dashboard.ShowBuildInfo());
        menu.Items.Add("Exit TomoHaven", null, (_, _) => app.Shutdown());
        using var tray = new Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Text = "TomoHaven",
            ContextMenuStrip = menu,
            Visible = true
        };
        tray.DoubleClick += (_, _) => dashboard.Toggle();
        try { dashboard.Show(); return app.Run(); }
        finally { tray.Visible = false; }
    }

    private static int Smoke(string report)
    {
        try
        {
            static void Check(bool valid, string name)
            {
                if (!valid) throw new InvalidOperationException(name);
            }

            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            BuildInfo.Current.VerifyExpected();
            LocalTimeWidgets.TestNamedTimerAndAgenda();
            using var png = Pose.StockPng();
            var pose = Pose.Load(png);
            Check(pose.IsFrozen && pose.PixelWidth == 36 && pose.PixelHeight == 32, "stock PNG decode");
            var bad = png.ToArray();
            bad[16] = 127;
            try { Pose.Load(new MemoryStream(bad)); throw new InvalidOperationException("oversized PNG accepted"); }
            catch (InvalidDataException) { }
            MinionRuntimeTests.Run();
            ResourceRulesTests.Run();
            Check(WindowsNative.CpuPercent((100, 200), (125, 300)) == 75
                && WindowsNative.CpuPercent((100, 200), (90, 300)) is null, "CPU math");
            Check(WindowsNative.Cpu() is not null && WindowsNative.Memory() is <= 100, "native CPU/RAM");

            var oldProc = new ProcessReading[] { new(7, 100, "same", 2, 1024), new(8, 100, "old", 9, 2048) };
            var newProc = new ProcessReading[] { new(7, 100, "same", 3, 4096), new(8, 200, "reused", 10, 2048),
                new(9, null, "limited", null, 4096) };
            var ranks = TelemetrySampler.Rank(oldProc, newProc, 2, 4);
            Check(ranks[0].Cpu == 12.5 && ranks[1].Cpu is null && ranks[2].Cpu is null
                && ranks[2].WorkingSet == 4096, "process CPU normalization, PID reuse and inaccessible CPU");
            const string gpuA = "luid_0x00000000_0x000000AA_phys_0";
            const string gpuB = "luid_0x00000000_0x000000BB_phys_0";
            var adapters = GpuCounters.Aggregate(
                [($"pid_1_{gpuA}_eng_0_engtype_3D", 25), ($"pid_2_{gpuA}_eng_0_engtype_3D", 30),
                 ($"pid_1_{gpuA}_eng_1_engtype_Copy", 26), ($"pid_1_{gpuB}_eng_0_engtype_3D", 0)],
                [(gpuA, 100 * 1048576), ("bad instance", 20)]);
            Check(adapters.Length == 2 && adapters[0].Busy == 55 && adapters[0].DedicatedMiB == 100
                && adapters[1].Busy == 0 && adapters[1].DedicatedMiB is null, "busiest engine and unknown memory");
            var sample = new SystemSample(20, 50, adapters, ranks);
            var history = new TelemetryWidget();
            for (int i = 0; i < 65; i++) history.Render(sample);
            Check(history.HistoryCount == 60 && history.IsRendered, "history is bounded and rank render succeeds");
            using (var probe = new TelemetrySampler())
            {
                var native = probe.Sample();
                Check(native.Ram is <= 100 && native.Processes.Length > 0, "native Windows process and RAM sample");
            }
            var boundary = new DateOnly(2027, 1, 1);
            Check(LocalTime.IsoWeek(boundary) == "2026-W53" &&
                LocalTime.MonthStart(boundary, DayOfWeek.Monday) == new DateOnly(2026, 12, 28), "ISO week/year and Monday-first");
            var eastern = TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
            var beforeDst = new DateTimeOffset(2026, 3, 8, 6, 59, 0, TimeSpan.Zero);
            Check(LocalTime.InZone(beforeDst, eastern).Hour == 1 &&
                LocalTime.InZone(beforeDst.AddMinutes(1), eastern).Hour == 3, "time zone DST transition");
            var eventDates = new AgendaDate("Test", boundary, boundary.AddDays(1));
            Check(eventDates.IsOn(boundary) && eventDates.IsOn(boundary.AddDays(1))
                && !eventDates.IsOn(boundary.AddDays(2)), "multi-day inclusive agenda");
            var countdown = new Countdown();
            countdown.Start(TimeSpan.FromMinutes(5), TimeSpan.Zero);
            countdown.Pause(TimeSpan.FromMinutes(2));
            Check(countdown.Remaining(TimeSpan.FromMinutes(10)) == TimeSpan.FromMinutes(3), "paused timer");
            countdown.Resume(TimeSpan.FromMinutes(10));
            Check(countdown.Remaining(TimeSpan.FromMinutes(13)) == TimeSpan.Zero, "resumed timer completion");

            var root = Path.Combine(Path.GetTempPath(), "TomoHaven-layout-tests-" + Guid.NewGuid().ToString("N"));
            try
            {
                Dashboard.TestThemeStore(root);
                var profiles = new ProfileFiles(root);
                var defaults = profiles.Read().Data;
                Check(defaults.IsValid() && ProfileDocument.Next("Relax") == "Everyday", "built-in profiles and cycle wrap");
                Check(ProfileDocument.Shortcut(defaults.CycleKey) == "Ctrl+Shift+F11", "cycle shortcut label");
                var ownAction = new QuickAction("Open example", "Website", "https://example.com");
                var changed = defaults with { Entries = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(defaults.Entries,
                    x => x.Name == "Gaming" ? x with { Actions = [ownAction] } : x)), CycleKey = ProfileDocument.Keys[0] };
                profiles.Save(changed);
                var restored = profiles.Read().Data;
                Check(restored.CycleKey == 0x77 && restored.Get("Gaming").Actions[0] == ownAction, "profile action and remap persistence");
                Check(!QuickAction.IsSafeTarget("Website", "file:///C:/Windows") &&
                    !QuickAction.IsSafeTarget("Website", "https://name:password@example.com") &&
                    !QuickAction.IsSafeTarget("File", @"C:\Users\Public\run.cmd") &&
                    !QuickAction.IsSafeTarget("Folder", @"\\host\share") &&
                    QuickAction.IsSafeTarget("App", @"C:\Windows\notepad.exe"), "trusted action types only");
                File.WriteAllText(Path.Combine(root, "profiles.json"), "[]");
                Check(profiles.Read().Message is not null && profiles.Read().Data.IsValid(), "corrupt profiles fall back safely");
                var work = new System.Drawing.Rectangle(-1920, 40, 1920, 1040);
                var sidebar = WindowsNative.SidebarBounds(work, 144);
                Check(work.Contains(sidebar) && sidebar.Width == 570 && sidebar.Right == -21 &&
                    sidebar.Height == 915, "right sidebar respects working area, negative coordinates and monitor scaling");
                var tiny = new System.Drawing.Rectangle(0, 0, 480, 300);
                Check(tiny.Contains(WindowsNative.SidebarBounds(tiny, 192)), "sidebar fits small work area");
                var dragged = new System.Drawing.Point(-1715, 92);
                var position = WindowsNative.CaptureSidebarPosition("interface:remote", work, 144, dragged);
                var restoredPosition = WindowsNative.SidebarBounds(work, 144, position);
                Check(restoredPosition.Location == dragged && position.IsValid() &&
                    tiny.Contains(WindowsNative.SidebarBounds(tiny, 192, position)),
                    "drag restores physical coordinates on the original screen and fits changed DPI/work area");
                var outside = WindowsNative.CaptureSidebarPosition("interface:remote", work, 144,
                    new System.Drawing.Point(work.Left - 22, work.Bottom + 100));
                Check(outside.X == 0 && outside.Y == 1 && work.Contains(WindowsNative.SidebarBounds(work, 144, outside)),
                    "drag beyond the working area is clamped");
                var files = new LayoutFiles(root);
                Check(LayoutDocument.Preset("Sidekick columns").IsValid(), "legacy two-column preferences still load");
                var wizard = new LayoutSettings(files, LayoutDocument.Preset("Right sidebar"), [], true,
                    ThemeDocument.FirstRun.Selected, [], _ => {});
                Check(wizard.SelectedTheme == "Cyberpunk", "fresh setup asks for a theme and selects Cyberpunk");
                wizard.Close();
                var returning = new LayoutSettings(files, LayoutDocument.Preset("Right sidebar"), [], true,
                    "OLED Black", [], _ => {});
                Check(returning.SelectedTheme == "OLED Black", "resumed setup preserves saved theme selection");
                returning.Close();
                Check(files.Startup().IsFirstRun, "fresh layout prompts setup");
                var layout = LayoutDocument.Preset("Utility only") with { Profile = "Gaming", Monitor = "interface:remote" };
                File.WriteAllText(files.PathName, """
                    {"version":1,"template":"Right sidebar","profile":"Everyday","monitor":null,"first":"Companion","second":"Clock and timer","third":"System overview","split":0.4,"scale":1}
                    """);
                Check(files.Read().Layout is { AlwaysOnTop: false, Position: null }, "older layouts default to unpinned and auto-positioned");
                files.Save(layout with { AlwaysOnTop = true, Position = position });
                Check(files.Startup().Layout is { AlwaysOnTop: true } remembered && remembered.Position == position,
                    "always-on-top and placement survive restart");
                files.Save(layout);
                Check(files.Startup() is var loaded && loaded.Layout == layout && !loaded.IsFirstRun, "layout roundtrip");
                File.WriteAllText(files.PathName, "{ invalid");
                Check(files.Read().Warning is not null && files.Startup().Layout == layout, "invalid layout recovers last good");
                Check(!(layout with { Third = layout.First }).IsValid() && !(layout with { Scale = double.NaN }).IsValid(),
                    "duplicate slots and invalid proportions rejected");
                WindowsNative.Display primary = new("interface:primary", "Primary", null, true);
                WindowsNative.Display remote = new("interface:remote", "Remote", null);
                Check(WindowsNative.ResolveDisplay([remote, primary], layout.Monitor) == remote
                    && WindowsNative.ResolveDisplay([primary], layout.Monitor) == primary
                    && WindowsNative.ResolveDisplay([primary, remote], layout.Monitor) == remote &&
                    WindowsNative.ResolveDisplay([remote, primary], primary.Id, position) == remote &&
                    WindowsNative.ResolveDisplay([primary], primary.Id, position) == primary &&
                    WindowsNative.ResolveDisplay([primary, remote], primary.Id, position) == remote &&
                    !(layout with { Position = position with { Y = -1 } }).IsValid(),
                    "dragged monitor takes priority, reconnect restores it and invalid positions are rejected");
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            }

            var dashboard = new Dashboard(smoke: true);
            app.MainWindow = dashboard;
            Exception? failure = null;
            dashboard.Loaded += (_, _) => dashboard.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                new Action(async () =>
                {
                    try
                    {
                        Check(dashboard.IsVisible && dashboard.WindowStyle == WindowStyle.None && !dashboard.Topmost,
                            "dashboard startup");
                        Check(dashboard.TelemetryRendered, "system widget rendered");
                        Check(dashboard.ProfilesRendered, "profile picker and quick actions rendered");
                        dashboard.VerifySidebar();
                        dashboard.VerifyBuildInfo();
                        Check(dashboard.LocalTimeRendered, "clock, calendar and timer render");
                        var hiddenWidget = new TelemetryWidget();
                        SystemSample? hiddenSample = null;
                        await hiddenWidget.RefreshAsync(false, reading => hiddenSample = reading);
                        Check(hiddenSample is null, "hidden sampler sleeps without consumers");
                        await hiddenWidget.RefreshAsync(true, reading => hiddenSample = reading);
                        hiddenWidget.Close();
                        Check(hiddenSample is { Ram: <= 100, Processes.Length: 0 },
                            "companion keeps hidden sampler alive without process scans");
                        dashboard.CaptureThemeSmoke(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report))!, "theme-previews"));
                        await MediaAudioTests.Run();
                        await dashboard.SmokeMinionAsync();
                        CharacterPromptPane.Smoke();
                        var studio = new MinionStudio(null);
                        var studioDraft = studio.SmokeDraft();
                        studio.Close();
                        Check(studioDraft.Idle.File == "idle.png" && studioDraft.Behavior.Routine == "idle" &&
                            studioDraft.Behavior.Click.Text == "Studio example reply.", "Companion Studio UI draft");
                        var studioFile = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".tomo");
                        try
                        {
                            studioDraft.Export(studioFile);
                            var roundtrip = MinionPackage.Load(studioFile, false);
                            Check(roundtrip.Behavior == studioDraft.Behavior && roundtrip.Variants.Length == 1, "Studio portable behavior round trip");
                        }
                        finally { File.Delete(studioFile); }
                        dashboard.VerifySpeechOverlay();
                        dashboard.VerifyCompanionClick();
                        dashboard.Toggle();
                        Check(!dashboard.IsVisible, "dashboard hidden");
                        dashboard.Toggle();
                        Check(dashboard.IsVisible, "dashboard shown again");
                    }
                    catch (Exception ex) { failure = ex; }
                    finally { app.Shutdown(failure is null ? 0 : 1); }
                }));
            dashboard.Show();
            int exit = app.Run();
            if (failure is not null) throw failure;
            Check(exit == 0, "dispatcher shutdown");
            File.WriteAllText(report, "PASS: WPF startup, dashboard lifecycle, PNG import, Companion Studio and character prompts, package round-trip and hot reload, seeded routines, live click reports and companion reactions, CPU/RAM, clock/calendar, time zones, countdown, and layout storage/recovery, profile and theme validation, native/synthetic telemetry, sustained resource reactions, media endpoint changes, and build identity." + Environment.NewLine);
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(report, ex.ToString());
            return 1;
        }
    }
}

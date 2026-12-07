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
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        var dashboard = new Dashboard();
        app.MainWindow = dashboard;
        using var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Show / hide dashboard", null, (_, _) => dashboard.Toggle());
        dashboard.AddProfileTrayMenu(menu);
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
            using var png = Pose.StockPng();
            var pose = Pose.Load(png);
            Check(pose.IsFrozen && pose.PixelWidth == 14 && pose.PixelHeight == 10, "stock PNG decode");
            var bad = png.ToArray();
            bad[16] = 127;
            try { Pose.Load(new MemoryStream(bad)); throw new InvalidOperationException("oversized PNG accepted"); }
            catch (InvalidDataException) { }
            var reaction = new Reaction();
            var t = DateTimeOffset.UnixEpoch;
            Check(!reaction.Active(t), "initial idle");
            reaction.Trigger(t);
            Check(reaction.Active(t.AddSeconds(2)) && !reaction.Active(t.AddSeconds(3)), "reaction expiry");
            Check(WindowsNative.CpuPercent((100, 200), (125, 300)) == 75
                && WindowsNative.CpuPercent((100, 200), (90, 300)) is null, "CPU math");
            Check(WindowsNative.Cpu() is not null && WindowsNative.Memory() is <= 100, "native CPU/RAM");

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
                var files = new LayoutFiles(root);
                Check(files.Startup().IsFirstRun, "fresh layout prompts setup");
                var layout = LayoutDocument.Preset("Utility only") with { Profile = "Gaming", Monitor = "interface:remote" };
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
                    && WindowsNative.ResolveDisplay([primary, remote], layout.Monitor) == remote, "monitor identity and reconnect fallback");
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            }

            var dashboard = new Dashboard(smoke: true);
            app.MainWindow = dashboard;
            Exception? failure = null;
            dashboard.Loaded += (_, _) => dashboard.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                new Action(() =>
                {
                    try
                    {
                        Check(dashboard.IsVisible && dashboard.WindowStyle == WindowStyle.None && !dashboard.Topmost,
                            "dashboard startup");
                        Check(dashboard.ProfilesRendered, "profile picker and quick actions rendered");
                        Check(dashboard.LayoutRendered, "preset layout rendered");
                        Check(dashboard.LocalTimeRendered, "clock, calendar and timer render");
                        dashboard.Trigger();
                        Check(dashboard.ReactionRendered, "synthetic event rendered");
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
            File.WriteAllText(report, "PASS: WPF startup, dashboard lifecycle, PNG import, companion reaction, CPU/RAM, clock/calendar, time zones, countdown, and layout storage/recovery, and profile validation." + Environment.NewLine);
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(report, ex.ToString());
            return 1;
        }
    }
}

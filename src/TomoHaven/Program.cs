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
            File.WriteAllText(report, "PASS: WPF startup, dashboard lifecycle, PNG import, companion reaction, CPU/RAM." + Environment.NewLine);
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(report, ex.ToString());
            return 1;
        }
    }
}

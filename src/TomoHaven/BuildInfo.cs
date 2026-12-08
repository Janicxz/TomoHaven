using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace TomoHaven;

internal sealed record BuildInfo(string Version, string BuildId, string Channel, string Commit)
{
    internal static BuildInfo Current { get; } = Read();

    private static BuildInfo Read()
    {
        var attributes = typeof(BuildInfo).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().ToArray();
        string Get(string name, string fallback) =>
            attributes.FirstOrDefault(x => x.Key == "TomoHaven" + name)?.Value is { Length: > 0 } value ? value : fallback;
        return new(Get("Version", "Unknown"), Get("BuildId", "Local"), Get("Channel", "Local"), Get("Commit", "Unknown"));
    }

    internal string CopyText => $"TomoHaven {Version}\nChannel: {Channel}\nBuild: {BuildId}\nSource commit: {Commit}";

    internal void VerifyExpected()
    {
        foreach (var (key, actual) in new[] { ("VERSION", Version), ("BUILD_ID", BuildId), ("CHANNEL", Channel),
            ("COMMIT", Commit) })
        {
            if (string.IsNullOrWhiteSpace(actual))
                throw new InvalidOperationException($"Build metadata {key} is missing.");
            var expected = Environment.GetEnvironmentVariable($"TOMOHAVEN_EXPECTED_{key}");
            if (expected is not null && !string.Equals(actual, expected, StringComparison.Ordinal))
                throw new InvalidOperationException($"Build metadata {key} was '{actual}', expected '{expected}'.");
        }
    }
}

internal sealed class InfoWindow : Window
{
    private readonly TextBox version;
    private readonly TextBox channel;
    private readonly TextBox build;
    private readonly TextBox commit;

    internal InfoWindow(BuildInfo info)
    {
        Title = "TomoHaven Info";
        Width = 480;
        SizeToContent = SizeToContent.Height;
        MinWidth = 300;
        MaxHeight = SystemParameters.WorkArea.Height;
        var panel = new StackPanel { Margin = new Thickness(18) };
        version = Field("Version", info.Version);
        channel = Field("Channel", info.Channel);
        build = Field("Build", info.BuildId);
        commit = Field("Source commit", info.Commit);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        var copy = new Button { Content = "_Copy build details", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 8, 0) };
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(info.CopyText); status.Text = "Build details copied."; }
            catch (ExternalException) { status.Text = "Could not access the clipboard. Select and copy the values above."; }
        };
        var close = new Button { Content = "_Close", IsCancel = true, Padding = new Thickness(10, 4, 10, 4) };
        actions.Children.Add(copy);
        actions.Children.Add(close);
        panel.Children.Add(actions);
        panel.Children.Add(status);
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        TextBox Field(string label, string value)
        {
            var box = new TextBox { Text = value, IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 6), Padding = new Thickness(6, 3, 6, 3) };
            AutomationProperties.SetName(box, label);
            panel.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold });
            panel.Children.Add(box);
            return box;
        }
    }

    internal bool Displays(BuildInfo info) => version.Text == info.Version && channel.Text == info.Channel &&
        build.Text == info.BuildId && commit.Text == info.Commit && commit.IsReadOnly;
}

internal sealed partial class Dashboard
{
    private InfoWindow? buildInfoWindow;

    internal void ShowBuildInfo()
    {
        if (buildInfoWindow is { } existing) { existing.Activate(); return; }
        var owner = SettingsOwner;
        var dialog = new InfoWindow(BuildInfo.Current);
        if (owner.IsVisible)
        {
            dialog.Owner = owner;
            dialog.ShowInTaskbar = false;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen; // Tray action works while the sidebar is hidden.
        StyleDialog(dialog);
        buildInfoWindow = dialog;
        try { dialog.ShowDialog(); }
        finally { buildInfoWindow = null; }
    }

    internal void VerifyBuildInfo()
    {
        if (!smoke) return;
        var info = BuildInfo.Current;
        var synthetic = new BuildInfo("1.2.3", "123", "Preview", new string('a', 40));
        var dialog = new InfoWindow(synthetic) { Owner = this, ShowActivated = false };
        try
        {
            StyleDialog(dialog);
            dialog.Show();
            dialog.UpdateLayout();
            if (!dialog.IsVisible || !dialog.Displays(synthetic) ||
                !synthetic.CopyText.EndsWith(synthetic.Commit, StringComparison.Ordinal) ||
                !info.CopyText.EndsWith(info.Commit, StringComparison.Ordinal))
                throw new InvalidOperationException("The Info dialog did not render complete build metadata.");
        }
        finally { dialog.Close(); }
    }
}

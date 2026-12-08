using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TomoHaven;

internal sealed partial class Dashboard
{
    private SystemSample? lastCompanionSample;
    private TimeSpan? lastCompanionSampleAt;
    private void ClearCompanionSample() => lastCompanionSampleAt = null;
    private readonly ResourceRules resourceRules = new();
    private LoadPreferences resourcePreferences = LoadPreferences.Defaults();
    private readonly TextBlock resourceStatus = new() { TextWrapping = TextWrapping.Wrap, MaxWidth = 250 };
    private string ResourcePath => Path.Combine(layoutFiles.Folder, "resource-reactions.json");

    private void InitResourceControls(StackPanel panel)
    {
        if (!smoke) resourcePreferences = ReadResourcePreferences();
        AddButton(panel, "Resource _reactions…", ConfigureResourceReactions);
        panel.Children.Add(resourceStatus);
    }

    private bool NeedsResourceSamples()
    {
        bool needs = runtimeReady && resourcePreferences.Rules.Any(r => r.Enabled) && !pausedMinion &&
            IsVisible && WindowState != WindowState.Minimized && poseStage.IsVisible &&
            (minionOptions.Visual || !muteMinion);
        if (!needs) resourceRules.Suspend();
        return needs;
    }

    private void ConsumeResourceSample(SystemSample reading)
    {
        var now = minionClock.Elapsed;
        lastCompanionSample = reading;
        lastCompanionSampleAt = now;
        if (!NeedsResourceSamples()) return;
        var local = MinionLocalTime();
        var context = CurrentMinionContext();
        minionRuntime.Tick(now, local, context);
        var events = resourceRules.Sample(reading, resourcePreferences, layout.Profile, now);
        foreach (var alert in events)
        {
            string label = LoadRule.Label(alert.Kind);
            if (alert.Adapter is not null) label += " · " + alert.Adapter;
            string units = alert.Kind == ResourceKind.Vram ? " MiB" : "%";
            resourceStatus.Text = $"Last sustained load: {label} ({alert.Value:0.#}{units})";
            minionRuntime.OfferResource(alert, now, local, context);
        }
        if (events.Length != 0) PaintMinionFrame(minionRuntime.Tick(now, local, context));
    }

    private LoadPreferences ReadResourcePreferences()
    {
        try
        {
            using var stream = File.OpenRead(ResourcePath);
            if (stream.Length is > 0 and <= 8192 &&
                JsonSerializer.Deserialize<LoadPreferences>(stream) is { } prefs && prefs.Valid()) return prefs;
        }
        catch (FileNotFoundException) { return LoadPreferences.Defaults(); }
        catch (DirectoryNotFoundException) { return LoadPreferences.Defaults(); }
        catch (Exception ex) when (MinionPackage.IsInputError(ex)) { }
        resourceStatus.Text = "Couldn't read resource preferences. Resource reactions are off until you save them.";
        return LoadPreferences.AllDisabled();
    }

    private void ConfigureResourceReactions()
    {
        if (smoke || !IsVisible) return;
        var dlg = new ResourceSettings(resourcePreferences, minion, companion.Source as BitmapSource) { Owner = SettingsOwner };
        StyleDialog(dlg);
        if (dlg.ShowDialog() != true || dlg.Saved is not { } next) return;
        string? temp = null;
        try
        {
            Directory.CreateDirectory(layoutFiles.Folder);
            temp = Path.Combine(layoutFiles.Folder, Guid.NewGuid().ToString("N") + ".tmp");
            File.WriteAllText(temp, JsonSerializer.Serialize(next));
            File.Move(temp, ResourcePath, overwrite: true);
            resourcePreferences = next;
            resourceRules.Reset();
            resourceStatus.Text = "";
            Refresh();
        }
        catch (Exception ex) when (MinionPackage.IsInputError(ex)) { resourceStatus.Text = "Couldn't save resource reactions."; }
        finally
        {
            if (temp is not null)
                try { File.Delete(temp); }
                catch (Exception ex) when (MinionPackage.IsInputError(ex)) { }
        }
    }
}

internal sealed class ResourceSettings : Window
{
    private sealed record Entry(ResourceKind Kind, CheckBox Enabled, TextBox Threshold, TextBox Seconds, ComboBox Pose, TextBox Dialogue);
    private readonly Entry[] entries;
    internal LoadPreferences? Saved { get; private set; }

    internal ResourceSettings(LoadPreferences preferences, MinionPackage? package, BitmapSource? current)
    {
        Title = "Resource reactions";
        Width = 535;
        Height = 635;
        MinWidth = 420;
        MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var start = new DockPanel { Margin = new Thickness(18) };
        var description = new TextBlock
        {
            Text = "React only after sustained load. A resource must dip below 90% of its threshold to rearm. " +
                "Each resource and adapter has a 60-second cooldown. Dedicated VRAM uses MiB, not a percent of capacity.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 9)
        };
        DockPanel.SetDock(description, Dock.Top);
        start.Children.Add(description);
        var footer = new StackPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        start.Children.Add(footer);
        var quietGpu = new CheckBox { Content = "Suppress GPU and VRAM reactions in Gaming profile",
            IsChecked = preferences.QuietGpuInGaming, Margin = new Thickness(0, 7, 0, 8) };
        footer.Children.Add(quietGpu);
        var warning = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 5) };
        AutomationProperties.SetLiveSetting(warning, AutomationLiveSetting.Polite);
        footer.Children.Add(warning);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var save = new Button { Content = "_Save", IsDefault = true, MinWidth = 80, Margin = new Thickness(4) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 80, Margin = new Thickness(4) };
        buttons.Children.Add(save);
        buttons.Children.Add(cancel);
        footer.Children.Add(buttons);
        var tabs = new TabControl();
        start.Children.Add(tabs);
        entries = preferences.Rules.OrderBy(r => r.Kind).Select(r =>
        {
            var label = LoadRule.Label(r.Kind);
            var view = new StackPanel { Margin = new Thickness(10) };
            var toggle = new CheckBox { Content = "Enable " + label + " reactions", IsChecked = r.Enabled };
            var high = new TextBox { Text = r.Threshold.ToString(CultureInfo.InvariantCulture), MaxLength = 6 };
            var hold = new TextBox { Text = r.Seconds.ToString(CultureInfo.InvariantCulture), MaxLength = 3 };
            string units = r.Kind == ResourceKind.Vram ? "MiB used" : "%";
            string[] choices = (package?.Variants.Select(v => v.State) ?? Array.Empty<string>())
                .Concat(["warning", "idle", r.Pose]).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            var pose = new ComboBox { ItemsSource = choices, SelectedItem = r.Pose };
            var line = new TextBox { Text = r.Text, MaxLength = 120 };
            var portrait = new Image { Width = 128, Height = 92, Stretch = Stretch.Uniform };
            var previewText = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) };
            view.Children.Add(toggle);
            Field($"High _threshold ({units})", high);
            Field("Minimum _duration (seconds)", hold);
            Field("Reaction _pose", pose);
            Field("Optional _dialogue", line);
            view.Children.Add(new TextBlock { Text = "Preview (ignores mute and quiet hours)", Margin = new Thickness(0, 10, 0, 3) });
            view.Children.Add(portrait);
            view.Children.Add(previewText);
            pose.SelectionChanged += (_, _) => Draw();
            line.TextChanged += (_, _) => Draw();
            Draw();
            var tab = new TabItem { Header = label, Content = new ScrollViewer
            { Content = view, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
            tabs.Items.Add(tab);
            return new Entry(r.Kind, toggle, high, hold, pose, line);

            void Field(string name, Control target)
            {
                view.Children.Add(new Label { Content = name, Target = target, Padding = new Thickness(0, 5, 0, 2) });
                view.Children.Add(target);
            }
            void Draw()
            {
                string state = pose.SelectedItem as string ?? "idle";
                var match = package?.Variants.FirstOrDefault(v => v.State == state);
                portrait.Source = match?.Image ?? package?.Idle.Image ?? current;
                previewText.Text = (match is null && state != "idle" ? "No matching pose; using idle.\n" : "") + line.Text;
            }
        }).ToArray();
        Content = start;
        save.Click += (_, _) => Save();

        void Save()
        {
            var items = new LoadRule[entries.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                var e = entries[i];
                if (!int.TryParse(e.Threshold.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int high) ||
                    !int.TryParse(e.Seconds.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int hold) ||
                    !(items[i] = new(e.Kind, e.Enabled.IsChecked == true, high, hold,
                        e.Pose.SelectedItem as string ?? "idle", e.Dialogue.Text.Trim())).IsValid())
                {
                    tabs.SelectedIndex = i;
                    warning.Text = $"Use a threshold from 1 to {LoadRule.Max(e.Kind)} and a duration from 4 to 300 seconds.";
                    return;
                }
            }
            Saved = new(1, quietGpu.IsChecked == true, items);
            DialogResult = true;
        }
    }
}

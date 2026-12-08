using System.Collections.Generic;
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace TomoHaven;

internal sealed class LayoutSettings : Window
{
    private readonly ComboBox templates = new();
    private readonly ComboBox profiles = new();
    private readonly ComboBox displays = new();
    private readonly ComboBox[] slots = [new(), new(), new()];
    private readonly ComboBox theme = new();
    private readonly Action<string>? saveTheme;
    private readonly Slider scale = new() { Minimum = 0.75, Maximum = 1.5, TickFrequency = 0.05, IsSnapToTickEnabled = true, SmallChange = 0.05 };
    private readonly TextBlock warning = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6) };
    private readonly LayoutFiles files;
    private readonly LayoutDocument original;
    private bool filling;

    internal string? SelectedTheme => theme.SelectedItem as string;
    internal LayoutDocument? Saved { get; private set; }

    internal LayoutSettings(LayoutFiles files, LayoutDocument layout, WindowsNative.Display[] monitors, bool firstRun, string selectedTheme, IEnumerable<string> customThemes, Action<string>? saveTheme)
    {
        this.files = files;
        original = layout;
        this.saveTheme = saveTheme;
        Title = firstRun ? "Set up TomoHaven" : "Dashboard layout";
        Width = 480;
        Height = 670;
        MinHeight = 350;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock
        {
            Text = firstRun ? "Pick a theme, display, starter profile and sidebar layout. No account needed. Choose Utility only if you prefer no companion."
                : "Each widget can appear in one slot. Changes take effect when saved.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
        });
        if (firstRun)
        {
            theme.ItemsSource = ThemeDocument.BuiltIns.Concat(customThemes).ToArray();
            theme.SelectedItem = ((string[])theme.ItemsSource).FirstOrDefault(name =>
                name.Equals(selectedTheme, StringComparison.OrdinalIgnoreCase)) ?? "Cyberpunk";
            Setup(panel, "_Theme", theme);
        }
        Setup(panel, "_Monitor", displays);
        Setup(panel, "_Starter profile", profiles);
        Setup(panel, "_Template", templates);
        for (int i = 0; i < slots.Length; i++)
        {
            slots[i].ItemsSource = LayoutDocument.Widgets;
            Setup(panel, $"Slot _{i + 1}", slots[i]);
        }
        Setup(panel, "_Widget scale (75–150%)", scale);

        displays.DisplayMemberPath = nameof(WindowsNative.Display.Label);
        displays.SelectedValuePath = nameof(WindowsNative.Display.Id);
        var rows = monitors.Prepend(new WindowsNative.Display(null, "Primary display (automatic)", null));
        string? savedDisplay = layout.Position?.DisplayId ?? layout.Monitor;
        if (savedDisplay is not null && monitors.All(x => x.Id != savedDisplay))
            rows = rows.Append(new WindowsNative.Display(savedDisplay, "Saved display (currently disconnected)", null));
        displays.ItemsSource = rows.ToArray();
        templates.ItemsSource = LayoutDocument.Templates;
        profiles.ItemsSource = LayoutDocument.Profiles;
        templates.SelectionChanged += (_, _) =>
        {
            if (!filling && templates.SelectedItem is string name) FillSlots(LayoutDocument.Preset(name));
        };
        AutomationProperties.SetLiveSetting(warning, AutomationLiveSetting.Polite);
        panel.Children.Add(warning);

        var actions = new WrapPanel();
        panel.Children.Add(actions);
        AddButton(actions, firstRun ? "_Finish setup" : "_Save", () => Save(ReadForm()), isDefault: true);
        if (firstRun) AddButton(actions, "Use _defaults", () => Save(LayoutDocument.Preset("Right sidebar")));
        else AddButton(actions, "_Reset template", () => Fill(LayoutDocument.Preset("Right sidebar")));
        AddButton(actions, "_Cancel", () => DialogResult = false, isCancel: true);
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Fill(layout);
    }

    private static void Setup(Panel panel, string title, Control control)
    {
        panel.Children.Add(new Label { Content = title, Target = control });
        AutomationProperties.SetName(control, title.Replace("_", ""));
        panel.Children.Add(control);
    }

    private static void AddButton(Panel panel, string title, Action run, bool isDefault = false, bool isCancel = false)
    {
        var button = new Button { Content = title, IsDefault = isDefault, IsCancel = isCancel,
            Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 5, 6, 0) };
        if (!isCancel) button.Click += (_, _) => run();
        panel.Children.Add(button);
    }

    private void Fill(LayoutDocument value)
    {
        filling = true;
        try
        {
            profiles.SelectedItem = value.Profile;
            templates.SelectedItem = value.Template == "Sidekick columns" ? "Right sidebar" : value.Template;
            string? specifiedDisplay = value.Position?.DisplayId ?? value.Monitor;
            var choice = ((WindowsNative.Display[])displays.ItemsSource).FirstOrDefault(d => d.Id == specifiedDisplay);
            displays.SelectedItem = choice ?? ((WindowsNative.Display[])displays.ItemsSource)[0];
            FillSlots(value);
            scale.Value = value.Scale;
        }
        finally { filling = false; }
    }

    private void FillSlots(LayoutDocument value)
    {
        slots[0].SelectedItem = value.First;
        slots[1].SelectedItem = value.Second;
        slots[2].SelectedItem = value.Third;
    }

    private LayoutDocument ReadForm()
    {
        string? selectedDisplay = (displays.SelectedItem as WindowsNative.Display)?.Id;
        bool displayChanged = selectedDisplay != (original.Position?.DisplayId ?? original.Monitor);
        return original with
        {
            Template = (string)templates.SelectedItem, Profile = (string)profiles.SelectedItem,
            Monitor = displayChanged ? selectedDisplay : original.Monitor,
            Position = displayChanged ? null : original.Position,
            First = (string)slots[0].SelectedItem, Second = (string)slots[1].SelectedItem, Third = (string)slots[2].SelectedItem,
            Scale = scale.Value
        };
    }

    private void Save(LayoutDocument value)
    {
        if (!value.IsValid())
        {
            warning.Text = "Choose at least one widget and use each widget only once.";
            return;
        }
        try
        {
            if (theme.SelectedItem is string name) saveTheme?.Invoke(name);
            files.Save(value);
            Saved = value;
            DialogResult = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { warning.Text = "Could not save your settings. Check the settings folder and try again."; }
    }
}

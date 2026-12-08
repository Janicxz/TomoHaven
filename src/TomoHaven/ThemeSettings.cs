using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace TomoHaven;

internal sealed class ThemeSettings : Window
{
    private readonly ThemeDocument original;
    private readonly string profile;
    private readonly Action<ThemePalette?> paintDashboard;
    private readonly ComboBox preset = new();
    private readonly ComboBox font = new();
    private readonly TextBox[] colors = Enumerable.Range(0, 5).Select(_ => new TextBox { MaxLength = 7 }).ToArray();
    private readonly TextBox size = new() { MaxLength = 2 };
    private readonly TextBox name = new() { MaxLength = 36 };
    private readonly CheckBox overrideProfile = new();
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6) };
    private readonly Border sample = new() { BorderThickness = new Thickness(1), Padding = new Thickness(12) };
    private readonly TextBlock sampleTitle = new() { Text = "TomoHaven · Theme preview", FontWeight = FontWeights.SemiBold };
    private bool filling;

    internal ThemeDocument? Saved { get; private set; }

    internal ThemeSettings(ThemeDocument original, string profile, Action<ThemePalette?> paintDashboard)
    {
        this.original = original;
        this.profile = profile;
        this.paintDashboard = paintDashboard;
        Title = "Theme settings";
        Width = 560;
        Height = 680;
        MinWidth = 390;
        MinHeight = 450;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new DockPanel { Margin = new Thickness(18) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        RootButton("_Save", Save, true);
        RootButton("Cancel", () => DialogResult = false, false, true);
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        var edit = new StackPanel();
        root.Children.Add(new ScrollViewer { Content = edit, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;

        var sampleContents = new StackPanel();
        sampleContents.Children.Add(sampleTitle);
        sampleContents.Children.Add(new TextBlock { Text = "Text, border and surface colors, plus your base font and size.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        sample.Child = sampleContents;
        sample.SetResourceReference(Border.BackgroundProperty, ThemeVisual.SurfaceKey);
        sample.SetResourceReference(Border.BorderBrushProperty, ThemeVisual.BorderKey);
        sampleTitle.SetResourceReference(TextBlock.ForegroundProperty, ThemeVisual.AccentKey);
        edit.Children.Add(sample);

        preset.ItemsSource = ThemeDocument.BuiltIns.Concat(original.Customs.Select(x => x.Name)).ToArray();
        Field("Start from _preset", preset);
        string[] labels = ["Text", "Border", "Widget surface", "Dashboard background", "Accent"];
        for (int i = 0; i < colors.Length; i++)
        {
            Field(labels[i] + " color (#RRGGBB)", colors[i]);
            colors[i].TextChanged += (_, _) => RefreshPreview();
        }
        font.ItemsSource = ThemeVisual.FontsOnPc();
        font.SelectionChanged += (_, _) => RefreshPreview();
        Field("_Font family", font);
        size.TextChanged += (_, _) => RefreshPreview();
        Field("Base si_ze (11–22)", size);
        Field("Sa_ve custom theme as (blank to use preset)", name);
        overrideProfile.Content = $"Apply only to {profile}";
        overrideProfile.IsChecked = original.Overrides.ContainsKey(profile);
        overrideProfile.Margin = new Thickness(0, 8, 0, 5);
        edit.Children.Add(overrideProfile);
        var restore = new Button { Content = "Clear _profile override", Margin = new Thickness(0, 4, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = overrideProfile.IsChecked == true };
        restore.Click += (_, _) =>
        {
            overrideProfile.IsChecked = false;
            preset.SelectedItem = original.Selected;
            Fill();
        };
        overrideProfile.Checked += (_, _) => restore.IsEnabled = true;
        overrideProfile.Unchecked += (_, _) => restore.IsEnabled = false;
        edit.Children.Add(restore);
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
        edit.Children.Add(message);
        preset.SelectionChanged += (_, _) => Fill();
        preset.SelectedItem = ((string[])preset.ItemsSource).FirstOrDefault(x =>
            x.Equals(original.Choice(profile), StringComparison.OrdinalIgnoreCase)) ?? "System";

        void Field(string title, Control field)
        {
            edit.Children.Add(new Label { Content = title, Target = field, Padding = new Thickness(0, 5, 0, 2) });
            edit.Children.Add(field);
        }
        void RootButton(string label, Action click, bool isDefault, bool isCancel = false)
        {
            var button = new Button { Content = label, IsDefault = isDefault, IsCancel = isCancel,
                MinWidth = 80, Margin = new Thickness(4) };
            if (!isCancel) button.Click += (_, _) => click();
            buttons.Children.Add(button);
        }
    }

    private string Selected => preset.SelectedItem as string ?? "System";
    private ThemePalette Baseline => original.Get(Selected) ?? ThemePalette.Light;
    private void Fill()
    {
        var p = Baseline;
        filling = true;
        try
        {
            string[] values = [p.Text, p.Border, p.Surface, p.Background, p.Accent];
            for (int i = 0; i < colors.Length; i++) colors[i].Text = values[i];
            size.Text = p.Size.ToString(CultureInfo.InvariantCulture);
            font.SelectedItem = ThemeVisual.EffectiveFont(p.Font);
            name.Text = "";
        }
        finally { filling = false; }
        RefreshPreview();
    }

    private ThemePalette? Draft()
    {
        if (!int.TryParse(size.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int fontSize)) return null;
        return new(colors[0].Text.ToUpperInvariant(), colors[1].Text.ToUpperInvariant(), colors[2].Text.ToUpperInvariant(),
            colors[3].Text.ToUpperInvariant(), colors[4].Text.ToUpperInvariant(),
            font.SelectedItem as string ?? ThemeVisual.EffectiveFont(Baseline.Font), fontSize);
    }

    private bool Changed(ThemePalette p) => p != (Baseline with { Font = ThemeVisual.EffectiveFont(Baseline.Font) });

    internal void RefreshPreview()
    {
        if (filling) return;
        var p = Draft();
        bool valid = p is not null && p.IsValid();
        bool hc = SystemParameters.HighContrast;
        ThemePalette? effective = !hc && valid && (Selected != "System" || Changed(p!)) ? p : null;
        ThemeVisual.Apply(this, effective);
        paintDashboard(effective);
        message.Text = !valid ? "Use valid #RRGGBB colors and a base size from 11 to 22. Text needs 4.5:1 contrast; the border and accent need 3:1."
            : hc ? "Windows high contrast is active. The color preview is paused."
            : Selected == "System" && !Changed(p!) ? "System uses Windows colors and fonts. Editing these fields starts a custom theme."
            : "";
    }

    private void Save()
    {
        var p = Draft();
        if (p is null || !p.IsValid()) { RefreshPreview(); return; }
        string customName = name.Text.Trim();
        if (customName.Length == 0 && Changed(p))
        {
            message.Text = "Name your custom theme, or reselect the preset to discard color and font changes.";
            name.Focus();
            return;
        }
        var custom = customName.Length == 0 ? null : new NamedTheme(customName, p);
        var next = original.Set(profile, custom?.Name ?? Selected, overrideProfile.IsChecked == true, custom);
        if (!next.Valid())
        {
            message.Text = "Choose a name other than a built-in preset. You can save up to 16 custom themes.";
            name.Focus();
            return;
        }
        Saved = next;
        DialogResult = true;
    }
}

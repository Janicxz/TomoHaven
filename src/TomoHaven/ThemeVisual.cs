using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TomoHaven;

internal static class ThemeVisual
{
    internal const string BorderKey = "TomoHaven.Theme.Border";
    internal const string SurfaceKey = "TomoHaven.Theme.Surface";
    internal const string AccentKey = "TomoHaven.Theme.Accent";
    private static readonly Type[] StyledTypes =
        [typeof(Label), typeof(Button), typeof(CheckBox), typeof(Expander), typeof(TextBox), typeof(ComboBox), typeof(ListBox), typeof(TabControl)];
    private static string[]? fontNames;
    internal static string[] FontsOnPc() => fontNames ??= Fonts.SystemFontFamilies.Select(f => f.Source)
        .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase)
        .Order(StringComparer.OrdinalIgnoreCase).ToArray();

    internal static string EffectiveFont(string requested) =>
        FontsOnPc().FirstOrDefault(f => f.Equals(requested, StringComparison.OrdinalIgnoreCase)) ??
        SystemFonts.MessageFontFamily.Source;

    internal static void Apply(Window window, ThemePalette? palette)
    {
        foreach (Type t in StyledTypes) window.Resources.Remove(t);
        if (palette is null || SystemParameters.HighContrast)
        {
            window.SetResourceReference(Control.BackgroundProperty, SystemColors.WindowBrushKey);
            window.SetResourceReference(Control.ForegroundProperty, SystemColors.WindowTextBrushKey);
            window.SetResourceReference(Control.FontFamilyProperty, SystemFonts.MessageFontFamilyKey);
            window.SetResourceReference(Control.FontSizeProperty, SystemFonts.MessageFontSizeKey);
            window.Resources[BorderKey] = SystemColors.ActiveBorderBrush;
            window.Resources[SurfaceKey] = SystemColors.WindowBrush;
            window.Resources[AccentKey] = SystemColors.WindowTextBrush;
            return;
        }

        var text = Paint(palette.Text);
        var accent = Paint(palette.Accent);
        window.Background = Paint(palette.Background);
        window.Foreground = text;
        window.FontFamily = new FontFamily(EffectiveFont(palette.Font));
        window.FontSize = palette.Size;
        window.Resources[BorderKey] = Paint(palette.Border);
        window.Resources[SurfaceKey] = Paint(palette.Surface);
        window.Resources[AccentKey] = accent;

        var adorner = new FrameworkElementFactory(typeof(Rectangle));
        adorner.SetValue(Shape.StrokeProperty, accent);
        adorner.SetValue(Shape.StrokeThicknessProperty, 2.0);
        adorner.SetValue(Shape.StrokeDashArrayProperty, new DoubleCollection([2, 1]));
        adorner.SetValue(FrameworkElement.MarginProperty, new Thickness(-3));
        adorner.SetValue(UIElement.IsHitTestVisibleProperty, false);
        var focus = new Style(typeof(Control));
        focus.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(Control)) { VisualTree = adorner }));
        foreach (Type t in StyledTypes)
        {
            var style = new Style(t);
            style.Setters.Add(new Setter(Control.FocusVisualStyleProperty, focus));
            if (t == typeof(Label) || t == typeof(CheckBox) || t == typeof(Expander))
            {
                style.Setters.Add(new Setter(Control.ForegroundProperty, text));
                var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
                disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .65));
                style.Triggers.Add(disabled);
            }
            // Leave native input surfaces and their disabled/edit/selection states alone.
            window.Resources[t] = style;
        }
    }

    private static SolidColorBrush Paint(string hex)
    {
        ThemePalette.TryColor(hex, out var color);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

internal sealed partial class Dashboard
{
    private ThemeDocument themes = ThemeDocument.Default;
    private readonly TextBlock themeNotice = new() { TextWrapping = TextWrapping.Wrap };
    private ThemeSettings? activeThemeEditor;
    private ThemePalette? currentPalette;

    private void InitTheme(StackPanel panel, Panel actions)
    {
        if (!smoke) {
            var saved = new ThemeFiles(layoutFiles.Folder).Read();
            themes = saved.Document;
            themeNotice.Text = saved.Warning ?? "";
        }
        AddButton(actions, "_Theme settings", ShowThemeSettings);
        panel.Children.Add(themeNotice);
        SystemParameters.StaticPropertyChanged += ThemeSystemChanged;
        Closed += (_, _) => SystemParameters.StaticPropertyChanged -= ThemeSystemChanged;
    }

    private void ThemeSystemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SystemParameters.HighContrast) && !string.IsNullOrEmpty(e.PropertyName)) return;
        if (Dispatcher.HasShutdownStarted) return;
        _ = Dispatcher.BeginInvoke(new Action(() =>
        {
            if (activeThemeEditor is { } editor) editor.RefreshPreview();
            else ApplyProfileTheme();
        }));
    }

    private void ApplyProfileTheme()
    {
        if (activeThemeEditor is null)
        {
            currentPalette = themes.Resolve(layout.Profile, SystemParameters.HighContrast);
            ThemeVisual.Apply(this, currentPalette);
        }
    }

    private void ShowThemeSettings()
    {
        if (smoke || !IsVisible || activeThemeEditor is not null) return;
        var dialog = new ThemeSettings(themes, layout.Profile, palette => ThemeVisual.Apply(this, palette)) { Owner = this };
        activeThemeEditor = dialog;
        try
        {
            if (dialog.ShowDialog() != true || dialog.Saved is not { } next) return;
            try
            {
                new ThemeFiles(layoutFiles.Folder).Save(next);
                themes = next;
                themeNotice.Text = "";
            }
            catch (Exception ex) when (MinionPackage.IsInputError(ex))
            { themeNotice.Text = "Couldn't save the theme. The previous theme is still selected."; }
        }
        finally
        {
            activeThemeEditor = null;
            ApplyProfileTheme();
        }
    }

    private void StyleDialog(Window window) => ThemeVisual.Apply(window, currentPalette);
}

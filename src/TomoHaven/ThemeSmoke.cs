using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TomoHaven;

internal sealed partial class Dashboard
{
    internal static void TestThemeStore(string root)
    {
        static void Check(bool yes, string name)
        {
            if (!yes) throw new InvalidOperationException("Themes: " + name);
        }
        var files = new ThemeFiles(root);
        var original = files.Read().Document;
        Check(original.Valid() && original.Choice("Everyday") == "System" &&
            original.Resolve("Everyday", false) is null && ThemePalette.Light.IsValid() && ThemePalette.Cyber.IsValid(),
            "built-in presets and System default");
        Check(ThemeDocument.FirstRun.Choice("Everyday") == "Cyberpunk" &&
            ThemeDocument.BuiltIns.Where(name => name != "System").All(name => original.Get(name)?.IsValid() == true),
            "Cyberpunk onboarding and all built-in colors validate");

        var custom = new NamedTheme("Purple CRT", ThemePalette.Cyber with { Size = 15, Accent = "#DAAAFF" });
        var next = original.Set("Gaming", custom.Name, true, custom);
        Check(next.Valid() && next.Resolve("Gaming", false) == custom.Palette && next.Resolve("Everyday", false) is null &&
            next.Get("Cyberpunk") == ThemePalette.Cyber, "custom stays separate from preset; per-profile override");
        files.Save(next);
        var restored = files.Read().Document;
        Check(restored.Resolve("Gaming", false) == custom.Palette && restored.Resolve("Gaming", true) is null &&
            ThemeVisual.EffectiveFont("not-a-real-local-font-7eaa43") == SystemFonts.MessageFontFamily.Source,
            "restart, high contrast, and missing fonts");
        var reset = restored.Set("Gaming", "Soft light", false, null);
        Check(reset.Valid() && reset.Resolve("Gaming", false) == ThemePalette.Light && !reset.Overrides.ContainsKey("Gaming"),
            "restore built-in and clear override");
        File.WriteAllText(files.Location, """{"Version":1,"Selected":"NoSuchTheme","Customs":[],"Overrides":{}}""");
        Check(files.Read() is var bad && bad.Warning is not null && bad.Document.Choice("Everyday") == "System"
            && !(ThemePalette.Cyber with { Text = "#18121F" }).IsValid()
            && !(ThemePalette.Cyber with { Size = 90 }).IsValid()
            && !(ThemePalette.Cyber with { Border = "purple" }).IsValid(), "invalid preferences and poor contrast fall back");
    }

    internal void CaptureThemeSmoke(string output)
    {
        if (!smoke || SystemParameters.HighContrast) return;
        var sample = ThemeDocument.Default.Set("Everyday", "Cyberpunk", false, null);
        var editor = new ThemeSettings(sample, "Everyday", p => ThemeVisual.Apply(this, p, clearOuterBackground: true)) { Owner = this, ShowActivated = false };
        try
        {
            editor.Show();
            UpdateLayout();
            editor.UpdateLayout();
            if (Background is not SolidColorBrush body || body.Color.A != 0)
                throw new InvalidOperationException("Cyberpunk preview filled the transparent sidebar surround");
            if (widgetBorders[0].Background is not SolidColorBrush card ||
                !ThemePalette.TryColor(ThemePalette.Cyber.Surface, out var expected) || card.Color != expected)
                throw new InvalidOperationException("Cyberpunk card background was not applied");
            settingsCog.ApplyTemplate();
            if (settingsCog.Background is not SolidColorBrush button ||
                !ThemePalette.TryColor(ThemePalette.Cyber.Surface, out var surface) || button.Color != surface)
                throw new InvalidOperationException("Dashboard button did not inherit the Cyberpunk theme");
            if (!localTime.CalendarUsesSurface(surface))
                throw new InvalidOperationException("The selected day and Cyberpunk calendar did not render.");
            Directory.CreateDirectory(output);
            Capture(Content as FrameworkElement, Path.Combine(output, "cyberpunk-dashboard.png"));
            Capture(editor.Content as FrameworkElement, Path.Combine(output, "cyberpunk-editor.png"));
        }
        finally
        {
            editor.Close();
            ApplyProfileTheme();
        }
    }

    private static void Capture(FrameworkElement? visual, string path)
    {
        if (visual is not { ActualWidth: > 0, ActualHeight: > 0 })
            throw new InvalidOperationException("Theme preview is not rendered");
        int width = Math.Clamp((int)Math.Ceiling(visual.ActualWidth), 1, 1600);
        int height = Math.Clamp((int)Math.Ceiling(visual.ActualHeight), 1, 1000);
        var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var layered = new DrawingVisual();
        using (var draw = layered.RenderOpen())
        {
            var owner = Window.GetWindow(visual);
            draw.DrawRectangle(owner?.Background ?? SystemColors.WindowBrush, null, new Rect(0, 0, width, height));
            var content = new VisualBrush(visual) { AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, Stretch = Stretch.None };
            draw.DrawRectangle(content, null, new Rect(0, 0, width, height));
        }
        bmp.Render(layered);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using var dest = File.Create(path);
        png.Save(dest);
    }
}

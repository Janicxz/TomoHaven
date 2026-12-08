using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace TomoHaven;

internal sealed partial class Dashboard
{
    private void OpenMinionStudio()
    {
        if (smoke || !IsVisible) return;
        var dialog = new MinionStudio(minion) { Owner = this };
        StyleDialog(dialog);
        if (dialog.ShowDialog() != true || dialog.Applied is not { } package) return;
        ClearPackage();
        ApplyMinion(package, preserveSelection: false);
    }
}

internal sealed class MinionStudio : Window
{
    internal static readonly string ArtPrompt = "Create one full-body vertical 2:3 illustration of [character description]. "
        + "Transparent background, clear silhouette, all feet and hands inside the canvas. No text, scenery, borders, or cast shadows. "
        + "Use a neutral idle pose with consistent costume, proportions and colors. Export as PNG.";
    internal static readonly string ManifestPrompt = "Write JSON only for a TomoHaven Minion. Use version: 1, scale 0.25–1, anchorX and anchorY 0–1, "
        + "and poses as an array of objects with file, state, and integer weight 1–100. Use flat PNG filenames, include idle.png mapped to idle, "
        + "and use lowercase state IDs with letters, digits and hyphens, beginning with a letter. Optional behavior: routine auto, idle or night-owl; "
        + "click, hover and test each have pose (state ID) and text (plain text under 121 characters, or empty). "
        + "No executable code, expressions, external links, dependencies, frame timings, or nested paths.";
    private static readonly string[] Standard = ["idle", "happy", "curious", "sleep", "warning", "read", "gaming", "music", "mic-muted", "peek"];
    private readonly List<StudioPose> poses;
    private readonly ComboBox catalog = new() { DisplayMemberPath = "File", MinWidth = 160 };
    private readonly ComboBox addState = new() { ItemsSource = Standard, SelectedItem = "happy" };
    private readonly ComboBox routine = new() { ItemsSource = MinionBehavior.Routines };
    private readonly ComboBox[] replyPose = [new(), new(), new()];
    private readonly TextBox[] replyText = [new() { MaxLength = 120 }, new() { MaxLength = 120 }, new() { MaxLength = 120 }];
    private readonly Slider scale = new() { Minimum = .25, Maximum = 1, TickFrequency = .05, IsSnapToTickEnabled = true };
    private readonly Slider anchorX = new() { Minimum = 0, Maximum = 1, TickFrequency = .1, IsSnapToTickEnabled = true };
    private readonly Slider anchorY = new() { Minimum = 0, Maximum = 1, TickFrequency = .1, IsSnapToTickEnabled = true };
    private readonly Image portrait = new() { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock previewLine = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) };
    private bool busy, closed;
    internal MinionPackage? Applied { get; private set; }

    internal MinionStudio(MinionPackage? current)
    {
        poses = current?.StudioPoses().ToList() ?? [MinionPackage.StockStudioPose()];
        Title = "Minion Studio";
        Width = 620;
        Height = 680;
        MinWidth = 465;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        scale.Value = current?.Scale ?? 1;
        anchorX.Value = current?.AnchorX ?? .5;
        anchorY.Value = current?.AnchorY ?? 1;
        var behavior = current?.Behavior ?? MinionBehavior.Default;
        routine.SelectedItem = behavior.Routine;
        for (int i = 0; i < 3; i++)
        {
            var item = behavior.For(Kind(i));
            replyText[i].Text = item.Text;
            replyPose[i].ItemsSource = Standard.Append(item.Pose).Distinct().ToArray();
            replyPose[i].SelectedItem = item.Pose;
        }

        var root = new DockPanel { Margin = new Thickness(16) };
        var footer = new StackPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        footer.Children.Add(status);
        var buttons = new WrapPanel();
        Button(buttons, "_Use this Minion", () => Finish(false));
        Button(buttons, "_Export .minion…", () => Finish(true));
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 3, 5, 2) });
        footer.Children.Add(buttons);

        var preview = new StackPanel { Margin = new Thickness(0, 0, 0, 7) };
        var stage = new Grid { Width = 224, Height = 160, ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left };
        stage.SetResourceReference(Panel.BackgroundProperty, ThemeVisual.SurfaceKey);
        stage.Children.Add(portrait);
        preview.Children.Add(stage);
        preview.Children.Add(previewLine);
        DockPanel.SetDock(preview, Dock.Top);
        root.Children.Add(preview);

        var tabs = new TabControl();
        root.Children.Add(tabs);
        var art = Tab("1 · Artwork");
        var artActions = new WrapPanel();
        Button(artActions, "_Use stock idle", UseStock);
        Button(artActions, "Replace idle _PNG…", () => PickArt(true));
        art.Children.Add(artActions);
        Field(art, "State for _extra pose", addState);
        var additional = new WrapPanel();
        Button(additional, "_Add a PNG variant…", () => PickArt(false));
        Button(additional, "Remove selected extra _pose", RemoveArt);
        art.Children.Add(additional);
        Field(art, "Preview imported _pose", catalog);
        Field(art, "_Scale", scale);
        Field(art, "_Horizontal anchor (left to right)", anchorX);
        Field(art, "_Vertical anchor (top to bottom)", anchorY);

        var behaviorTab = Tab("2 · Behavior");
        Field(behaviorTab, "_Routine", routine);
        string[] labels = ["Click", "Hover", "Test event"];
        for (int i = 0; i < labels.Length; i++)
        {
            int captured = i;
            Field(behaviorTab, labels[i] + " pose", replyPose[i]);
            Field(behaviorTab, labels[i] + " text (optional)", replyText[i]);
            Button(behaviorTab, "Preview " + labels[i].ToLowerInvariant(), () => PreviewCue(captured));
        }

        var prompts = Tab("3 · Prompts");
        Prompt(prompts, "Artwork prompt", ArtPrompt);
        Prompt(prompts, "Manifest prompt", ManifestPrompt);
        prompts.Children.Add(new TextBlock { Text = "Optional: paste either prompt into a generator of your choice. Studio never contacts one.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 0) });
        catalog.SelectionChanged += (_, _) => RenderSelected();
        scale.ValueChanged += (_, _) => RenderSelected();
        anchorX.ValueChanged += (_, _) => RenderSelected();
        anchorY.ValueChanged += (_, _) => RenderSelected();
        Content = root;
        Closed += (_, _) => closed = true;
        RefreshCatalog("idle.png");
        StackPanel Tab(string title)
        {
            var panel = new StackPanel { Margin = new Thickness(8) };
            tabs.Items.Add(new TabItem { Header = title, Content = new ScrollViewer
            { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } });
            return panel;
        }
    }

    private static MinionCue Kind(int i) => i switch { 0 => MinionCue.Click, 1 => MinionCue.Hover, _ => MinionCue.Test };

    private static void Field(Panel panel, string title, Control field)
    {
        panel.Children.Add(new Label { Content = title, Target = field, Padding = new Thickness(0, 4, 0, 2) });
        panel.Children.Add(field);
    }

    private static void Button(Panel panel, string label, Action run)
    {
        var b = new Button { Content = label, Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(0, 3, 5, 2), HorizontalAlignment = HorizontalAlignment.Left };
        b.Click += (_, _) => run();
        panel.Children.Add(b);
    }

    private void Prompt(Panel panel, string title, string copy)
    {
        var read = new TextBox { Text = copy, IsReadOnly = true, TextWrapping = TextWrapping.Wrap };
        Field(panel, title, read);
        Button(panel, "Copy " + title.ToLowerInvariant(), () =>
        {
            try { Clipboard.SetText(copy); status.Text = "Prompt copied."; }
            catch (System.Runtime.InteropServices.ExternalException) { status.Text = "Couldn't access the clipboard. Select and copy the prompt instead."; }
        });
    }

    private void UseStock()
    {
        if (busy) return;
        poses.RemoveAll(p => p.File == "idle.png");
        poses.Insert(0, MinionPackage.StockStudioPose());
        RefreshCatalog("idle.png");
    }

    private async void PickArt(bool idle)
    {
        if (busy || (!idle && poses.Count >= 31)) return;
        var picker = new Microsoft.Win32.OpenFileDialog { Filter = "PNG images (*.png)|*.png", CheckFileExists = true };
        if (picker.ShowDialog(this) != true) return;
        string file = idle ? "idle.png" : Enumerable.Range(1, 32).Select(n => $"pose-{n}.png")
            .First(n => !poses.Any(p => p.File.Equals(n, StringComparison.OrdinalIgnoreCase)));
        string state = idle ? "idle" : addState.SelectedItem as string ?? "idle";
        busy = true;
        try
        {
            var incoming = await Task.Run(() => MinionPackage.ImportStudioPose(picker.FileName, file, state));
            if (closed) return;
            var other = poses.Where(p => p.File != file).ToArray();
            if (other.Sum(p => (long)p.Bytes.Length) + incoming.Bytes.Length > 31L * 1024 * 1024 ||
                other.Sum(p => (long)p.Image.PixelWidth * p.Image.PixelHeight) + (long)incoming.Image.PixelWidth * incoming.Image.PixelHeight > 16_000_000)
            {
                status.Text = "This artwork would exceed the combined package limit.";
                return;
            }
            poses.RemoveAll(p => p.File == file);
            poses.Add(incoming);
            RefreshCatalog(file);
            status.Text = idle ? "Idle artwork updated." : $"Added a {state} variant.";
        }
        catch (Exception ex) when (MinionPackage.IsInputError(ex))
        { if (!closed) status.Text = "Couldn't load the PNG. " + ex.Message; }
        finally { busy = false; }
    }

    private void RemoveArt()
    {
        if (busy || catalog.SelectedItem is not StudioPose { File: not "idle.png" } p) return;
        poses.Remove(p);
        RefreshCatalog("idle.png");
    }

    private void RefreshCatalog(string file)
    {
        catalog.ItemsSource = poses.OrderBy(p => p.File, StringComparer.Ordinal).ToArray();
        catalog.SelectedItem = poses.FirstOrDefault(p => p.File == file) ?? poses.First(p => p.File == "idle.png");
        foreach (var picker in replyPose)
        {
            string prev = picker.SelectedItem as string ?? "idle";
            picker.ItemsSource = Standard.Concat(poses.Select(p => p.State)).Append(prev).Distinct().ToArray();
            picker.SelectedItem = prev;
        }
        RenderSelected();
    }

    private MinionBehavior ReadBehavior()
    {
        MinionReply Read(int i) => new(replyPose[i].SelectedItem as string ?? "idle", replyText[i].Text.Trim());
        return new(routine.SelectedItem as string ?? "auto", Read(0), Read(1), Read(2));
    }

    private void RenderSelected() => Render(catalog.SelectedItem as StudioPose ?? poses.First(p => p.File == "idle.png"), "");

    private void PreviewCue(int i)
    {
        var authored = ReadBehavior();
        if (!authored.Valid()) { status.Text = "Use plain, single-line dialogue up to 120 characters."; return; }
        var rt = new MinionRuntime(new Random(5));
        rt.SetArt(poses.Select(p => new RuntimePose(p.File,p.State,p.Weight)), authored);
        var time = new TimeOnly(12, 0);
        var sample = new MinionContext("Everyday",false,false,false,false,false,false,true,true,true);
        rt.Offer(Kind(i), TimeSpan.Zero, time, sample);
        var frame = rt.Tick(TimeSpan.Zero, time, sample);
        Render(poses.FirstOrDefault(p => p.File == frame.File) ?? poses.First(p => p.File == "idle.png"),
            frame.Text ?? "Silent reaction");
    }

    private void Render(StudioPose artist, string line)
    {
        double fit = Math.Min(224d / artist.Image.PixelWidth, 160d / artist.Image.PixelHeight) * scale.Value;
        portrait.Source = artist.Image;
        portrait.Width = artist.Image.PixelWidth * fit;
        portrait.Height = artist.Image.PixelHeight * fit;
        portrait.Margin = new Thickness((224 - portrait.Width) * anchorX.Value, (160 - portrait.Height) * anchorY.Value, 0, 0);
        previewLine.Text = string.IsNullOrEmpty(line) ? $"{artist.File} · {artist.State}" : line;
    }

    internal MinionPackage SmokeDraft()
    {
        routine.SelectedItem = "idle";
        replyPose[0].SelectedItem = "idle";
        replyText[0].Text = "Studio example reply.";
        PreviewCue(0);
        if (previewLine.Text != "Studio example reply." || portrait.Source is null)
            throw new InvalidOperationException("Studio synthetic event preview failed");
        return BuildDraft();
    }

    private MinionPackage BuildDraft() => MinionPackage.FromStudio(poses.ToArray(), scale.Value, anchorX.Value, anchorY.Value, ReadBehavior());

    private async void Finish(bool export)
    {
        if (busy) return;
        string? path = null;
        if (export)
        {
            var picker = new Microsoft.Win32.SaveFileDialog { Filter = "Minion package (*.minion)|*.minion",
                AddExtension = true, DefaultExt = ".minion", FileName = "companion.minion", OverwritePrompt = true };
            if (picker.ShowDialog(this) != true) return;
            path = picker.FileName;
        }
        var images = poses.ToArray();
        double s = scale.Value, x = anchorX.Value, y = anchorY.Value;
        var chosen = ReadBehavior();
        busy = true;
        try
        {
            var built = await Task.Run(() =>
            {
                var package = MinionPackage.FromStudio(images, s, x, y, chosen);
                if (path is not null) package.Export(path);
                return package;
            });
            if (closed) return;
            if (export) status.Text = "Exported artwork and behavior. This PC's privacy settings were not included.";
            else { Applied = built; DialogResult = true; }
        }
        catch (Exception ex) when (MinionPackage.IsInputError(ex))
        { if (!closed) status.Text = "Couldn't build this Minion. " + ex.Message; }
        finally { busy = false; }
    }
}

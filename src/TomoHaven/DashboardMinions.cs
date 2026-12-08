using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace TomoHaven;

internal sealed partial class Dashboard
{
    private readonly TextBlock minionStatus = new() { TextWrapping = TextWrapping.Wrap, MaxWidth = 250 };
    private readonly ComboBox poseList = new() { MinWidth = 182, MaxWidth = 250, HorizontalAlignment = HorizontalAlignment.Left };
    private const double PoseStageWidth = 260;
    private const double PoseStageHeight = 208;
    private readonly Grid poseStage = new() { Width = PoseStageWidth, Height = PoseStageHeight, ClipToBounds = true };
    private readonly DispatcherTimer minionDebounce = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private FileSystemWatcher? minionWatcher;
    private MinionPackage? minion;
    private string? minionSource;
    private bool minionFolder, minionClosed, minionBusy, minionPending, muteMinion;
    private int minionRevision;

    private string MuteFile => Path.Combine(layoutFiles.Folder, "minion-text-muted");

    private void InitMinions(StackPanel pet, WrapPanel actions, StackPanel options)
    {
        poseStage.Children.Add(companion);
        var shell = new Border
        {
            Child = reactionText, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 5, 10, 5)
        };
        shell.SetResourceReference(Border.BackgroundProperty, ThemeVisual.SurfaceKey);
        shell.SetResourceReference(Border.BorderBrushProperty, ThemeVisual.AccentKey);
        var tail = new System.Windows.Shapes.Polygon
        {
            Width = 16, Height = 8, HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, -1, 0, 0),
            Points = new PointCollection([new(1, 0), new(15, 0), new(8, 7)])
        };
        tail.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, ThemeVisual.AccentKey);
        System.Windows.Automation.AutomationProperties.SetLiveSetting(reactionText, System.Windows.Automation.AutomationLiveSetting.Polite);
        reactionBubble.Children.Add(shell);
        reactionBubble.Children.Add(tail);
        var scene = new Grid { ClipToBounds = true };
        scene.Children.Add(new Viewbox
        {
            Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = poseStage,
            MaxHeight = PoseStageHeight
        });
        // Canvas measures children with infinite space but reports no desired size.
        // The sprite alone determines the row height, even for long dialogue.
        var overlay = new Canvas { IsHitTestVisible = false, ClipToBounds = true };
        var speechLane = new Grid { Width = 0 };
        speechLane.Children.Add(reactionBubble);
        overlay.Children.Add(speechLane);
        Canvas.SetTop(speechLane, 4);
        overlay.SizeChanged += (_, e) => speechLane.Width = e.NewSize.Width;
        scene.Children.Add(overlay);
        pet.Children.Add(scene);
        AddButton(actions, "Companion _Studio…", OpenMinionStudio);
        AddButton(actions, "_Open PNG", Import);
        AddButton(actions, "Open _folder", OpenMinionFolder);
        AddButton(actions, "Open _package", OpenMinionArchive);
        AddButton(actions, "_Export companion", ExportMinion);
        AddButton(actions, "_Test reaction", Trigger);
        options.Children.Add(actions);
        poseList.DisplayMemberPath = "File";
        poseList.Visibility = Visibility.Collapsed;
        System.Windows.Automation.AutomationProperties.SetName(poseList, "Preview pose");
        poseList.SelectionChanged += (_, _) =>
        {
            if (selectingPose || poseList.SelectedItem is not MinionVariant) return;
            pinPreview.IsChecked = true;
            RefreshReaction();
        };
        options.Children.Add(poseList);
        options.Children.Add(pinPreview);
        pet.Children.Add(minionStatus);
        pet.AllowDrop = true;
        pet.DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        pet.Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } paths)
            {
                try
                {
                    string path = MinionPackage.LocalPath(paths[0]);
                    if ((File.GetAttributes(path) & FileAttributes.Directory) != 0) SelectMinion(path, true);
                    else if (MinionPackage.IsArchivePath(path)) SelectMinion(path, false);
                    else if (Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase)) ImportPng(path);
                    else minionStatus.Text = "Drop a PNG, companion folder, or .tomo package.";
                }
                catch (Exception ex) when (MinionPackage.IsInputError(ex)) { minionStatus.Text = ex.Message; }
            }
            e.Handled = true;
        };
        if (!smoke) muteMinion = File.Exists(MuteFile);
        var mute = new CheckBox { Content = "Hide companion text on this PC", IsChecked = muteMinion, Margin = new Thickness(0, 8, 0, 0) };
        mute.Click += (_, _) =>
        {
            muteMinion = mute.IsChecked == true;
            RefreshReaction();
            if (smoke) return;
            try
            {
                Directory.CreateDirectory(layoutFiles.Folder);
                if (muteMinion)
                {
                    // This local marker is deliberately not stored in or exported with a package.
                    using var marker = new FileStream(MuteFile, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read);
                }
                else File.Delete(MuteFile);
            }
            catch (Exception ex) when (MinionPackage.IsInputError(ex)) { minionStatus.Text = "Text preference couldn't be saved."; }
        };
        options.Children.Add(mute);
        InitMinionRuntime(options);
        minionDebounce.Tick += (_, _) => { minionDebounce.Stop(); _ = ReloadMinionAsync(); };
        Closed += (_, _) =>
        {
            minionClosed = true;
            minionDebounce.Stop();
            minionWatcher?.Dispose();
        };
    }

    private void OpenMinionFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Open companion folder", Multiselect = false };
        if (dialog.ShowDialog(SettingsOwner) == true) SelectMinion(dialog.FolderName, true);
    }

    private void OpenMinionArchive()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Companion packages (*.tomo;*.minion)|*.tomo;*.minion", CheckFileExists = true };
        if (dialog.ShowDialog(SettingsOwner) == true) SelectMinion(dialog.FileName, false);
    }

    private async void SelectMinion(string path, bool folder)
    {
        if (minionBusy) { minionStatus.Text = "The companion is still loading. Try again in a moment."; return; }
        minionBusy = true;
        int revision = ++minionRevision;
        minionStatus.Text = "Reading companion…";
        // Start watching a new source only after a successful load. Old watcher stays available on failure.
        (MinionPackage? next, string? error) result;
        try { result = await Task.Run(() => TryMinion(path, folder)); }
        finally { FinishMinionRead(); }
        var (next, error) = result;
        if (minionClosed || revision != minionRevision) return;
        if (next is null)
        {
            minionStatus.Text = "Companion not loaded. " + error;
            return;
        }
        minionSource = path;
        minionFolder = folder;
        ApplyMinion(next, preserveSelection: false);
        WatchMinion(path, folder);
    }

    private static (MinionPackage? Package, string? Error) TryMinion(string path, bool folder)
    {
        try { return (MinionPackage.Load(path, folder), null); }
        catch (Exception ex) when (MinionPackage.IsInputError(ex)) { return (null, ex.Message); }
    }

    private async Task ReloadMinionAsync()
    {
        if (minionClosed || minionSource is not { } path) return;
        if (minionBusy) { minionPending = true; return; }
        minionBusy = true;
        int revision = minionRevision;
        bool folder = minionFolder;
        try
        {
            var (next, error) = await Task.Run(() => TryMinion(path, folder));
            if (minionClosed || revision != minionRevision) return;
            if (next is null) minionStatus.Text = "Keeping the last valid companion. " + error;
            else ApplyMinion(next, preserveSelection: true);
        }
        finally { FinishMinionRead(); }
    }

    private void FinishMinionRead()
    {
        minionBusy = false;
        if (!minionPending || minionClosed) return;
        minionPending = false;
        minionDebounce.Start();
    }

    private void WatchMinion(string path, bool folder)
    {
        minionWatcher?.Dispose();
        minionWatcher = null;
        try
        {
            path = MinionPackage.LocalPath(path);
            var watcher = new FileSystemWatcher(folder ? path : Path.GetDirectoryName(path)!, folder ? "*" : Path.GetFileName(path))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName | NotifyFilters.DirectoryName
            };
            minionWatcher = watcher;
            void Signal()
            {
                if (Dispatcher.HasShutdownStarted) return;
                _ = Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (minionClosed || !ReferenceEquals(minionWatcher, watcher)) return;
                    minionDebounce.Stop();
                    minionDebounce.Start();
                }));
            }
            watcher.Changed += (_, _) => Signal();
            watcher.Created += (_, _) => Signal();
            watcher.Deleted += (_, _) => Signal();
            watcher.Renamed += (_, _) => Signal();
            watcher.Error += (_, _) => Signal();
            watcher.EnableRaisingEvents = true;
            minionDebounce.Start(); // close the read-to-watch gap
        }
        catch (Exception ex) when (MinionPackage.IsInputError(ex))
        { minionStatus.Text += " Auto-reload couldn't start."; }
    }

    private void ApplyMinion(MinionPackage model, bool preserveSelection)
    {
        string? selected = preserveSelection ? (poseList.SelectedItem as MinionVariant)?.File : null;
        minion = model;
        minionRuntime.SetArt(model.Variants.Select(v => new RuntimePose(v.File, v.State, v.Weight)), model.Behavior);
        selectingPose = true;
        try
        {
            poseList.ItemsSource = model.Variants;
            poseList.SelectedItem = model.Variants.FirstOrDefault(p => p.File == selected) ?? model.Idle;
        }
        finally { selectingPose = false; }
        if (!preserveSelection || selected != (poseList.SelectedItem as MinionVariant)?.File)
            pinPreview.IsChecked = false;
        poseList.Visibility = Visibility.Visible;
        pinPreview.Visibility = Visibility.Visible;
        minionStatus.Text = model.Ignored == 0 ? $"Companion loaded · {model.Variants.Length} poses" :
            $"Companion loaded · {model.Variants.Length} poses · {model.Ignored} unmapped PNGs ignored";
        RefreshReaction();
    }

    private void RenderMinionPose()
    {
        if (minion is not { } model) return;
        var p = (pinPreview.IsChecked == true ? poseList.SelectedItem as MinionVariant :
            model.Variants.FirstOrDefault(v => v.File == minionFrame.File)) ?? model.Idle;
        if (ReferenceEquals(companion.Source, p.Image)) return;
        double fit = Math.Min(PoseStageWidth / p.Image.PixelWidth, PoseStageHeight / p.Image.PixelHeight) * model.Scale;
        companion.Width = p.Image.PixelWidth * fit;
        companion.Height = p.Image.PixelHeight * fit;
        companion.HorizontalAlignment = HorizontalAlignment.Left;
        companion.VerticalAlignment = VerticalAlignment.Top;
        companion.Margin = new Thickness((PoseStageWidth - companion.Width) * model.AnchorX, (PoseStageHeight - companion.Height) * model.AnchorY, 0, 0);
        companion.Source = p.Image;
        RenderOptions.SetBitmapScalingMode(companion, BitmapScalingMode.HighQuality);
    }

    private void ClearPackage()
    {
        minionRevision++;
        minionDebounce.Stop();
        minionWatcher?.Dispose();
        minionWatcher = null;
        minionSource = null;
        minion = null;
        minionRuntime.SetArt(Array.Empty<RuntimePose>());
        pinPreview.IsChecked = false;
        pinPreview.Visibility = Visibility.Collapsed;
        poseList.ItemsSource = null;
        poseList.Visibility = Visibility.Collapsed;
        companion.Width = PoseStageWidth;
        companion.Height = PoseStageHeight;
        companion.Margin = new Thickness(0);
        minionStatus.Text = "";
    }

    private async void ExportMinion()
    {
        if (minion is not { } model)
        {
            minionStatus.Text = "Open a companion folder or .tomo package first.";
            return;
        }
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Companion package (*.tomo)|*.tomo", AddExtension = true,
            DefaultExt = MinionPackage.ArchiveExtension, FileName = "companion.tomo", OverwritePrompt = true
        };
        if (dialog.ShowDialog(SettingsOwner) != true) return;
        try
        {
            await Task.Run(() => model.Export(dialog.FileName));
            if (!minionClosed) minionStatus.Text = "Companion exported. Local settings were not included.";
        }
        catch (Exception ex) when (MinionPackage.IsInputError(ex))
        { if (!minionClosed) minionStatus.Text = "Companion not exported. " + ex.Message; }
    }

    internal async Task SmokeMinionAsync()
    {
        if (!smoke) throw new InvalidOperationException();
        var root = Path.Combine(Path.GetTempPath(), "TomoHaven-Companions-" + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(root, "fixture");
        Directory.CreateDirectory(folder);
        try
        {
            using var png = Pose.StockPng();
            byte[] data = png.ToArray();
            File.WriteAllBytes(Path.Combine(folder, "idle.png"), data);
            var lone = MinionPackage.Load(folder, true);
            Expect(lone.Variants.Length == 1 && lone.Idle.Image.IsFrozen, "single PNG companion");
            File.WriteAllBytes(Path.Combine(folder, "idle-2.png"), data);
            File.WriteAllBytes(Path.Combine(folder, "unmapped.png"), data);
            string manifest = Path.Combine(folder, "minion.json");
            const string valid = """{"version":1,"scale":0.5,"anchorX":0,"anchorY":0.5,"poses":[{"file":"idle-2.png","state":"idle","weight":3}]}""";
            File.WriteAllText(manifest, valid);
            var custom = MinionPackage.Load(folder, true);
            Expect(custom.Variants.Length == 2 && custom.Variants.Any(v => v.Weight == 3) && custom.Ignored == 1, "conventions, weight and ignored PNG");
            string zip = Path.Combine(root, "sample.tomo");
            custom.Export(zip);
            using (var archive = System.IO.Compression.ZipFile.OpenRead(zip))
                Expect(archive.GetEntry("companion.json") is not null && archive.GetEntry("minion.json") is null,
                    "exports use the canonical companion manifest");
            var restored = MinionPackage.Load(zip, false);
            Expect(restored.Scale == custom.Scale && restored.AnchorX == 0 && restored.AnchorY == 0.5 &&
                restored.Variants.Select(p => p.Weight).SequenceEqual(custom.Variants.Select(p => p.Weight)) && restored.Ignored == 0,
                "validated .tomo round trip");
            string legacy = Path.Combine(root, "legacy.minion");
            using (var oldPack = System.IO.Compression.ZipFile.Open(legacy, System.IO.Compression.ZipArchiveMode.Create))
            {
                using (var pngEntry = oldPack.CreateEntry("idle.png").Open()) pngEntry.Write(data);
                using var legacyManifest = new StreamWriter(oldPack.CreateEntry("minion.json").Open());
                legacyManifest.Write("""{"version":1,"scale":0.75}""");
            }
            Expect(MinionPackage.IsArchivePath(legacy) && MinionPackage.IsArchivePath(zip) &&
                MinionPackage.Load(legacy, false).Scale == .75, "legacy .minion with legacy manifest loads");
            string conflicting = Path.Combine(folder, "companion.json");
            File.WriteAllText(conflicting, """{"version":1}""");
            try { MinionPackage.Load(folder, true); throw new InvalidOperationException("ambiguous manifests accepted"); }
            catch (InvalidDataException) { }
            File.Delete(conflicting);
            File.WriteAllText(manifest, """{"version":1,"poses":[{"file":"missing.png","state":"idle"}]}""");
            try { MinionPackage.Load(folder, true); throw new InvalidOperationException("missing pose file accepted"); }
            catch (InvalidDataException) { }
            File.WriteAllText(manifest, valid);
            SelectMinion(folder, true);
            await Until(() => minionWatcher is not null && minion?.Variants.Length == 2, "dashboard import and watcher");
            Expect(companion.Width <= PoseStageWidth / 2 && companion.Margin.Left == 0 &&
                ReferenceEquals(poseList.SelectedItem, minion!.Idle), "preview scale, anchor and idle");
            File.WriteAllText(manifest, """{"version":1,"version":1}""");
            await Until(() => minionStatus.Text.StartsWith("Keeping the last valid", StringComparison.Ordinal), "invalid hot reload notice");
            Expect(minion!.Scale == 0.5 && companion.Source is not null, "last valid preview");
            File.WriteAllText(manifest, """{"version":1,"scale":0.75}""");
            await Until(() => minion?.Scale == .75, "valid edit hot reloads");
        }
        finally
        {
            ClearPackage();
            using var stock = Pose.StockPng();
            companion.Source = Pose.Load(stock);
            Directory.Delete(root, recursive: true);
        }

        static void Expect(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException(name);
        }
        static async Task Until(Func<bool> done, string name)
        {
            for (int i = 0; i < 80 && !done(); i++) await Task.Delay(100);
            Expect(done(), name);
        }
    }
}

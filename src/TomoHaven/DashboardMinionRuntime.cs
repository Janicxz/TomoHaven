using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TomoHaven;

internal sealed partial class Dashboard
{
    private sealed record MinionOptions(bool Visual, bool Click, bool Hover, bool QuietHours, bool Private, bool ReducedMotion, bool Chatter, bool ScheduleComments = true)
    {
        public static MinionOptions Default => new(true, true, true, true, false, false, false);
    }

    private readonly MinionRuntime minionRuntime = new(new Random());
    private readonly Stopwatch minionClock = Stopwatch.StartNew();
    private readonly CheckBox pinPreview = new() { Content = "Hold selected pose", Visibility = Visibility.Collapsed };
    private MinionOptions minionOptions = MinionOptions.Default;
    private bool runtimeReady, pausedMinion, selectingPose;
    private MinionFrame minionFrame;

    private string RuntimeSettingsPath => Path.Combine(layoutFiles.Folder, "minion-preferences.json");

    private void InitMinionRuntime(StackPanel panel)
    {
        if (!smoke) minionOptions = ReadOptions();
        else minionOptions = minionOptions with { QuietHours = false };
        poseStage.Background = Brushes.Transparent;
        poseStage.MouseLeftButtonUp += (_, _) => ShowCompanionSystemReport();
        poseStage.MouseEnter += (_, _) => { if (minionOptions.Hover) OfferMinionCue(MinionCue.Hover); };
        pinPreview.Click += (_, _) => RefreshReaction();
        var controls = new StackPanel();
        AddSwitch("Pause companion", pausedMinion, v => { pausedMinion = v; RefreshReaction(); });
        AddPref("Visual reactions and routines", minionOptions.Visual, v => minionOptions with { Visual = v });
        AddPref("React to clicks", minionOptions.Click, v => minionOptions with { Click = v });
        AddPref("React to hover", minionOptions.Hover, v => minionOptions with { Hover = v });
        AddPref("Quiet hours for text (22:00–07:00)", minionOptions.QuietHours, v => minionOptions with { QuietHours = v });
        AddPref("Privacy mode (no companion text)", minionOptions.Private, v => minionOptions with { Private = v });
        AddPref("Timer and calendar comments", minionOptions.ScheduleComments, v => minionOptions with { ScheduleComments = v });
        AddPref("Occasional idle chatter", minionOptions.Chatter, v => minionOptions with { Chatter = v });
        AddPref("Reduce visual effects", minionOptions.ReducedMotion, v => minionOptions with { ReducedMotion = v });
        InitResourceControls(controls);
        panel.Children.Add(new Expander { Header = "Companion behavior", Content = controls, Margin = new Thickness(0, 8, 0, 0) });
        runtimeReady = true;

        void AddSwitch(string label, bool initial, Action<bool> update)
        {
            var control = new CheckBox { Content = label, IsChecked = initial, Margin = new Thickness(0, 4, 0, 0) };
            control.Click += (_, _) => update(control.IsChecked == true);
            controls.Children.Add(control);
        }
        void AddPref(string label, bool initial, Func<bool, MinionOptions> update) =>
            AddSwitch(label, initial, value =>
            {
                minionOptions = update(value);
                RefreshReaction();
                SaveOptions();
            });
    }

    private MinionOptions ReadOptions()
    {
        try
        {
            using var input = File.OpenRead(RuntimeSettingsPath);
            if (input.Length is <= 0 or > 4096) return MinionOptions.Default;
            return JsonSerializer.Deserialize<MinionOptions>(input) ?? MinionOptions.Default;
        }
        catch (Exception ex) when (MinionPackage.IsInputError(ex)) { return MinionOptions.Default; }
    }

    private void SaveOptions()
    {
        if (smoke) return;
        string? temp = null;
        try
        {
            Directory.CreateDirectory(layoutFiles.Folder);
            temp = Path.Combine(layoutFiles.Folder, Guid.NewGuid().ToString("N") + ".tmp");
            File.WriteAllText(temp, JsonSerializer.Serialize(minionOptions));
            File.Move(temp, RuntimeSettingsPath, overwrite: true);
        }
        catch (Exception ex) when (MinionPackage.IsInputError(ex)) { minionStatus.Text = "Couldn't save companion preferences."; }
        finally
        {
            if (temp is not null)
                try { File.Delete(temp); }
                catch (Exception ex) when (MinionPackage.IsInputError(ex)) { }
        }
    }

    private MinionContext CurrentMinionContext() => new(layout.Profile, MicMuted: microphoneMuted is true,
        Idle: !smoke && WindowsNative.IsIdleFor(300_000), Paused: pausedMinion,
        QuietProfile: profileData.Get(layout.Profile).Quiet, QuietHours: minionOptions.QuietHours,
        Private: minionOptions.Private, Text: !muteMinion, Visual: minionOptions.Visual,
        ReducedMotion: minionOptions.ReducedMotion || !SystemParameters.ClientAreaAnimation,
        Visible: IsVisible && WindowState != WindowState.Minimized && poseStage.IsVisible, Chatter: minionOptions.Chatter,
        SuppressGpuLoad: !resourcePreferences.Allowed(ResourceKind.Gpu, layout.Profile));

    private TimeOnly MinionLocalTime() => smoke ? new TimeOnly(12, 0) : TimeOnly.FromDateTime(DateTime.Now);

    internal void Trigger() => OfferMinionCue(MinionCue.Test);

    private void OfferMinionCue(MinionCue kind)
    {
        if (!runtimeReady) return;
        TimeSpan elapsed = minionClock.Elapsed;
        var local = MinionLocalTime();
        var context = CurrentMinionContext();
        minionRuntime.Tick(elapsed, local, context);
        minionRuntime.Offer(kind, elapsed, local, context);
        PaintMinionFrame(minionRuntime.Tick(elapsed, local, context));
    }

    private void ShowCompanionSystemReport()
    {
        if (!runtimeReady || !minionOptions.Click) return;
        var now = minionClock.Elapsed;
        var local = MinionLocalTime();
        var context = CurrentMinionContext();
        minionRuntime.Tick(now, local, context);
        var reading = lastCompanionSampleAt is { } taken &&
            now - taken <= CompanionSystemReport.MaxSampleAge ? lastCompanionSample : null;
        minionRuntime.OfferClickReport(CompanionSystemReport.Create(reading, resourcePreferences, layout.Profile,
            minion?.Behavior.Click.Text ?? "Codec check. Still not paying rent."), now, local, context);
        PaintMinionFrame(minionRuntime.Tick(now, local, context));
    }

    internal void VerifyCompanionClick()
    {
        if (!smoke) return;
        CompanionSystemReport.Verify();
        ConsumeResourceSample(new SystemSample(12, 96, [new("test-gpu", 47, 1052)], []));
        var input = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0,
            System.Windows.Input.MouseButton.Left)
        { RoutedEvent = UIElement.MouseLeftButtonUpEvent };
        poseStage.RaiseEvent(input);
        if (!reactionBubble.IsVisible || !reactionText.Text.Contains("RAM high (96%)") ||
            !reactionText.Text.Contains("GPU 47%"))
            throw new InvalidOperationException("Clicking the companion did not speak the latest resource sample.");
        minionOptions = minionOptions with { Private = true };
        try
        {
            poseStage.RaiseEvent(input);
            if (reactionBubble.IsVisible) throw new InvalidOperationException("Private mode leaked a click report.");
        }
        finally { minionOptions = minionOptions with { Private = false }; }
    }

    private void OfferCompanionEvent(CompanionEvent kind, string message)
    {
        if (!runtimeReady || !minionOptions.ScheduleComments) return;
        TimeSpan elapsed = minionClock.Elapsed;
        var local = MinionLocalTime();
        var context = CurrentMinionContext();
        minionRuntime.Tick(elapsed, local, context);
        minionRuntime.OfferSchedule(kind, message, elapsed, local, context);
        PaintMinionFrame(minionRuntime.Tick(elapsed, local, context));
    }

    private void RefreshReaction()
    {
        if (!runtimeReady) return;
        PaintMinionFrame(minionRuntime.Tick(minionClock.Elapsed, MinionLocalTime(), CurrentMinionContext()));
    }

    private void PaintMinionFrame(MinionFrame next)
    {
        minionFrame = next;
        companion.Opacity = next.Emphasis ? .75 : 1;
        reactionBubble.Visibility = next.Text is null ? Visibility.Collapsed : Visibility.Visible;
        if (reactionText.Text != (next.Text ?? "")) reactionText.Text = next.Text ?? "";
        RenderMinionPose();
    }

    internal void VerifyTimerBubble()
    {
        if (!smoke) return;
        localTime.DriveNamedTimerForSmoke(expected =>
        {
            if (!reactionBubble.IsVisible || reactionText.Text != expected)
                throw new InvalidOperationException("The schedule event did not reach the visible companion speech bubble.");
        });
    }

    internal void VerifySpeechOverlay()
    {
        if (!smoke || Content is not ScrollViewer scroll) return;
        PaintMinionFrame(minionFrame with { Text = null });
        var baseline = Snapshot();

        Trigger();
        AssertOverlay("test reaction");
        VerifyTimerBubble();
        AssertOverlay("timer completion");

        foreach (var text in new string?[] {
            "RAM is high at 97%. CPU 13%, GPU 4%, VRAM 2.3 GiB. Anyone got a spare stick?",
            new string('W', 120), null, "Still here.", null })
        {
            PaintMinionFrame(minionFrame with { Text = text });
            if (text is null)
            {
                if (Snapshot() != baseline || reactionBubble.IsVisible)
                    throw new InvalidOperationException("Dismissing speech moved the sidebar.");
            }
            else AssertOverlay("repeated speech");
        }

        // Include both sibling widgets, window and viewport sizes, both
        // scrollbar states and offsets, not just the sprite's Y position.
        (Size Window, Size Viewport, Size Extent, Vector Offset, Visibility Vertical, Visibility Horizontal,
            Rect Sprite, Rect Calendar, Rect Metrics) Snapshot()
        {
            UpdateLayout();
            return (RenderSize, new Size(scroll.ViewportWidth, scroll.ViewportHeight),
                new Size(scroll.ExtentWidth, scroll.ExtentHeight), new Vector(scroll.HorizontalOffset, scroll.VerticalOffset),
                scroll.ComputedVerticalScrollBarVisibility, scroll.ComputedHorizontalScrollBarVisibility,
                Bounds(poseStage), Bounds(localTime), Bounds(metrics));
        }

        Rect Bounds(FrameworkElement element) =>
            element.TransformToAncestor(this).TransformBounds(new Rect(element.RenderSize));

        void AssertOverlay(string cue)
        {
            if (Snapshot() != baseline)
                throw new InvalidOperationException($"Showing {cue} moved or resized the sidebar.");
            if (!reactionBubble.IsVisible || reactionText.Text.Length == 0 ||
                !Bounds(reactionBubble).IntersectsWith(baseline.Sprite) ||
                reactionBubble.Parent is not Border { IsHitTestVisible: false, ClipToBounds: true })
                throw new InvalidOperationException($"The {cue} bubble is not a visible, click-through overlay.");
        }
    }
}

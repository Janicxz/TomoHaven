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
        poseStage.MouseLeftButtonUp += (_, _) => { if (minionOptions.Click) OfferMinionCue(MinionCue.Click); };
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
        UpdateLayout();
        var originalPosition = poseStage.TranslatePoint(new Point(0, 0), this);
        double originalExtent = scroll.ExtentHeight;
        double originalHeight = ActualHeight;
        var originalScrollbar = scroll.ComputedVerticalScrollBarVisibility;

        Trigger();
        if (!reactionBubble.IsVisible || reactionText.Text != "Companion reaction: hello!")
            throw new InvalidOperationException("The reaction did not appear over the companion.");
        VerifyTimerBubble();
        UpdateLayout();
        var speechPosition = reactionBubble.TranslatePoint(new Point(0, 0), this);
        var stagePosition = poseStage.TranslatePoint(new Point(0, 0), this);
        if (Math.Abs(scroll.ExtentHeight - originalExtent) > 0.1 || Math.Abs(ActualHeight - originalHeight) > 0.1 ||
            (stagePosition - originalPosition).Length > 0.1 || scroll.ComputedVerticalScrollBarVisibility != originalScrollbar ||
            speechPosition.Y >= stagePosition.Y + poseStage.ActualHeight)
            throw new InvalidOperationException("Displaying a speech bubble changed the sidebar layout or missed the sprite.");
    }
}

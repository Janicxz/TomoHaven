using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace TomoHaven;

internal sealed class MediaPane : StackPanel
{
    private readonly IMediaAudio provider;
    private readonly MediaPoller poller;
    private readonly TextBlock playback = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock input = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock output = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock note = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Button[] actions;
    private readonly Button mute;
    private TimeSpan next;
    private bool busyCommand, ended;
    private MediaAudioReading? state;
    internal event Action<bool?>? MuteChanged;

    internal MediaPane(IMediaAudio provider)
    {
        this.provider = provider;
        poller = new MediaPoller(provider);
        Children.Add(new TextBlock { Text = "Media and audio", FontSize = 22 });
        Children.Add(playback);
        var transport = new WrapPanel();
        actions = [
            Add(transport, "_Play", () => Send(PlaybackAction.Play)),
            Add(transport, "P_ause", () => Send(PlaybackAction.Pause)),
            Add(transport, "_Previous", () => Send(PlaybackAction.Previous)),
            Add(transport, "_Next", () => Send(PlaybackAction.Next))
        ];
        Children.Add(transport);
        Children.Add(input);
        mute = Add(this, "_Mute microphone", ToggleMute);
        Children.Add(output);
        Add(this, "_Choose output in Windows…", OpenSound);
        Children.Add(note);
        IsVisibleChanged += (_, _) => { if (!IsVisible) Suspend(); };
        Render(null);
    }

    private static Button Add(Panel row, string label, Action action)
    {
        var button = new Button { Content = label, Padding = new Thickness(7, 4, 7, 4),
            Margin = new Thickness(0, 3, 5, 3), HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += (_, _) => action();
        row.Children.Add(button);
        return button;
    }

    internal async Task RefreshAsync()
    {
        if (ended || !IsVisible || busyCommand || clock.Elapsed < next) return;
        next = clock.Elapsed + TimeSpan.FromSeconds(2);
        var reading = await poller.TryReadAsync();
        if (reading is not null && !ended && IsVisible) Render(reading);
    }

    internal void Suspend()
    {
        poller.Suspend();
        next = default;
        Render(null);
    }

    internal void Close() { ended = true; Suspend(); }

    private void Render(MediaAudioReading? nextState)
    {
        bool? before = state?.Audio.Microphone?.Muted;
        state = nextState;
        if (state?.Media is { } info)
        {
            string label = string.IsNullOrEmpty(info.Title) ? (string.IsNullOrEmpty(info.Source) ? "Media session" : info.Source) : info.Title;
            if (info.Artist.Length != 0) label += " · " + info.Artist;
            playback.Text = $"{label} ({info.State})";
        }
        else playback.Text = "No controllable media session.";
        var mic = state?.Audio.Microphone;
        input.Text = mic is null ? "Default microphone unavailable." :
            $"{WindowsMediaAudio.Short(mic.Name)} · {(mic.Muted is true ? "muted" : mic.Muted is false ? "not muted" : "mute state unavailable")}";
        mute.Content = mic?.Muted is true ? "_Unmute microphone" : "_Mute microphone";
        output.Text = state?.Audio.Output is { } device ? "Output: " + WindowsMediaAudio.Short(device.Name) : "Default audio output unavailable.";
        for (int i = 0; i < actions.Length; i++)
            actions[i].IsEnabled = !busyCommand && state?.Media?.Allows((PlaybackAction)i) == true;
        mute.IsEnabled = !busyCommand && mic?.Muted is not null;
        if (before != mic?.Muted) MuteChanged?.Invoke(mic?.Muted);
    }

    private void Send(PlaybackAction action)
    {
        if (state?.Media is { } expected && expected.Allows(action))
            _ = CommandAsync(() => provider.SendAsync(expected, action));
    }
    private void ToggleMute()
    {
        if (state?.Audio.Microphone is { Muted: not null } current)
            _ = CommandAsync(() => provider.ToggleMuteAsync(current));
    }

    private async Task CommandAsync(Func<Task<bool>> run)
    {
        if (busyCommand || ended) return;
        busyCommand = true;
        poller.Suspend(); // Ignore stale in-flight snapshots after a setting change.
        Render(state);
        try { note.Text = await run() ? "" : "Windows or the media app did not accept that action."; }
        catch (Exception ex) when (WindowsAudio.Unavailable(ex) || ex is InvalidOperationException)
        { note.Text = "That control is unavailable."; }
        finally
        {
            busyCommand = false;
            if (!ended && IsVisible)
            {
                Render(null);
                next = default;
                await RefreshAsync();
            }
        }
    }

    private void OpenSound()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true })?.Dispose();
            note.Text = "Select an output in Windows Sound settings.";
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        { note.Text = "Could not open Windows Sound settings."; }
    }
}

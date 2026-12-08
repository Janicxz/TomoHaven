using System;
using System.Threading.Tasks;
using Windows.Media.Control;

namespace TomoHaven;

internal enum PlaybackAction { Play, Pause, Previous, Next }
internal sealed record Playback(string Source, string Title, string Artist, string State,
    bool Play, bool Pause, bool Previous, bool Next, object Token)
{
    internal bool Allows(PlaybackAction action) => action switch
    {
        PlaybackAction.Play => Play, PlaybackAction.Pause => Pause, PlaybackAction.Previous => Previous, _ => Next
    };
}
internal sealed record MediaAudioReading(Playback? Media, AudioReading Audio);
internal interface IMediaAudio
{
    Task<MediaAudioReading> ReadAsync();
    Task<bool> SendAsync(Playback expected, PlaybackAction action);
    Task<bool> ToggleMuteAsync(AudioEndpoint expected);
}

internal sealed class WindowsMediaAudio : IMediaAudio
{
    private GlobalSystemMediaTransportControlsSessionManager? manager;
    internal static string Short(string? value)
    {
        string clean = (value ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        return clean.Length > 160 ? clean[..160] : clean;
    }

    public async Task<MediaAudioReading> ReadAsync()
    {
        var devices = Task.Run(WindowsAudio.Read);
        Playback? media = null;
        try
        {
            manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if (manager?.GetCurrentSession() is { } session)
            {
                var state = session.GetPlaybackInfo();
                string title = "", artist = "";
                try
                {
                    if (await session.TryGetMediaPropertiesAsync() is { } props)
                    { title = Short(props.Title); artist = Short(props.Artist); }
                }
                catch (Exception ex) when (Unavailable(ex)) { }
                if (state?.Controls is { } controls)
                    media = new(Short(session.SourceAppUserModelId), title, artist, state.PlaybackStatus.ToString(),
                        controls.IsPlayEnabled, controls.IsPauseEnabled, controls.IsPreviousEnabled, controls.IsNextEnabled, session);
            }
        }
        catch (Exception ex) when (Unavailable(ex)) { manager = null; }
        return new(media, await devices);
    }

    public async Task<bool> SendAsync(Playback expected, PlaybackAction action)
    {
        try
        {
            if (!expected.Allows(action) || expected.Token is not GlobalSystemMediaTransportControlsSession session ||
                manager?.GetCurrentSession() is not { } current || !string.Equals(
                    current.SourceAppUserModelId, session.SourceAppUserModelId, StringComparison.Ordinal)) return false;
            var state = session.GetPlaybackInfo();
            if (state?.Controls is not { } controls) return false;
            return action switch
            {
                PlaybackAction.Play when controls.IsPlayEnabled => await session.TryPlayAsync(),
                PlaybackAction.Pause when controls.IsPauseEnabled => await session.TryPauseAsync(),
                PlaybackAction.Previous when controls.IsPreviousEnabled => await session.TrySkipPreviousAsync(),
                PlaybackAction.Next when controls.IsNextEnabled => await session.TrySkipNextAsync(),
                _ => false
            };
        }
        catch (Exception ex) when (Unavailable(ex)) { return false; }
    }

    public Task<bool> ToggleMuteAsync(AudioEndpoint expected) => expected.Muted is bool mute
        ? Task.Run(() => WindowsAudio.SetMute(expected.Id, mute))
        : Task.FromResult(false);

    private static bool Unavailable(Exception ex) => WindowsAudio.Unavailable(ex) || ex is InvalidOperationException
        or OperationCanceledException or System.IO.IOException;
}

internal sealed class MediaPoller(IMediaAudio provider)
{
    private bool running;
    private int revision;
    internal void Suspend() => revision++;
    internal async Task<MediaAudioReading?> TryReadAsync()
    {
        if (running) return null;
        running = true;
        int captured = revision;
        try
        {
            var reading = await provider.ReadAsync();
            return captured == revision ? reading : null;
        }
        finally { running = false; }
    }
}

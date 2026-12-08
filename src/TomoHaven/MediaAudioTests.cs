using System;
using System.Threading.Tasks;

namespace TomoHaven;

internal static class MediaAudioTests
{
    private sealed class Fake : IMediaAudio
    {
        internal TaskCompletionSource<MediaAudioReading> Next = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Calls;
        public Task<MediaAudioReading> ReadAsync() { Calls++; return Next.Task; }
        public Task<bool> SendAsync(Playback expected, PlaybackAction action) => Task.FromResult(expected.Allows(action));
        public Task<bool> ToggleMuteAsync(AudioEndpoint expected) => Task.FromResult(expected.Muted is not null);
    }

    internal static async Task Run()
    {
        static void Check(bool yes, string label)
        {
            if (!yes) throw new InvalidOperationException("Media: " + label);
        }
        var fake = new Fake();
        var poll = new MediaPoller(fake);
        var first = poll.TryReadAsync();
        Check(await poll.TryReadAsync() is null && fake.Calls == 1, "overlapping reads are suppressed");
        poll.Suspend();
        fake.Next.SetResult(new(null, new(new("old","First microphone", true), new("speakers","Speakers",null))));
        Check(await first is null, "older endpoint read discarded on hide or removal");

        fake.Next = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = poll.TryReadAsync();
        var playback = new Playback("sample.player", "Fixture", "", "Paused", true, false, false, true, new object());
        fake.Next.SetResult(new(playback, new(new("new","USB microphone", false), new("headphones","Headphones",null))));
        var fresh = await second;
        Check(fresh?.Audio.Microphone is { Id: "new", Muted: false } && fresh!.Audio.Output?.Id == "headphones" &&
            fresh.Media?.Allows(PlaybackAction.Play) == true && !fresh.Media.Allows(PlaybackAction.Pause),
            "replacement endpoints and advertised transport capabilities");
        Check(!await fake.SendAsync(playback, PlaybackAction.Pause) && await fake.ToggleMuteAsync(fresh!.Audio.Microphone!),
            "unsupported commands and explicit microphone operation");
        var native = await Task.Run(WindowsAudio.Read);
        Check(native.Microphone is null || native.Microphone.Id.Length > 0, "Core Audio read-only probe handles no device");
    }
}

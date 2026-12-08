using System;
using System.Linq;

namespace TomoHaven;

internal sealed record MinionReply(string Pose, string Text);
internal sealed record MinionBehavior(string Routine, MinionReply Click, MinionReply Hover, MinionReply Test, string Personality = "")
{
    internal static readonly string[] Routines = ["auto", "idle", "night-owl"];
    internal static MinionBehavior Default => new("auto", new("happy", "Yes? I was busy doing absolutely nothing."),
        new("curious", "Hmm?"), new("happy", "Companion reaction: hello!"));

    internal MinionReply For(MinionCue kind) => kind switch
    {
        MinionCue.Click => Click, MinionCue.Hover => Hover, _ => Test
    };

    internal bool Valid() => Routines.Contains(Routine, StringComparer.Ordinal) &&
        ValidReply(Click) && ValidReply(Hover) && ValidReply(Test) &&
        Personality is { Length: <= 400 } && !Personality.Any(char.IsControl);

    private static bool ValidReply(MinionReply? reply) => reply is not null &&
        reply.Pose is { Length: > 0 and <= 32 } && reply.Pose[0] is >= 'a' and <= 'z' &&
        reply.Pose.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-') &&
        reply.Text is { Length: <= 120 } && !reply.Text.Any(char.IsControl);
}

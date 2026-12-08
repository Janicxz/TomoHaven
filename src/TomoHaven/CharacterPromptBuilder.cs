using System;
using System.Collections.Generic;

namespace TomoHaven;

internal sealed record PromptFields(string Kind, string IdentityLabel, string AppearanceLabel);
internal sealed record CharacterPrompts(string Art, string Behavior);

internal static class CharacterPromptBuilder
{
    internal static readonly PromptFields[] Kinds =
    [
        new("Human", "Build, hair, and face", "Outfit and accessories"),
        new("Animal", "Species or breed", "Fur, feathers, scales, and markings"),
        new("Robot", "Chassis or robot type", "Materials, lights, and accessories"),
        new("Fantasy creature", "Species, lineage, or creature type", "Features, colors, and attire"),
        new("Custom", "Character type or concept", "Silhouette, colors, and details")
    ];
    internal static readonly string[] Presentations = ["Unspecified", "Feminine", "Masculine", "Androgynous", "Custom"];
    internal static readonly string[] Styles = ["Unspecified", "Anime", "Western cartoon", "Pixel art", "Realistic", "Custom"];

    internal static CharacterPrompts Build(PromptFields kind, string identity, string appearance, string presentation,
        string personality, string style)
    {
        var brief = new List<string>();
        Add(brief, "Character type", kind.Kind == "Custom" ? "" : kind.Kind);
        Add(brief, kind.IdentityLabel, identity);
        Add(brief, kind.AppearanceLabel, appearance);
        Add(brief, "Presentation", presentation);
        Add(brief, "Personality", personality);
        var art = new List<string>(brief);
        Add(art, "Art style", style);
        string artPrompt = "Create one full-body vertical 2:3 PNG illustration of a desktop companion. " +
            "Use a neutral idle pose, a clear silhouette, and a transparent background. " +
            "Keep the whole character inside the canvas. No text, scenery, border, or cast shadow. " +
            "Show the personality through expression or posture where appropriate. " +
            "For follow-up poses, preserve the character's proportions, colors, markings, and outfit where applicable." +
            Lines(art);
        string behavior = "Design the behavior for the same desktop companion in TomoHaven." + Lines(brief) +
            "\nSuggest a routine: auto (regular daily rhythm), idle (stays idle), or night-owl (later sleep window). " +
            "Give exactly one configurable reaction each for click, hover, and the test button. " +
            "For each, suggest a pose state that fits the character (such as idle, happy, curious, sleep, or warning), " +
            "plus one optional single-line reply up to 120 characters. Empty text means silent. " +
            "Keep replies consistent with the personality and suitable for quick desktop interactions. " +
            "Return a short list I can paste into Studio, not code. Don't include real names or private data.";
        return new(artPrompt, behavior);
    }

    private static string Lines(List<string> lines) => lines.Count == 0 ? "" : "\n\n" + string.Join("\n", lines);
    private static void Add(List<string> lines, string title, string? text)
    {
        string clean = (text ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (clean.Length != 0) lines.Add(title + ": " + clean);
    }
}

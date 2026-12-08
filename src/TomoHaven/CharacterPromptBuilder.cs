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
        string behavior = "Design a desktop companion's personality and behavior for TomoHaven." + Lines(brief) +
            "\nReturn exactly one valid JSON object. No Markdown, commentary, paths, URLs, scripts, private data, or extra fields. " +
            "Use the exact keys and shapes in this example. version must be 1. personality is a nonempty one-line description up to 400 characters. " +
            "routine must be auto, idle, or night-owl. Include one reaction each for click, hover, and the test button. " +
            "Each pose is a lowercase state ID starting with a letter, using at most 32 letters, digits, or hyphens. " +
            "Standard states include idle, happy, curious, sleep, warning, read, gaming, music, mic-muted, and peek. " +
            "Each reaction text is one line, up to 120 characters, or an empty string for silent. If artwork has no matching state, TomoHaven uses idle.png. " +
            "Write lines in character; do not add unsupported reactions.\n\n" + CompanionPersonaJson.Example;
        return new(artPrompt, behavior);
    }

    private static string Lines(List<string> lines) => lines.Count == 0 ? "" : "\n\n" + string.Join("\n", lines);
    private static void Add(List<string> lines, string title, string? text)
    {
        string clean = (text ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (clean.Length != 0) lines.Add(title + ": " + clean);
    }
}

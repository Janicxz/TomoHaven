using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace TomoHaven;

// The response is data only and contains no paths, commands or local preferences.
internal static class CompanionPersonaJson
{
    internal const int Limit = 16 * 1024;
    internal const string Example = """
        {
          "version": 1,
          "personality": "Dry, overconfident, secretly helpful",
          "routine": "auto",
          "click": {"pose": "happy", "text": "You rang?"},
          "hover": {"pose": "curious", "text": "Hmm?"},
          "test": {"pose": "idle", "text": "Systems nominal."}
        }
        """;

    internal static MinionBehavior Parse(string input)
    {
        if (input.Length > Limit || Encoding.UTF8.GetByteCount(input) > Limit)
            throw Invalid("The response exceeds 16 KiB.");
        var plain = input.Trim().TrimStart('\ufeff').TrimStart();
        // Accept an isolated JSON fence, but not prose, multiple objects or unrelated Markdown.
        if (plain.StartsWith("```", StringComparison.Ordinal))
        {
            int line = plain.IndexOf('\n');
            if (line < 0 || !plain.EndsWith("```", StringComparison.Ordinal) ||
                plain[..line].TrimEnd() is not ("```" or "```json"))
                throw Invalid("Paste a single JSON object, without commentary.");
            plain = plain[(line + 1)..^3].Trim();
        }
        try
        {
            using var json = JsonDocument.Parse(plain, new JsonDocumentOptions { MaxDepth = 5 });
            var root = json.RootElement;
            RequireKeys(root, "response", ["version", "personality", "routine", "click", "hover", "test"]);
            var version = root.GetProperty("version");
            if (version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int n) || n != 1)
                throw Invalid("'version' must be the number 1.");
            string personality = Line(root, "personality", 400, "response", required: true);
            string routine = Line(root, "routine", 16, "response", required: true);
            if (!MinionBehavior.Routines.Contains(routine, StringComparer.Ordinal))
                throw Invalid("'routine' must be auto, idle, or night-owl.");
            var result = new MinionBehavior(routine, Reply(root, "click"), Reply(root, "hover"), Reply(root, "test"), personality);
            if (!result.Valid()) throw Invalid("Some personality fields aren't supported.");
            return result;
        }
        catch (JsonException ex) { throw Invalid($"Invalid JSON near line {(ex.LineNumber ?? 0) + 1}. Copy the complete JSON object."); }
    }

    internal static string ReadFile(string path)
    {
        using var stream = File.OpenRead(MinionPackage.LocalPath(path));
        var bytes = new byte[Limit + 1];
        int length = stream.ReadAtLeast(bytes, bytes.Length, false);
        if (length > Limit) throw Invalid("The JSON file exceeds 16 KiB.");
        try { return new UTF8Encoding(false, true).GetString(bytes, 0, length); }
        catch (DecoderFallbackException) { throw Invalid("Save the response as a UTF-8 JSON file."); }
    }

    private static MinionReply Reply(JsonElement root, string name)
    {
        var item = root.GetProperty(name);
        RequireKeys(item, name, ["pose", "text"]);
        var pose = Line(item, "pose", 32, name, required: true);
        if (pose[0] is not (>= 'a' and <= 'z') ||
            pose.Any(c => c is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '-')))
            throw Invalid($"'{name}.pose' must be a lowercase state ID, such as happy.");
        return new(pose, Line(item, "text", 120, name, required: false));
    }

    private static string Line(JsonElement root, string name, int maximum, string section, bool required)
    {
        var value = root.GetProperty(name);
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { } line ||
            line.Length > maximum || line.Any(char.IsControl) || (required && string.IsNullOrWhiteSpace(line)))
            throw Invalid($"'{section}.{name}' must be single-line text up to {maximum} characters" +
                (required ? " and cannot be empty." : " (empty means silent)."));
        return line.Trim();
    }

    private static void RequireKeys(JsonElement element, string section, string[] keys)
    {
        if (element.ValueKind != JsonValueKind.Object) throw Invalid($"'{section}' must be a JSON object.");
        var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!keys.Contains(property.Name, StringComparer.Ordinal))
                throw Invalid($"'{section}' contains an unsupported field. Use only: {string.Join(", ", keys)}.");
            if (!seen.Add(property.Name)) throw Invalid($"'{section}' contains a duplicate field.");
        }
        foreach (string key in keys)
            if (!seen.Contains(key)) throw Invalid($"'{section}' is missing '{key}'.");
    }
    private static InvalidDataException Invalid(string message) => new(message);
}

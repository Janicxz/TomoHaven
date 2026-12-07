using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TomoHaven;

internal sealed record QuickAction(string Name, string Kind, string Target)
{
    internal static readonly string[] Kinds = ["Built-in", "App", "File", "Folder", "Website"];
    internal static readonly string[] BuiltIns = ["Calculator", "Documents", "Hide dashboard", "Test companion reaction"];
    private static readonly HashSet<string> Documents = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".pdf", ".png", ".jpg", ".jpeg", ".gif", ".webp", ".csv", ".mp4", ".mkv", ".mp3", ".wav"
    };

    internal bool IsValid() => Name is { Length: > 0 and <= 48 } && !string.IsNullOrWhiteSpace(Name)
        && !Name.Any(char.IsControl) && Target is { Length: > 0 and <= 1024 } && IsSafeTarget(Kind, Target);

    internal static bool IsSafeTarget(string kind, string target)
    {
        if (string.IsNullOrWhiteSpace(target) || target.Any(char.IsControl)) return false;
        if (kind == "Built-in") return BuiltIns.Contains(target, StringComparer.Ordinal);
        if (kind == "Website")
            return Uri.TryCreate(target, UriKind.Absolute, out var uri)
                && uri.Scheme is "http" or "https" && uri.Host.Length > 0 && uri.UserInfo.Length == 0;
        // A path, not a command, special device, network share, alternate stream, or script.
        if (target.Length < 3 || !char.IsAsciiLetter(target[0]) || target[1] != ':' ||
            (target[2] != '\\' && target[2] != '/') || target[2..].Contains(':') ||
            target.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            return false;
        return kind switch
        {
            "App" => string.Equals(Path.GetExtension(target), ".exe", StringComparison.OrdinalIgnoreCase),
            "File" => Documents.Contains(Path.GetExtension(target)),
            "Folder" => true,
            _ => false
        };
    }

    internal static void OpenTarget(string kind, string input)
    {
        if (!IsSafeTarget(kind, input) || kind == "Built-in")
            throw new InvalidOperationException("This target is not a supported local item or website.");
        var target = kind == "Website" ? new Uri(input).AbsoluteUri : Path.GetFullPath(input);
        if (kind == "Folder" && !Directory.Exists(target) || kind is "App" or "File" && !File.Exists(target))
            throw new InvalidOperationException("The selected item is no longer available.");
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
    }
}

internal sealed record LocalProfile(string Name, bool Quiet, QuickAction[] Actions);
internal sealed record ProfileDocument(int Version, int CycleKey, LocalProfile[] Entries)
{
    internal static readonly int[] Keys = [0x77, 0x78, 0x79, 0x7a]; // F8 through F11
    internal static string Shortcut(int key) => $"Ctrl+Shift+F{key - 0x6f}";

    internal static ProfileDocument Defaults() => new(1, Keys[^1], LayoutDocument.Profiles.Select(name =>
    {
        var item = name switch
        {
            "Gaming" or "Relax" => new QuickAction("Hide dashboard", "Built-in", "Hide dashboard"),
            "Work / Study" or "Programmer" => new QuickAction("Documents", "Built-in", "Documents"),
            _ => new QuickAction("Calculator", "Built-in", "Calculator")
        };
        return new LocalProfile(name, name == "Gaming", [item]);
    }).ToArray());

    internal bool IsValid() => Version == 1 && Keys.Contains(CycleKey)
        && Entries is not null && Entries.Length == LayoutDocument.Profiles.Length
        && Entries.All(p => p is not null && LayoutDocument.Profiles.Contains(p.Name)
            && p.Actions is not null && p.Actions.Length <= 8 && p.Actions.All(a => a?.IsValid() == true))
        && Entries.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() == Entries.Length;

    internal LocalProfile Get(string name) => Entries.First(p => p.Name == name);
    internal static string Next(string name) =>
        LayoutDocument.Profiles[(Array.IndexOf(LayoutDocument.Profiles, name) + 1) % LayoutDocument.Profiles.Length];
}

internal sealed class ProfileFiles(string folder)
{
    private const int Limit = 65536;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal (ProfileDocument Data, string? Message) Read()
    {
        try
        {
            using var stream = File.OpenRead(Path.Combine(folder, "profiles.json"));
            var data = new byte[Limit + 1];
            int count = stream.ReadAtLeast(data, data.Length, false);
            var parsed = count <= Limit ? JsonSerializer.Deserialize<ProfileDocument>(data.AsSpan(0, count), Json) : null;
            if (parsed?.IsValid() == true) return (parsed, null);
        }
        catch (FileNotFoundException) { return (ProfileDocument.Defaults(), null); }
        catch (DirectoryNotFoundException) { return (ProfileDocument.Defaults(), null); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return (ProfileDocument.Defaults(), "Could not read profile preferences. Using safe defaults.");
    }

    internal void Save(ProfileDocument data)
    {
        if (!data.IsValid()) throw new ArgumentException("Profile settings are invalid.", nameof(data));
        Directory.CreateDirectory(folder);
        var dest = Path.Combine(folder, "profiles.json");
        var temp = dest + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, data, Json);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, dest, overwrite: true);
        }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}

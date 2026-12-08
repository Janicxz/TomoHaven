using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TomoHaven;

// Fractions locate the sidebar within a monitor's available travel.
// The record is null for the original automatic right-edge placement.
internal sealed record SidebarPosition(string DisplayId, double X, double Y)
{
    internal bool IsValid() => DisplayId is { Length: > 0 and <= 512 } && !string.IsNullOrWhiteSpace(DisplayId) &&
        double.IsFinite(X) && X is >= 0 and <= 1 && double.IsFinite(Y) && Y is >= 0 and <= 1;
}

internal sealed record LayoutDocument(int Version, string Template, string Profile, string? Monitor,
    string First, string Second, string Third, double Split, double Scale, bool AlwaysOnTop = false,
    SidebarPosition? Position = null)
{
    internal static readonly string[] Templates = ["Right sidebar", "Center stage", "Utility only"];
    internal static readonly string[] Profiles = ["Everyday", "Gaming", "Work / Study", "Programmer", "Relax"];
    internal static readonly string[] Widgets = ["System overview", "Clock and timer", "Companion", "Media and audio", "Empty"];

    internal static LayoutDocument Preset(string template) => template switch
    {
        "Center stage" => new(1, template, "Everyday", null, "Companion", "Clock and timer", "System overview", 0.5, 1),
        "Utility only" => new(1, template, "Everyday", null, "System overview", "Clock and timer", "Empty", 0.4, 1),
        "Sidekick columns" => new(1, template, "Everyday", null, "Companion", "System overview", "Clock and timer", 0.4, 1),
        _ => new(1, Templates[0], "Everyday", null, "Companion", "Clock and timer", "System overview", 0.4, 1)
    };

    internal bool IsValid()
    {
        string[] active = [First, Second, Third];
        if (Version != 1 || (Template != "Sidekick columns" && !Templates.Contains(Template)) || !Profiles.Contains(Profile) ||
            Monitor is { Length: > 512 } || !double.IsFinite(Split) || Split < 0.25 || Split > 0.75 ||
            !double.IsFinite(Scale) || Scale < 0.75 || Scale > 1.5 || Position?.IsValid() == false || !active.All(Widgets.Contains))
            return false;
        var placed = active.Where(x => x != "Empty").ToArray();
        return placed.Length > 0 && placed.Distinct(StringComparer.Ordinal).Count() == placed.Length;
    }
}

internal sealed class LayoutFiles(string folder)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    internal const int Limit = 16 * 1024;
    internal string PathName => Path.Combine(folder, "layout.json");
    internal string Folder => folder;
    private string Recovery => Path.Combine(folder, "layout.last-good.json");

    internal static LayoutFiles User() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TomoHaven"));

    internal (LayoutDocument? Layout, string? Warning) Read() => ReadPath(PathName);

    internal (LayoutDocument Layout, string? Warning, bool IsFirstRun) Startup()
    {
        var (layout, warning) = Read();
        if (layout is not null) return (layout, null, false);
        var (previous, _) = ReadPath(Recovery);
        return (previous ?? LayoutDocument.Preset("Right sidebar"), warning ??
            (previous is null ? null : "Layout file is missing. Restored last saved layout."),
            warning is null && previous is null);
    }

    private static (LayoutDocument?, string?) ReadPath(string target)
    {
        try
        {
            using var stream = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buffer = new byte[Limit + 1];
            int length = stream.ReadAtLeast(buffer, buffer.Length, false);
            if (length > Limit) return (null, "Layout is too large. Keeping the last valid layout.");
            var layout = JsonSerializer.Deserialize<LayoutDocument>(buffer.AsSpan(0, length), Json);
            return layout?.IsValid() == true ? (layout, null) : (null, "Layout values are invalid. Keeping the last valid layout.");
        }
        catch (FileNotFoundException) { return (null, null); }
        catch (DirectoryNotFoundException) { return (null, null); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { return (null, "Could not read the layout. Keeping the last valid layout."); }
    }

    internal void Save(LayoutDocument layout)
    {
        if (!layout.IsValid()) throw new ArgumentException("Invalid layout.", nameof(layout));
        Directory.CreateDirectory(folder);
        WriteAtomic(PathName, layout);
        Remember(layout);
    }

    internal void Remember(LayoutDocument layout)
    {
        if (!layout.IsValid()) return;
        try { WriteAtomic(Recovery, layout); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static void WriteAtomic(string path, LayoutDocument layout)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, layout, Json);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}

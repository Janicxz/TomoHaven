using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Media;

namespace TomoHaven;

internal sealed record ThemePalette(string Text, string Border, string Surface, string Background, string Accent, string Font, int Size)
{
    internal static ThemePalette Light => new("#222333","#64697C","#FFFFFF","#EDF0F6","#5044A0","Segoe UI",13);
    internal static ThemePalette Cyber => new("#F2E9FA","#9A66CC","#21172C","#100C17","#C384FF","Segoe UI",13);
    internal static ThemePalette Oled => new("#EEEEEE","#828282","#0C0C0C","#000000","#7DEBD0","Segoe UI",13);
    internal static ThemePalette Midnight => new("#E5F0FF","#7192BE","#17263B","#0B1426","#88CFFF","Segoe UI",13);
    internal static ThemePalette Amber => new("#FFF0D0","#B78852","#2E2218","#18110C","#FFC06B","Segoe UI",13);
    internal bool IsValid() => Size is >= 11 and <= 22 && Font is { Length: > 0 and <= 80 } && !Font.Any(char.IsControl) &&
        TryColor(Text, out var text) && TryColor(Border, out var border) && TryColor(Surface, out var surface)
        && TryColor(Background, out var bg) && TryColor(Accent, out var accent)
        && Contrast(text, surface) >= 4.5 && Contrast(text, bg) >= 4.5 &&
        Contrast(border, bg) >= 3 && Contrast(border, surface) >= 3 && Contrast(accent, surface) >= 3 && Contrast(accent, bg) >= 3;

    internal static bool TryColor(string? value, out Color color)
    {
        color = default;
        if (value is not { Length: 7 } || value[0] != '#' ||
            !uint.TryParse(value.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint raw))
            return false;
        color = Color.FromRgb((byte)(raw >> 16), (byte)(raw >> 8), (byte)raw);
        return true;
    }

    private static double Contrast(Color a, Color b)
    {
        double left = Luminance(a), right = Luminance(b);
        return (Math.Max(left, right) + .05) / (Math.Min(left, right) + .05);
        static double Luminance(Color c) => .2126 * Channel(c.R) + .7152 * Channel(c.G) + .0722 * Channel(c.B);
        static double Channel(byte value)
        {
            double v = value / 255.0;
            return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
        }
    }
}

internal sealed record NamedTheme(string Name, ThemePalette Palette);
internal sealed record ThemeDocument(int Version, string Selected, NamedTheme[] Customs, Dictionary<string,string> Overrides)
{
    private static readonly string[] NewBuiltIns = ["OLED Black", "Midnight Blue", "Amber Terminal"];
    internal static readonly string[] BuiltIns = ["System", "Soft light", "Cyberpunk", .. NewBuiltIns];
    internal static ThemeDocument Default => new(1, "System", [], new(StringComparer.Ordinal));
    internal static ThemeDocument FirstRun => Default with { Selected = "Cyberpunk" };
    internal bool Knows(string? name) => name is not null && (BuiltIns.Contains(name, StringComparer.OrdinalIgnoreCase) ||
        Customs.Any(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
    internal ThemePalette? Resolve(string profile, bool highContrast) => highContrast ? null : Get(Choice(profile));
    internal string Choice(string profile) => Overrides.TryGetValue(profile, out string? name) ? name : Selected;
    internal ThemePalette? Get(string name) =>
        name.Equals("Soft light", StringComparison.OrdinalIgnoreCase) ? ThemePalette.Light :
        name.Equals("Cyberpunk", StringComparison.OrdinalIgnoreCase) ? ThemePalette.Cyber :
        name.Equals("OLED Black", StringComparison.OrdinalIgnoreCase) ? ThemePalette.Oled :
        name.Equals("Midnight Blue", StringComparison.OrdinalIgnoreCase) ? ThemePalette.Midnight :
        name.Equals("Amber Terminal", StringComparison.OrdinalIgnoreCase) ? ThemePalette.Amber :
        Customs.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Palette;

    internal bool Valid()
    {
        if (Version != 1 || Customs is not { Length: <= 16 } || Overrides is null ||
            Overrides.Count > LayoutDocument.Profiles.Length) return false;
        var names = new HashSet<string>(BuiltIns, StringComparer.OrdinalIgnoreCase);
        foreach (var item in Customs)
            if (item is null || item.Name is not { Length: >= 1 and <= 36 } || item.Name != item.Name.Trim() ||
                item.Name.Any(char.IsControl) || item.Palette is not { } p || !p.IsValid() || !names.Add(item.Name)) return false;
        return Selected is not null && names.Contains(Selected) && Overrides.All(k =>
            LayoutDocument.Profiles.Contains(k.Key, StringComparer.Ordinal) && k.Value is not null && names.Contains(k.Value));
    }

    // Existing custom colors and the profiles referencing them survive newly reserved names.
    internal ThemeDocument PreserveNewPresetNameCollisions()
    {
        if (Version != 1 || Customs is not { Length: <= 16 } || Overrides is null || Selected is null ||
            Overrides.Values.Any(name => name is null) || Customs.Any(item => item is null || item.Name is null) ||
            !Customs.Any(item => NewBuiltIns.Contains(item.Name, StringComparer.OrdinalIgnoreCase))) return this;
        var used = new HashSet<string>(BuiltIns, StringComparer.OrdinalIgnoreCase);
        var originalNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in Customs)
        {
            if (!originalNames.Add(item.Name)) return this;
            used.Add(item.Name);
        }
        var renames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var customs = Customs.Select(item =>
        {
            if (!NewBuiltIns.Contains(item.Name, StringComparer.OrdinalIgnoreCase)) return item;
            string name = item.Name + " (custom)";
            for (int n = 2; !used.Add(name); n++) name = item.Name + " (custom " + n + ")";
            renames[item.Name] = name;
            return item with { Name = name };
        }).ToArray();
        string Rename(string name) => renames.TryGetValue(name, out string? renamed) ? renamed : name;
        return this with { Customs = customs, Selected = Rename(Selected),
            Overrides = Overrides.ToDictionary(pair => pair.Key, pair => Rename(pair.Value), StringComparer.Ordinal) };
    }

    internal ThemeDocument Set(string profile, string choice, bool overrideProfile, NamedTheme? custom)
    {
        var named = custom is null ? Customs : Customs.Where(x => !x.Name.Equals(custom.Name, StringComparison.OrdinalIgnoreCase))
            .Append(custom).ToArray();
        var overrides = new Dictionary<string, string>(Overrides, StringComparer.Ordinal);
        if (overrideProfile) overrides[profile] = choice;
        else overrides.Remove(profile);
        return this with { Customs = named, Selected = overrideProfile ? Selected : choice, Overrides = overrides };
    }
}

internal sealed class ThemeFiles(string folder)
{
    internal string Location => Path.Combine(folder, "themes.json");
    internal (ThemeDocument Document, string? Warning) Read()
    {
        try
        {
            using var stream = File.OpenRead(Location);
            if (stream.Length is > 0 and <= 64 * 1024 &&
                JsonSerializer.Deserialize<ThemeDocument>(stream) is { } doc)
            {
                doc = doc.PreserveNewPresetNameCollisions();
                if (doc.Valid()) return (doc, null);
            }
        }
        catch (FileNotFoundException) { return (ThemeDocument.Default, null); }
        catch (DirectoryNotFoundException) { return (ThemeDocument.Default, null); }
        catch (Exception ex) when (MinionPackage.IsInputError(ex)) { }
        return (ThemeDocument.Default, "Theme settings are invalid or unreadable. Using System.");
    }

    internal void Save(ThemeDocument doc)
    {
        if (!doc.Valid()) throw new InvalidDataException("This theme could not be saved.");
        Directory.CreateDirectory(folder);
        string temp = Path.Combine(folder, "theme-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, Location, overwrite: true);
        }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception ex) when (MinionPackage.IsInputError(ex)) { }
        }
    }
}

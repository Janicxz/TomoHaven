using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace TomoHaven;

internal sealed record StudioPose(string File, string State, int Weight, System.Windows.Media.Imaging.BitmapSource Image, byte[] Bytes);

internal sealed record MinionVariant(string State, string File, int Weight, BitmapSource Image);

internal sealed class MinionPackage
{
    internal const string ArchiveExtension = ".tomo";
    internal const string LegacyArchiveExtension = ".minion";
    internal const string ManifestName = "companion.json";
    internal const string LegacyManifestName = "minion.json";
    internal const int MaxImageBytes = 12 * 1024 * 1024;
    private const int MaxFiles = 32, MaxManifest = 64 * 1024, MaxArchive = 32 * 1024 * 1024;
    private const long MaxPixels = 16_000_000;
    private static readonly Regex FilePattern = new(@"^[a-z0-9][a-z0-9_-]{0,62}\.png\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex StatePattern = new(@"^[a-z][a-z0-9-]{0,31}\z", RegexOptions.CultureInvariant);
    private static readonly Regex PosePattern = new(@"^(idle|happy|curious|gaming|music|sleep|warning|mic-muted|read|peek)(?:-[1-9][0-9]?)?\.png\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private readonly Dictionary<string, byte[]> exported;
    internal MinionVariant[] Variants { get; }
    internal double Scale { get; }
    internal double AnchorX { get; }
    internal double AnchorY { get; }
    internal int Ignored { get; }
    internal MinionBehavior Behavior { get; }
    internal MinionVariant Idle => Variants.First(p => p.State == "idle" && p.File.Equals("idle.png", StringComparison.OrdinalIgnoreCase));
    private MinionPackage(Dictionary<string, byte[]> exported, MinionVariant[] variants, double scale, double x, double y, int ignored, MinionBehavior behavior)
    {
        this.exported = exported;
        Variants = variants;
        Scale = scale;
        AnchorX = x;
        AnchorY = y;
        Ignored = ignored;
        Behavior = behavior;
    }

    private static InvalidDataException Bad(string message) => new(message);

    // Check paths before opening or watching, and reject reparse points anywhere along the path.
    internal static string LocalPath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.Length < 3 || !char.IsAsciiLetter(path[0]) ||
            path[1] != ':' || path[2] != '\\' || path.AsSpan(2).Contains(':'))
            throw Bad("Choose a path on a local drive.");
        string full = Path.GetFullPath(path);
        string root = Path.GetPathRoot(full)!;
        if (new DriveInfo(root).DriveType is not (DriveType.Fixed or DriveType.Removable or DriveType.Ram))
            throw Bad("Choose a path on a local drive.");
        var ancestors = new Stack<string>();
        for (string? current = full; current is not null; current = Path.GetDirectoryName(current))
            ancestors.Push(current);
        foreach (string current in ancestors)
            if ((File.GetAttributes(current) & RejectedAttributes) != 0)
                throw Bad("Linked or offline files and folders are not supported.");
        return full;
    }

    private const FileAttributes RejectedAttributes = FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Device;

    internal static bool IsArchivePath(string path)
    {
        string extension = Path.GetExtension(path);
        return extension.Equals(ArchiveExtension, StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(LegacyArchiveExtension, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsManifest(string name) =>
        name.Equals(ManifestName, StringComparison.OrdinalIgnoreCase) ||
        name.Equals(LegacyManifestName, StringComparison.OrdinalIgnoreCase);

    internal static MinionPackage Load(string source, bool folder)
    {
        string path = LocalPath(source);
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        int total = 0;
        void Add(string name, long length, Func<Stream> open)
        {
            bool manifest = IsManifest(name);
            if ((!manifest && (!FilePattern.IsMatch(name) || IsDevice(name))) ||
                files.Count >= MaxFiles || length <= 0 ||
                length > (manifest ? MaxManifest : MaxImageBytes) || length > MaxArchive - total || files.ContainsKey(name))
                throw Bad("Invalid package filename, duplicate, or size limit exceeded.");
            using var stream = open();
            var bytes = new byte[(int)length];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1) throw Bad("A package file changed size.");
            total += bytes.Length;
            files.Add(name.ToLowerInvariant(), bytes);
        }
        if (folder)
        {
            foreach (var item in new DirectoryInfo(path).EnumerateFileSystemInfos())
            {
                if (item is not FileInfo f || (f.Attributes & RejectedAttributes) != 0)
                    throw Bad("Companion folders must contain only regular PNG files and an optional companion.json (or legacy minion.json).");
                Add(f.Name, f.Length, () => File.OpenRead(LocalPath(f.FullName)));
            }
        }
        else
        {
            if (!IsArchivePath(path)) throw Bad("Choose a .tomo companion package or a legacy .minion package.");
            using var input = File.OpenRead(path);
            if (input.Length is <= 0 or > MaxArchive) throw Bad("Companion archives must be at most 32 MiB.");
            CheckZipEnd(input);
            using var zip = new ZipArchive(input, ZipArchiveMode.Read);
            if (zip.Entries.Count > MaxFiles) throw Bad("Too many files in this companion package.");
            foreach (var entry in zip.Entries)
            {
                uint attrs = unchecked((uint)entry.ExternalAttributes);
                uint kind = (attrs >> 16) & 0xF000;
                if (kind is not (0 or 0x8000) ||
                    (attrs & (uint)(RejectedAttributes | FileAttributes.Directory)) != 0)
                    throw Bad("Links and special entries are not supported.");
                Add(entry.FullName, entry.Length, entry.Open);
            }
        }
        return Build(files);
    }

    private static void CheckZipEnd(FileStream stream)
    {
        // This flat format uses ordinary single-disk ZIP, without an archive comment.
        // Bound the central directory before ZipArchive materializes its entry list.
        Span<byte> end = stackalloc byte[22];
        if (stream.Length < end.Length) throw Bad("Not a companion ZIP.");
        stream.Position = stream.Length - end.Length;
        stream.ReadExactly(end);
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(end[12..]);
        uint start = BinaryPrimitives.ReadUInt32LittleEndian(end[16..]);
        if (BinaryPrimitives.ReadUInt32LittleEndian(end) != 0x06054b50 ||
            BinaryPrimitives.ReadUInt32LittleEndian(end[4..]) != 0 ||
            BinaryPrimitives.ReadUInt16LittleEndian(end[8..]) != BinaryPrimitives.ReadUInt16LittleEndian(end[10..]) ||
            BinaryPrimitives.ReadUInt16LittleEndian(end[10..]) > MaxFiles || size > 65536 ||
            BinaryPrimitives.ReadUInt16LittleEndian(end[20..]) != 0 ||
            (long)start + size != stream.Length - end.Length)
            throw Bad("Unsupported companion ZIP structure.");
        stream.Position = 0;
    }

    private static bool IsDevice(string name)
    {
        string stem = Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
        return stem is "con" or "prn" or "aux" or "nul" ||
            (stem.Length == 4 && (stem.StartsWith("com", StringComparison.Ordinal) || stem.StartsWith("lpt", StringComparison.Ordinal))
                && char.IsAsciiDigit(stem[3]));
    }

    private static MinionPackage Build(Dictionary<string, byte[]> files)
    {
        if (!files.ContainsKey("idle.png")) throw Bad("This companion needs idle.png.");
        var mappings = new Dictionary<string, (string State, int Weight)>(StringComparer.OrdinalIgnoreCase)
        {
            ["idle.png"] = ("idle", 1)
        };
        double scale = 1, x = .5, y = 1;
        var behavior = MinionBehavior.Default;
        files.TryGetValue(ManifestName, out byte[]? json);
        if (files.TryGetValue(LegacyManifestName, out byte[]? legacy))
        {
            if (json is not null) throw Bad("Use only one manifest: companion.json or legacy minion.json.");
            json = legacy;
        }
        if (json is not null)
        {
            using var document = JsonDocument.Parse(json.AsMemory(), new JsonDocumentOptions { MaxDepth = 6 });
            var m = Fields(document.RootElement, "version", "scale", "anchorX", "anchorY", "poses", "behavior");
            if (m.TryGetValue("behavior", out var behaviorJson)) behavior = ReadBehavior(behaviorJson);
            if (!m.TryGetValue("version", out var v) || Number(v, 1, 1) != 1)
                throw Bad("The manifest must declare version 1.");
            if (m.TryGetValue("scale", out var s)) scale = Number(s, .25, 1);
            if (m.TryGetValue("anchorX", out var ax)) x = Number(ax, 0, 1);
            if (m.TryGetValue("anchorY", out var ay)) y = Number(ay, 0, 1);
            if (m.TryGetValue("poses", out var poses))
            {
                if (poses.ValueKind != JsonValueKind.Array || poses.GetArrayLength() > MaxFiles)
                    throw Bad("Expected a bounded array of poses.");
                var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var pose in poses.EnumerateArray())
                {
                    var p = Fields(pose, "file", "state", "weight");
                    string file = StringField(p, "file").ToLowerInvariant();
                    string state = StringField(p, "state");
                    if (!FilePattern.IsMatch(file) || !files.ContainsKey(file) || !named.Add(file) ||
                        !StatePattern.IsMatch(state) || (file == "idle.png" && state != "idle"))
                        throw Bad("Invalid or duplicate pose mapping.");
                    double weight = p.TryGetValue("weight", out var w) ? Number(w, 1, 100) : 1;
                    if (Math.Truncate(weight) != weight) throw Bad("Weights must be whole numbers.");
                    mappings[file] = (state, (int)weight);
                }
            }
        }
        foreach (string file in files.Keys.Where(f => PosePattern.IsMatch(f)))
        {
            string stem = file[..^4];
            int i = stem.LastIndexOf('-');
            if (i >= 0 && char.IsAsciiDigit(stem[i + 1])) stem = stem[..i];
            mappings.TryAdd(file, (stem, 1));
        }

        long pixels = 0;
        foreach (string file in mappings.Keys)
        {
            using var header = new MemoryStream(files[file], writable: false);
            var (width, height) = Pose.CheckHeader(header);
            pixels += (long)width * height;
            if (pixels > MaxPixels) throw Bad("Companion images exceed the combined 16 MP limit.");
        }
        var exported = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        if (json is not null) exported.Add(ManifestName, json);
        var output = new List<MinionVariant>();
        foreach (var (file, (state, weight)) in mappings.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            byte[] data = files[file];
            using var stream = new MemoryStream(data, writable: false);
            output.Add(new(state, file, weight, Pose.Load(stream)));
            exported.Add(file, data);
        }
        return new(exported, output.ToArray(), scale, x, y, files.Count - exported.Count, behavior);
    }

    internal StudioPose[] StudioPoses() => Variants.Select(v => new StudioPose(v.File, v.State, v.Weight, v.Image, exported[v.File])).ToArray();

    internal static StudioPose ImportStudioPose(string path, string file, string state)
    {
        using var input = File.OpenRead(LocalPath(path));
        if (input.Length is <= 0 or > MaxImageBytes) throw Bad("Choose a PNG under 12 MiB.");
        byte[] bytes = new byte[(int)input.Length];
        input.ReadExactly(bytes);
        if (input.ReadByte() != -1) throw Bad("The file changed while opening.");
        return new(file, state, 1, Pose.Load(new MemoryStream(bytes, writable: false)), bytes);
    }

    internal static StudioPose StockStudioPose()
    {
        using var png = Pose.StockPng();
        return new("idle.png", "idle", 1, Pose.Load(png), png.ToArray());
    }

    internal static MinionPackage FromStudio(StudioPose[] poses, double scale, double x, double y, MinionBehavior behavior)
    {
        if (poses.Length is <= 0 or >= MaxFiles || !behavior.Valid() ||
            poses.Sum(p => (long)p.Bytes.Length) > MaxArchive - MaxManifest)
            throw Bad("Studio images or behavior exceed the package limits.");
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in poses)
        {
            if (!FilePattern.IsMatch(p.File) || IsDevice(p.File) || !files.TryAdd(p.File, p.Bytes))
                throw Bad("Invalid Studio image name.");
        }
        static object Cue(MinionReply reply) => new { pose = reply.Pose, text = reply.Text };
        files[ManifestName] = JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = 1, scale, anchorX = x, anchorY = y,
            poses = poses.Select(p => new { file = p.File, state = p.State, weight = p.Weight }).ToArray(),
            behavior = new { routine = behavior.Routine, personality = behavior.Personality, click = Cue(behavior.Click), hover = Cue(behavior.Hover), test = Cue(behavior.Test) }
        }, new JsonSerializerOptions { WriteIndented = true });
        return Build(files);
    }

    private static MinionBehavior ReadBehavior(JsonElement json)
    {
        var fields = Fields(json, "routine", "personality", "click", "hover", "test");
        var defaults = MinionBehavior.Default;
        MinionReply Reply(string name, MinionReply fallback)
        {
            if (!fields.TryGetValue(name, out var item)) return fallback;
            var content = Fields(item, "pose", "text");
            return new(StringField(content, "pose"), StringField(content, "text"));
        }
        var result = new MinionBehavior(fields.ContainsKey("routine") ? StringField(fields, "routine") : defaults.Routine,
            Reply("click", defaults.Click), Reply("hover", defaults.Hover), Reply("test", defaults.Test),
            fields.ContainsKey("personality") ? StringField(fields, "personality") : "");
        if (!result.Valid()) throw Bad("Invalid personality, routine, pose, or plain-text reaction.");
        return result;
    }

    private static Dictionary<string, JsonElement> Fields(JsonElement item, params string[] allowed)
    {
        if (item.ValueKind != JsonValueKind.Object) throw Bad("Expected a manifest object.");
        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var prop in item.EnumerateObject())
            if (!allowed.Contains(prop.Name, StringComparer.Ordinal) || !fields.TryAdd(prop.Name, prop.Value))
                throw Bad("Unknown or duplicate manifest field.");
        return fields;
    }

    private static string StringField(Dictionary<string, JsonElement> fields, string key) =>
        fields.TryGetValue(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()! : throw Bad("Missing or invalid pose field.");

    private static double Number(JsonElement item, double lo, double hi) =>
        item.ValueKind == JsonValueKind.Number && item.TryGetDouble(out double n) && double.IsFinite(n) && n >= lo && n <= hi
            ? n : throw Bad("Manifest number is outside its supported range.");

    internal void Export(string destination)
    {
        if (!Path.GetExtension(destination).Equals(ArchiveExtension, StringComparison.OrdinalIgnoreCase))
            throw Bad("Use the .tomo extension.");
        string full = Path.GetFullPath(destination);
        string dir = LocalPath(Path.GetDirectoryName(full)!);
        string temp = Path.Combine(dir, ".tomohaven-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                foreach (var (name, data) in exported)
                {
                    var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
                    using var target = entry.Open();
                    target.Write(data);
                }
            if (new FileInfo(temp).Length > MaxArchive) throw Bad("Export exceeds the 32 MiB archive limit.");
            File.Move(temp, full, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static bool IsInputError(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException
        or JsonException or NotSupportedException or ArgumentException or FormatException or System.Runtime.InteropServices.COMException;
}

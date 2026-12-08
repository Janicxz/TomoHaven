using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace TomoHaven;

// The offline agenda contains only local dates and titles explicitly entered in Calendar settings.
internal sealed class LocalAgendaStore(string path)
{
    internal const int MaxEntries = 250;
    internal const int MaxTitleLength = 100;
    private const int MaxBytes = 256 * 1024;
    private sealed record FileFormat(int Version, AgendaDate[] Events);

    internal IReadOnlyList<AgendaDate> Read()
    {
        try
        {
            using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var buffer = new byte[MaxBytes + 1];
            int length = source.ReadAtLeast(buffer, buffer.Length, false);
            if (length > MaxBytes) throw new InvalidDataException("Local calendar is too large.");
            var document = JsonSerializer.Deserialize<FileFormat>(buffer.AsSpan(0, length));
            if (document?.Version != 1 || !Valid(document.Events))
                throw new InvalidDataException("Local calendar data is invalid.");
            return document.Events;
        }
        catch (FileNotFoundException) { return []; }
        catch (DirectoryNotFoundException) { return []; }
        catch (JsonException error) { throw new InvalidDataException("Local calendar data is invalid.", error); }
    }

    internal void Save(IReadOnlyList<AgendaDate> entries)
    {
        var items = entries.ToArray();
        if (!Valid(items)) throw new InvalidDataException("Each local event needs a valid date and title.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, new FileFormat(1, items));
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

    private static bool Valid(AgendaDate[]? items) => items is { Length: <= MaxEntries } &&
        items.All(e => e?.Title is { Length: > 0 and <= MaxTitleLength } && e.Title.Trim() == e.Title &&
            !e.Title.Any(char.IsControl) && e.First.Year >= 1900 && e.LastInclusive.Year <= 2099 &&
            e.First <= e.LastInclusive) && items.Distinct().Count() == items.Length;
}

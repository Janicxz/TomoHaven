using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TomoHaven;

internal static class Pose
{
    private static readonly byte[] Signature = [137, 80, 78, 71, 13, 10, 26, 10];
    internal static (uint Width, uint Height) CheckHeader(Stream stream)
    {
        // Check the header before handing bytes to WIC. No archive or external fetch in M0.
        const int maxFile = 12 * 1024 * 1024;
        if (!stream.CanSeek || stream.Length is < 24 or > maxFile)
            throw new InvalidDataException("Choose a PNG under 12 MiB.");
        Span<byte> header = stackalloc byte[24];
        stream.ReadExactly(header);
        if (!header[..8].SequenceEqual(Signature)
            || System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(header[8..12]) != 13
            || !header[12..16].SequenceEqual("IHDR"u8))
            throw new InvalidDataException("The selected file is not a PNG.");
        uint w = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(header[16..20]);
        uint h = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(header[20..24]);
        if (w is 0 or > 4096 || h is 0 or > 4096 || (ulong)w * h > 8_000_000)
            throw new InvalidDataException("PNG dimensions exceed the limit (4096 per side, 8 MP).");
        stream.Position = 0;
        return (w, h);
    }

    internal static BitmapSource Load(Stream stream)
    {
        var (w, h) = CheckHeader(stream);
        var image = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        if (image.PixelWidth != w || image.PixelHeight != h)
            throw new InvalidDataException("Decoded PNG dimensions do not match its header.");
        image.Freeze();
        return image;
    }

    internal static MemoryStream StockPng()
    {
        string[] pixels = [
            "..##......##..", ".####....####.", ".############.", "##############",
            "###.######.###", "###.######.###", "##############", "######..######",
            ".############.", "..####..####.."
        ];
        byte[] bytes = new byte[14 * 10 * 4];
        for (int y = 0; y < 10; y++)
        for (int x = 0; x < 14; x++)
        {
            if (pixels[y][x] != '#') continue;
            int i = (y * 14 + x) * 4;
            bytes[i] = 160; bytes[i+1] = 216; bytes[i+2] = 89; bytes[i+3] = 255;
        }
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(14, 10, 96, 96, PixelFormats.Bgra32, null, bytes, 56)));
        var stream = new MemoryStream();
        png.Save(stream);
        stream.Position = 0;
        return stream;
    }
}

internal sealed class Reaction
{
    private DateTimeOffset expires = DateTimeOffset.MinValue;
    internal bool Active(DateTimeOffset now) => now < expires;
    internal void Trigger(DateTimeOffset now) => expires = now.AddSeconds(3);
}

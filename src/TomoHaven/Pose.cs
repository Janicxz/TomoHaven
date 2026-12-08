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
        // Original pixel art: stealth cat with an olive bandanna and a plain eyepatch.
        string[] pixels = [
            "....KKK...................KK........",
            "...KKFKK.................KKKK.......",
            "...KFFFKK...............KKEFK.......",
            "...KFEFFKK.............KKFEEKK......",
            "...KFEEFFKK...........KKFEEEFK......",
            "...KFEEEFFKK....KKKKKKKFFEEESK......",
            "....KFEEEFFFKKKKFFFFFFFFEEEESK......",
            "....KFEEEFFFFFFFFFFFFFFFFFEESK......",
            "....KFEFFFFKKKKKKKKKKKKKKKFSSK......",
            "....KFFKKKKKGHHHHHHHHHHHHHGKKK......",
            "...KKKKGHHHHHHHHHGGGGGGGGGGGGKKKKK..",
            "...KGHHHHHHHGGGGGGGGGGGGGGGGGGHHHGK.",
            "...KGGGGGGGGKKGKKKKKKKKKKKKKKGGKKKKK",
            "...KGGGGKKKKKKKKLLLLLLLLLLKKKGKK....",
            "...KKKKKLLLKKKKKKKKKLLLLLLFSKKGKK...",
            "...KLLLLLKPPPPKKKLLLLKKKKKFSSKKGGGK.",
            "...KLLLLKPQQQPPKLLLLKAAAKKKSSSKKGGGK",
            "...KLLLLKPPPPPPKLLLLKAWWKAKSSSSKKKGK",
            "...KKLLLKPPPPPPLLLLLKAAAKAKSMMSK.KK.",
            "....KMLLKPPPPPKLLLLLKAAAKKSMMSK.KKK.",
            "....KFLLLKKKKKLNNNNLLKKKKSMMSSKKKSK.",
            ".....KFMMMMMMLLLNNLLLLLMMMMSSK.KKSK.",
            "......KFMMMMMMLLKKLLLMMMMMSSK..KKSK.",
            ".......KKKFMMMKKMKKKMMMMSSSK...KKSK.",
            "........SKKKFFFSSSSSSSSSKKK....KKSK.",
            ".......KSFFFKKKKKKKKKKKFSKSKK.KKKSK.",
            "......KSSFFFLLLFFFLLLFFSSSSSKKKKSK..",
            "......KSSSSFLLLFFFLLLLFSSSSSSSSSSK..",
            "......KSSSSFLLFSFFLLLSSSSSSSSSSSK...",
            ".......KKKKFFFSSSFFFSSKKKKKKKKKK....",
            "...........KKSSSSSSSSKK.............",
            "............KKKKKKKKKK.............."
        ];
        int width = pixels[0].Length, height = pixels.Length, stride = width * 4;
        byte[] bytes = new byte[height * stride];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            uint color = pixels[y][x] switch
            {
                'K' => 0xFF181920,
                'S' => 0xFF494A59,
                'F' => 0xFF6A6C7C,
                'L' => 0xFF8D909D,
                'E' => 0xFFA66F76,
                'G' => 0xFF5C7148,
                'H' => 0xFF9DAD68,
                'P' => 0xFF24272D,
                'Q' => 0xFF4C515B,
                'A' => 0xFFF4B540,
                'W' => 0xFFFFF4C6,
                'M' => 0xFFB4B4B9,
                'N' => 0xFF9B5867,
                _ => 0u
            };
            // The ARGB integer gives BGRA bytes when written little-endian.
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(y * stride + x * 4, 4), color);
        }
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, bytes, stride)));
        var stream = new MemoryStream();
        png.Save(stream);
        stream.Position = 0;
        return stream;
    }
}

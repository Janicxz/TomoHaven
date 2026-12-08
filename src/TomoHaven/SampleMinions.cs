using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TomoHaven;

internal static class SampleMinions
{
    internal static int Write(string folder)
    {
        try
        {
            folder = MinionPackage.LocalPath(folder);
            var cat = MinionPackage.FromStudio([MinionPackage.StockStudioPose()], 1, .5, 1, MinionBehavior.Default);
            var toaster = MinionPackage.FromStudio([Toaster(false), Toaster(true)], .85, .5, 1,
                new("idle", new("happy", "My crumb tray is classified."), new("idle", ""),
                    new("happy", "Thermal systems nominal. Usually."), "Dry-witted toaster with suspiciously classified crumbs."));
            Save("Stock-Cat.tomo", cat);
            Save("Sentient-Toaster.tomo", toaster);
            return 0;

            void Save(string name, MinionPackage package)
            {
                string path = Path.Combine(folder, name);
                package.Export(path);
                var reopened = MinionPackage.Load(path, folder: false);
                if (reopened.Behavior != package.Behavior || reopened.Variants.Length != package.Variants.Length)
                    throw new InvalidDataException("Generated sample did not round-trip.");
            }
        }
        catch (Exception ex) when (MinionPackage.IsInputError(ex)) { return 1; }
    }

    private static StudioPose Toaster(bool happy)
    {
        string[] pixels = [
            ".....####.....", "....######....", "..##########..", ".############.",
            "###o######o###", "##############", "####......####", ".############.",
            "...##....##...", "...###..###..."
        ];
        byte[] raw = new byte[14 * 10 * 4];
        for (int y = 0; y < 10; y++)
        for (int x = 0; x < 14; x++)
        {
            char pixel = pixels[y][x];
            if (pixel == '.') continue;
            bool light = pixel == 'o';
            int p = (14 * y + x) * 4;
            raw[p] = light ? (byte)(happy ? 135 : 235) : (byte)178;
            raw[p+1] = light ? (byte)(happy ? 245 : 98) : (byte)151;
            raw[p+2] = light ? (byte)(happy ? 149 : 198) : (byte)173;
            raw[p+3] = 255;
        }

        using var buffer = new MemoryStream();
        var image = BitmapSource.Create(14, 10, 96, 96, PixelFormats.Bgra32, null, raw, 56);
        image.Freeze();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        encoder.Save(buffer);
        return new(happy ? "happy.png" : "idle.png", happy ? "happy" : "idle", 1, image, buffer.ToArray());
    }
}

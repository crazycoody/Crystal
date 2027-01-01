// SPDX-License-Identifier: MIT
using System.IO.Compression;

// Temporary v2 library frames with distinct colours for checking original
// control placement and rendering without distributing any game artwork.
internal static class InventoryLibraries
{
    internal static void Write()
    {
        Directory.CreateDirectory("Data");
        Frames("Title", 51, (196,315,235), (504,264,450), (0,80,18), (743,72,23),
            (744,72,23), (745,72,23), (746,72,23), (483,42,23), (113,30,23));
        Frames("Prguse", 82, (24,80,8), (340,250,280), (238,200,108),
            (1932,240,40), (1944,40,240), (586,386,344), (2443,370,264));
        Frames("Prguse2", 97, (360,18,18), (366,18,18));
        Frames("Items", 132, (0,12,12));
        Frames("MagIcon2", 160, (0,16,16));
    }

    private static void Frames(string name, byte red, params (int Index, short Width, short Height)[] frames)
    {
        using var writer = new BinaryWriter(File.Create(Path.Combine("Data", name + ".Lib")));
        writer.Write(2);
        int count = frames.Max(frame => frame.Index) + 1;
        writer.Write(count);
        writer.Write(new byte[4 * count]);
        foreach (var (index, width, height) in frames)
        {
            int offset = (int)writer.BaseStream.Length;
            writer.BaseStream.Position = 8 + 4 * index;
            writer.Write(offset);
            writer.BaseStream.Position = offset;
            writer.Write(width);
            writer.Write(height);
            writer.Write(new byte[9]); // offsets, shadow and flags
            using var plane = new MemoryStream();
            var pixels = new byte[width * height * 4];
            for (int i = 0; i < pixels.Length; i += 4)
            {
                pixels[i + 2] = red;
                pixels[i + 3] = 255;
            }
            using (var gzip = new GZipStream(plane, CompressionLevel.Fastest, true)) gzip.Write(pixels);
            writer.Write((int)plane.Length);
            writer.Write(plane.ToArray());
        }
    }
}

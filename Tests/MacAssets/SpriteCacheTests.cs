// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.IO.Compression;
using Client;
using Client.MirGraphics;

internal static class SpriteCacheTests
{
    internal static void Run(Action<bool, string> check, TempAssets directory, bool stress)
    {
        var cache = DXManager.TextureList;
        check(cache.Count == 0 && cache.Bytes == 0, "Shutdown freed all sprite bytes.");
        DXManager.Resize(160, 120);
        try
        {
            const int unit = 16 * 16 * 4;
            directory.Library("Eviction", 2, 16, 16, 0, 1);
            var lib = new MLibrary(Path.Combine(directory.Root, "Data", "Eviction.Lib"));
            var masked = new MLibrary(Path.Combine(directory.Root, "Masked.Lib"));
            check(lib.CanDraw(0) && lib.CanDraw(1) && masked.CanDraw(0), "Load pressure fixtures.");
            var initial = cache.ToArray();
            long both = (7 * 4 + 8 * 2) * 4;
            check(cache.Bytes == 2 * unit + both && cache.PeakBytes == cache.Bytes, "Count both sprite planes exactly once.");
            cache.EndFrame(unit);
            check(cache.Count == 3, "Never discard the current frame.");
            check(lib.VisiblePixel(0, Point.Empty, true), "Picking keeps a sprite hot.");
            cache.EndFrame(unit + both);
            check(cache.Count == 2 && initial[0].TextureValid && !initial[1].TextureValid &&
                initial[2].TextureValid && cache.Bytes == unit + both, "Evict the least recently used frame.");
            var mask = initial[2].MaskImage;
            cache.EndFrame(unit);
            check(mask.Disposed && !initial[2].TextureValid && cache.Bytes == unit && cache.Evictions == 2,
                "Release both planes on budget eviction.");
            check(masked.MaskHit(0, new Point(6,-1)) && cache.Bytes == unit + both,
                "Recreate the mask on a hit test after eviction.");
            initial[2].DisposeTexture();
            initial[2].DisposeTexture();
            check(cache.Bytes == unit && cache.Count == 1, "Double dispose is idempotent.");
            check(lib.CanDraw(1) && cache.Bytes == 2 * unit && initial[1].TextureValid,
                "Rehydrate an evicted sprite without duplicating its metadata.");
            cache.EndFrame(0);
            check(cache.Count == 1 && cache.Bytes == unit, "Prior frame released.");
            cache.EndFrame(0);
            check(cache.Bytes == 0 && cache.Count == 0, "All inactive frames released.");
            int bottom = Settings.ScreenHeight + 16;
            lib.DrawUp(0, 1, bottom);
            lib.DrawUpBlend(1, new Point(1, bottom));
            lib.DrawBlend(0, new Point(-16, 1), Color.White);
            check(cache.Count == 0, "Fully clipped map layers remain unloaded.");
            lib.DrawUp(0, 1, bottom - 1);
            lib.DrawUpBlend(1, new Point(1, bottom - 1));
            check(cache.Count == 2, "Keep the last visible row of bottom-aligned map layers.");
            cache.EndFrame();
            lib.DrawUp(0, 1, bottom);
            lib.DrawBlend(1, new Point(-16, 1), Color.White);
            cache.EndFrame(0);
            check(cache.Count == 0, "Offscreen layers no longer pin textures.");
            if (stress) Stress(check, directory);
        }
        finally { DXManager.Dispose(); }
    }

    private static void Stress(Action<bool,string> check, TempAssets directory)
    {
        // Many frame slots reference the same synthetic, compressed block on disk.
        // Each distinct slot is independently decoded through MLibrary.ImageAt.
        const int frames = 160, side = 1024, size = side * side * 4;
        var path = Path.Combine(directory.Root, "Stream.Lib");
        using (var writer = new BinaryWriter(File.Create(path)))
        {
            writer.Write(2);
            writer.Write(frames);
            for (int i = 0; i < frames; i++) writer.Write(8 + 4 * frames);
            writer.Write((short)side);
            writer.Write((short)side);
            writer.Write(new byte[9]);
            using var block = new MemoryStream();
            using (var gzip = new GZipStream(block, CompressionLevel.Fastest, true))
                gzip.Write(new byte[size]);
            writer.Write((int)block.Length);
            writer.Write(block.ToArray());
        }
        var sprites = new MLibrary(path);
        long before = DXManager.TextureList.Evictions;
        var cache = DXManager.TextureList;
        for (int i = 0; i < frames; i++)
        {
            check(sprites.CanDraw(i), $"Decode stress frame {i}.");
            cache.EndFrame();
            check(cache.Bytes <= SpriteCache.DefaultBudget, $"Exceeded budget after frame {i}.");
        }
        check(cache.Bytes == SpriteCache.DefaultBudget && cache.Count == SpriteCache.DefaultBudget / size,
            "Native bitmaps plateau at the configured budget.");
        check(cache.PeakBytes <= SpriteCache.DefaultBudget + size, "Peak held at most one new frame over budget.");
        Console.WriteLine($"CACHE_STRESS decoded={frames * size} resident={cache.Bytes} peak={cache.PeakBytes} evictions={cache.Evictions - before}");
    }
}

// SPDX-License-Identifier: MIT
using System.Collections;

namespace Client.MirGraphics;

// Owned by the render thread. Index preload and patch validation do not register
// images. One entry owns both the color bitmap and the optional tint mask.
internal sealed class SpriteCache : IReadOnlyCollection<MImage>
{
    private readonly LinkedList<MImage> byUse = new();
    private long frame;
    internal const long DefaultBudget = 256L * 1024 * 1024;
    internal long Bytes { get; private set; }
    internal long PeakBytes { get; private set; }
    internal long Evictions { get; private set; }
    public int Count => byUse.Count;
    public IEnumerator<MImage> GetEnumerator() => byUse.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    internal void Add(MImage image)
    {
        image.CacheNode = byUse.AddLast(image);
        image.CacheFrame = frame;
        image.CacheBytes = image.Image.Bitmap.ByteCount + (image.MaskImage?.Bitmap.ByteCount ?? 0);
        Bytes += image.CacheBytes;
        PeakBytes = Math.Max(PeakBytes, Bytes);
    }

    internal void Remove(MImage image)
    {
        if (image.CacheNode == null) return;
        byUse.Remove(image.CacheNode);
        image.CacheNode = null;
        Bytes -= image.CacheBytes;
        image.CacheBytes = 0;
    }

    internal void Touch(MImage image)
    {
        // Multiple draws and hit tests in one frame need only one promotion.
        if (image.CacheFrame == frame) return;
        image.CacheFrame = frame;
        image.CleanTime = CMain.Time + Settings.CleanDelay;
        byUse.Remove(image.CacheNode);
        byUse.AddLast(image.CacheNode);
    }

    internal void EndFrame(long budget = DefaultBudget)
    {
        // Always retain the current working set, even if a single scene is
        // larger than the budget. Trimming inside Draw could invalidate a
        // pointer used for picking and cause a decode loop on every frame.
        while (Bytes > budget && byUse.First is { Value: var oldest } && oldest.CacheFrame != frame)
        {
            oldest.DisposeTexture();
            Evictions++;
        }
        frame++;
    }

    internal void Expire(long now)
    {
        while (byUse.First is { Value: var oldest } && oldest.CleanTime < now)
            oldest.DisposeTexture();
    }

    internal void Clear()
    {
        while (byUse.First != null) byUse.First.Value.DisposeTexture();
        PeakBytes = Evictions = frame = 0;
    }
}

public sealed partial class MImage
{
    internal LinkedListNode<MImage> CacheNode;
    internal long CacheFrame;
    internal int CacheBytes;
}

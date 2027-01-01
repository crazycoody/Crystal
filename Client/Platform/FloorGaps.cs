// SPDX-License-Identifier: MIT
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using SkiaSharp;

namespace Client;

// The original floor pass anchors a back image on every even cell. Clip the
// underlay to missing anchors only. In particular, do not show procedural
// artwork through transparent pixels of an available frame.
internal sealed class FloorGaps : IDisposable
{
    const int Width = 2 * MapControl.CellWidth, Height = 2 * MapControl.CellHeight;
    readonly SKPath missing = new();
    public void Dispose() => missing.Dispose();

    // Caller saves and restores the canvas. Returns false for a complete view.
    internal bool Clip(SKCanvas canvas, CellInfo[,] cells, Point origin, int width, int height)
    {
        missing.Rewind();
        int startX = Math.Max(0, -origin.X / Width);
        int startY = Math.Max(1, -origin.Y / Height); // DrawFloor skips row zero.
        int endX = Math.Min((cells.GetLength(0) + 1) / 2, (width - origin.X + Width - 1) / Width);
        int endY = Math.Min((cells.GetLength(1) + 1) / 2, (height - origin.Y + Height - 1) / Height);

        bool hasGround = false;
        for (int y = startY; y < endY; y++)
        {
            int top = origin.Y + y * Height;
            int run = -1;
            for (int x = startX; x < endX; x++)
            {
                var cell = cells[x * 2, y * 2];
                int frame = (cell.BackImage & 0x1fffffff) - 1;
                // An absent reference can intentionally expose a backdrop.
                bool referenced = frame >= 0 && cell.BackIndex != -1;
                hasGround |= referenced;
                if (referenced && !Libraries.MapLibrary(cell.BackIndex).CanDraw(frame))
                {
                    if (run < 0) run = x;
                    continue;
                }
                if (run < 0) continue;
                missing.AddRect(new SKRect(origin.X + run * Width, top, origin.X + x * Width, top + Height));
                run = -1;
            }
            if (run >= 0)
                missing.AddRect(new SKRect(origin.X + run * Width, top, origin.X + endX * Width, top + Height));
        }
        if (!hasGround)
            return RoomGaps(canvas, cells, origin, width, height);
        if (missing.IsEmpty) return false;
        canvas.ClipPath(missing, SKClipOperation.Intersect, antialias: false);
        return true;
    }

    // Shop interiors can be built entirely from Objects.Lib. In that case
    // there is no 2x2 base to check. Leave their intentional voids transparent
    // when all referenced sprites are available.
    private bool RoomGaps(SKCanvas canvas, CellInfo[,] cells, Point origin, int width, int height)
    {
        const int w = MapControl.CellWidth, h = MapControl.CellHeight;
        int endX = Math.Min(cells.GetLength(0), (width - origin.X + w - 1) / w);
        int endY = Math.Min(cells.GetLength(1), (height - origin.Y + h - 1) / h);
        bool anyImage = false;
        for (int y = Math.Max(1, -origin.Y / h); y < endY; y++)
        for (int x = Math.Max(0, -origin.X / w); x < endX; x++)
        {
            var cell = cells[x,y];
            int front = (cell.FrontImage & 0x7fff) - 1;
            bool hasFront = front >= 0 && cell.FrontIndex != -1;
            bool hasMiddle = cell.MiddleImage > 0 && cell.MiddleIndex != -1;
            if (!hasFront && !hasMiddle) continue;
            if ((hasMiddle && Libraries.MapLibrary(cell.MiddleIndex).CanDraw(cell.MiddleImage - 1)) ||
                (hasFront && Libraries.MapLibrary(cell.FrontIndex).CanDraw(front)))
            {
                anyImage = true;
                continue;
            }
            missing.AddRect(SKRect.Create(origin.X + x * w, origin.Y + y * h, w, h));
        }
        if (missing.IsEmpty) return false;
        if (anyImage) canvas.ClipPath(missing, SKClipOperation.Intersect, antialias: false);
        return true;
    }
}

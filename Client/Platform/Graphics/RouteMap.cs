// SPDX-License-Identifier: MIT
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using SkiaSharp;

namespace Client.Platform.Graphics;

// Some Jev interiors have neither BigMap nor MiniMap. Use the current
// terrain only, never actors, hidden connections or an adjacent map.
internal static class RouteMap
{
    private static SKBitmap floor;
    private static WeakReference<CellInfo[,]> source;

    internal static void Clear()
    {
        floor?.Dispose();
        floor = null;
        source = null;
    }

    internal static SKBitmap Plan(MapControl map)
    {
        if (map.M2CellInfo == null || map.Width < 1 || map.Height < 1) return null;
        if (source != null && source.TryGetTarget(out var cells) && cells == map.M2CellInfo) return floor;
        Clear();
        var bitmap = new SKBitmap(map.Width, map.Height);
        var data = new SKColor[map.Width * map.Height];
        for (int y = 0, i = 0; y < map.Height; y++)
        for (int x = 0; x < map.Width; x++, i++)
        {
            var p = new Point(x,y);
            if (map.TerrainOpen(p))
                data[i] = map.M2CellInfo[x,y].DoorIndex != 0 ? new SKColor(0xffe9bd7a) :
                    new SKColor((x+y)%2 == 0 ? 0xff456164 : 0xff415e60);
            else if (map.TerrainOpen(new(x-1,y)) || map.TerrainOpen(new(x+1,y)) ||
                     map.TerrainOpen(new(x,y-1)) || map.TerrainOpen(new(x,y+1)))
                data[i] = new SKColor(0xff87958a);
            else data[i] = new SKColor(0xff142a34);
        }
        bitmap.Pixels = data;
        source = new(map.M2CellInfo);
        return floor = bitmap;
    }

    internal static bool Coordinates(string query, out Point target)
    {
        target = Point.Empty;
        var parts = query.Trim().Trim('(',')','（','）').Split(new[] { ',', '，', ' ', '、' },
            StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 || !int.TryParse(parts[0], out int x) || !int.TryParse(parts[1], out int y)) return false;
        target = new Point(x, y);
        return true;
    }

    internal static bool Navigate(BigMapDialog dialog, Point target, bool adjacent = false)
    {
        var map = GameScene.Scene.MapControl;
        var origin = GameScene.User.CurrentLocation;
        if (dialog.CurrentRecord?.Index != map.Index || !map.InBounds(target)) return false;
        List<Node> path;
        if (adjacent)
        {
            path = null;
            foreach (var spot in Enum.GetValues<MirDirection>().Select(d => Functions.PointMove(target, d, 1))
                .OrderBy(p => Math.Max(Math.Abs(p.X-origin.X), Math.Abs(p.Y-origin.Y))))
            {
                path = map.PathFinder.FindPath(origin, spot);
                if (path != null) break;
            }
        }
        else path = map.PathFinder.FindPath(origin, target);
        if (path == null) return false;
        MapControl.AutoRun = false;
        MapObject.TargetObjectID = 0;
        map.CurrentPath = path;
        map.AutoPath = true;
        return true;
    }

    internal static void DrawPath(MapControl map, Rectangle rect, float scaleX, float scaleY)
    {
        if (!map.AutoPath || map.CurrentPath is not { Count: > 0 } route) return;
        SKPoint Center(Point p) => new(rect.X + (p.X+.5f)*scaleX, rect.Y + (p.Y+.5f)*scaleY);
        var canvas = DXManager.Device.Canvas;
        using var trail = new SKPath();
        using var brush = new SKPaint { Color = new SKColor(0xff0b2027), IsAntialias = true,
            Style = SKPaintStyle.Stroke, StrokeWidth = 4, StrokeJoin = SKStrokeJoin.Round };
        trail.MoveTo(Center(GameScene.User.CurrentLocation));
        foreach (var n in route) trail.LineTo(Center(n.Location));
        canvas.DrawPath(trail, brush);
        brush.Color = new SKColor(DialogArt.Ice);
        brush.StrokeWidth = 2;
        canvas.DrawPath(trail, brush);
        var end = Center(route[^1].Location);
        canvas.DrawCircle(end.X,end.Y,6,brush);
    }
}

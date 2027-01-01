// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirGraphics;
using Client.MirScenes;
using SkiaSharp;
using static System.Math;

namespace Client.Platform.Graphics;

// Draw into the active MirScene texture, keeping the real controls, event handlers
// and user inventory as the only source of input and state.
internal static class DialogArt
{
    internal const uint Ink = 0xf70a171d, Gold = 0xfff4d49d, Ice = 0xff75ead9,
        Text = 0xfff4f2e7, Muted = 0xffa7bdc3, Edge = 0xff436364, Well = 0xff13272e,
        Danger = 0xffef9575;
    private static SKCanvas Canvas => DXManager.Device.Canvas;
    private static SKPaint pen;
    private static SKTypeface font;
    private static readonly Dictionary<int, SKBitmap> Icons = new();
    private static int mapId = -1;
    private static SKBitmap map;

    internal static void Clear()
    {
        RouteMap.Clear();
        foreach (var image in Icons.Values) image?.Dispose();
        Icons.Clear();
        map?.Dispose();
        map = null;
        mapId = -1;
        pen?.Dispose();
        pen = null;
        font?.Dispose();
        font = null;
    }

    private static SKPaint Paint(uint color, float stroke = 0)
    {
        pen ??= new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.Low };
        pen.Color = color;
        pen.Style = stroke > 0 ? SKPaintStyle.Stroke : SKPaintStyle.Fill;
        pen.StrokeWidth = stroke;
        return pen;
    }

    internal static void Box(float x, float y, float w, float h, uint color, float radius = 4, float stroke = 0)
    {
        Canvas.DrawRoundRect(SKRect.Create(x,y,w,h), radius,radius,Paint(color,stroke));
    }

    internal static void Label(string text, float x, float y, float size, uint color, bool center = false,
        float maxWidth = 0)
    {
        var paint = Paint(color);
        paint.Typeface = font ??= SKFontManager.Default.MatchCharacter('晶') ?? SKTypeface.Default;
        paint.TextSize = size;
        if (maxWidth > 0 && !string.IsNullOrEmpty(text))
        {
            float width = paint.MeasureText(text);
            if (width > maxWidth) paint.TextSize *= maxWidth / width;
        }
        paint.TextAlign = center ? SKTextAlign.Center : SKTextAlign.Left;
        Canvas.DrawText(text ?? "", x, y, paint);
    }

    internal static void Panel(MirControl control)
    {
        var r = control.DisplayRectangle;
        Box(r.X+1, r.Y+4, r.Width, r.Height, 0x4a000000, 10);
        Box(r.X, r.Y, r.Width, r.Height, Ink, 9);
        Box(r.X+.5f, r.Y+.5f, r.Width-1, r.Height-1, Edge, 9,1);
    }

    internal static void Setup(MirImageControl control, int width, int height)
    {
        control.AutoSize = false;
        control.DrawImage = false;
        control.Size = new Size(width, height);
    }

    internal static void Button(MirButton button, int x, int y, int w, int h, string text,
        Func<bool> selected = null, uint accent = Ice)
    {
        Setup(button, w, h);
        button.Location = new Point(x, y);
        button.BeforeDraw += (_, _) =>
        {
            var r = button.DisplayRectangle;
            bool active = selected?.Invoke() == true || (button.Enabled && MirControl.MouseControl == button);
            Box(r.X,r.Y,w,h, active ? 0xff23494b : Well);
            if (active) Box(r.X+.5f,r.Y+.5f,w-1,h-1,accent,4,1);
            float cx = r.X+w*.5f, cy = r.Y+h*.5f;
            uint color = !button.Enabled ? 0xff72868a : active ? accent : Text;
            // Symbol coverage differs between CJK system fonts.
            var stroke = Paint(color,1.5f);
            void Line(float x1, float y1, float x2, float y2) =>
                Canvas.DrawLine(cx+x1,cy+y1,cx+x2,cy+y2,stroke);
            switch (text)
            {
                case "×":
                    Line(-4,-4,4,4);
                    Line(-4,4,4,-4);
                    break;
                case "↻":
                    Canvas.DrawArc(SKRect.Create(cx-5,cy-5,10,10),0,315,false,stroke);
                    Line(4,-7,4,-3);
                    Line(4,-3,0,-3);
                    break;
                case "▲":
                case "▼":
                    int delta = text == "▲" ? 2 : -2;
                    Line(-4,delta,0,-delta);
                    Line(0,-delta,4,delta);
                    break;
                case "≡":
                    for (int dy=-3;dy<=3;dy+=3) Line(-4,dy,4,dy);
                    break;
                default:
                    Label(text,cx,cy+4,h < 20 ? 11 : 13,color,true);
                    break;
            }
        };
    }

    private static SKBitmap Preview(string group, int id, int maxDimension)
    {
        if (Program.Database == null || id < 0) return null;
        string path = Path.Combine(Program.Database, "Envir", "Previews", group, id + ".bmp");
        if (!File.Exists(path)) return null;
        try
        {
            using var codec = SKCodec.Create(path);
            if (codec == null || codec.Info.Width > maxDimension || codec.Info.Height > maxDimension) return null;
            return SKBitmap.Decode(codec);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static SKBitmap MapPreview(int id)
    {
        if (mapId == id) return map;
        map?.Dispose();
        mapId = id;
        return map = Preview("Minimaps", id, 4096);
    }

    internal static SKBitmap Icon(int id)
    {
        if (Icons.TryGetValue(id, out var icon)) return icon;
        if (Icons.Count >= 512)
        {
            var first = Icons.First();
            first.Value?.Dispose();
            Icons.Remove(first.Key);
        }
        using var source = Preview("Items", id, 256);
        if (source != null)
        {
            // Database BMPs use a black colour key. Copy to premultiplied RGBA
            // because the source decoder may treat the alpha byte as unused.
            var pixels = source.Pixels;
            for (int i = 0; i < pixels.Length; i++)
                if (pixels[i] == SKColors.Black) pixels[i] = SKColors.Transparent;
            icon = new SKBitmap(source.Width, source.Height) { Pixels = pixels };
        }
        return Icons[id] = icon;
    }

    internal static void Cursor(int id, Point point)
    {
        DrawIcon(id, new Rectangle(point.X-20,point.Y-20,40,40), false);
    }

    private static void DrawIcon(int id, Rectangle r, bool dimmed)
    {
        if (Icon(id) is not { } icon)
        {
            Label(id.ToString(),r.X+r.Width/2f,r.Y+r.Height/2f+4,10,Gold,true);
            return;
        }
        float scale = Min(1, Min((r.Width-3f)/icon.Width, (r.Height-3f)/icon.Height));
        float w = icon.Width*scale, h = icon.Height*scale;
        Canvas.DrawBitmap(icon, SKRect.Create(r.X + (r.Width-w)/2, r.Y + (r.Height-h)/2, w,h),
            Paint(dimmed ? 0x60ffffff : 0xffffffff));
    }

    internal static void Slot(MirItemCell cell)
    {
        var r = cell.DisplayRectangle;
        bool hovered = MirControl.MouseControl == cell;
        Box(r.X,r.Y,r.Width,r.Height,hovered ? 0xff244044 : Well);
        Box(r.X+.5f,r.Y+.5f,r.Width-1,r.Height-1,
            GameScene.SelectedCell == cell ? Gold : hovered ? Ice : 0xff2c464b,4,1);
    }

    internal static void Cell(MirItemCell cell)
    {
        var item = cell.Item ?? cell.ShadowItem;
        if (item == null) return;
        var r = cell.DisplayRectangle;
        DrawIcon(item.Image,r,GameScene.SelectedCell == cell || cell.Locked || cell.Item == null);
        if (item.SealedInfo?.ExpiryDate > CMain.Now)
            Label("封",r.X+2,r.Y+13,10,Danger);
    }

    internal static void DrawMap(SKBitmap bitmap, Rectangle r)
    {
        Canvas.DrawBitmap(bitmap, SKRect.Create(r.X,r.Y,r.Width,r.Height), Paint(0xffffffff));
    }

    internal static void Marker(Point p, float radius, uint color)
    {
        Canvas.DrawCircle(p.X,p.Y,radius+1,Paint(Ink));
        Canvas.DrawCircle(p.X,p.Y,radius,Paint(color));
    }
}

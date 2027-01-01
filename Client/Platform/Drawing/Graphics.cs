// SPDX-License-Identifier: MIT
using System.Drawing;
using SkiaSharp;

namespace Client.Platform.Drawing;

public enum SmoothingMode { None, AntiAlias }
public enum TextRenderingHint { AntiAliasGridFit }
public enum CompositingQuality { HighQuality }
public enum InterpolationMode { NearestNeighbor }
public enum PixelOffsetMode { HighQuality }

internal static class ColorExtensions
{
    public static SKColor ToSkia(this Color color) => new(color.R, color.G, color.B, color.A);
}

public abstract class Brush : IDisposable
{
    internal abstract SKPaint CreatePaint();
    public virtual void Dispose() { }
}

public sealed class SolidBrush(Color color) : Brush
{
    public Color Color { get; } = color;
    internal override SKPaint CreatePaint() => new() { Color = Color.ToSkia() };
}

public static class Brushes
{
    public static SolidBrush White { get; } = new(Color.White);
    public static SolidBrush Black { get; } = new(Color.Black);
}

public sealed class LinearGradientBrush(Point start, Point end, Color first, Color last) : Brush
{
    private readonly SKShader _shader = SKShader.CreateLinearGradient(
        new SKPoint(start.X, start.Y), new SKPoint(end.X, end.Y),
        [first.ToSkia(), last.ToSkia()], SKShaderTileMode.Clamp);

    internal override SKPaint CreatePaint() => new() { Shader = _shader };
    public override void Dispose() => _shader.Dispose();
}

public sealed class Pen(Color color, float width = 1) : IDisposable
{
    internal SKPaint Stroke { get; } = new()
    {
        Style = SKPaintStyle.Stroke, StrokeWidth = width, Color = color.ToSkia()
    };

    public void Dispose() => Stroke.Dispose();
}

public sealed class GraphicsPath : IDisposable
{
    internal SKPath Path { get; } = new();

    public void AddEllipse(Rectangle bounds) =>
        Path.AddOval(new SKRect(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom));

    public void AddPolygon(Point[] points)
    {
        if (points.Length < 3) throw new ArgumentException("A polygon needs at least three points.", nameof(points));
        Path.MoveTo(points[0].X, points[0].Y);
        for (int i = 1; i < points.Length; ++i) Path.LineTo(points[i].X, points[i].Y);
        Path.Close();
    }

    public void Dispose() => Path.Dispose();
}

public sealed class Graphics : IDisposable
{
    internal SKCanvas Canvas { get; }
    internal TextRenderer.Layout LastText { get; set; }
    private Graphics(Bitmap bitmap) => Canvas = new SKCanvas(bitmap.Pixels);
    public static Graphics FromImage(Bitmap bitmap) => new(bitmap);

    // MirControl scales fonts in logical pixels. The window compositor handles Retina scaling.
    public float DpiX => 96;
    public float DpiY => 96;
    public SmoothingMode SmoothingMode { get; set; }
    // MirLabel always selects the same four quality hints. Skia's CPU canvas already
    // uses source-over compositing and grayscale antialiasing for our text surfaces.
    public TextRenderingHint TextRenderingHint { get; set; }
    public CompositingQuality CompositingQuality { get; set; }
    public InterpolationMode InterpolationMode { get; set; }
    public PixelOffsetMode PixelOffsetMode { get; set; }
    public int TextContrast { get; set; }

    public void Clear(Color color) => Canvas.Clear(color.ToSkia());
    public void TranslateTransform(float dx, float dy) => Canvas.Translate(dx, dy);

    public void FillRectangle(Brush brush, float x, float y, float width, float height)
    {
        using var paint = brush.CreatePaint();
        paint.IsAntialias = SmoothingMode == SmoothingMode.AntiAlias;
        Canvas.DrawRect(x, y, width, height, paint);
    }

    public void FillPath(Brush brush, GraphicsPath path)
    {
        using var paint = brush.CreatePaint();
        paint.IsAntialias = SmoothingMode == SmoothingMode.AntiAlias;
        Canvas.DrawPath(path.Path, paint);
    }

    public void FillPolygon(Brush brush, Point[] points)
    {
        using var path = new GraphicsPath();
        path.AddPolygon(points);
        FillPath(brush, path);
    }

    public void DrawPolygon(Pen pen, Point[] points)
    {
        using var path = new GraphicsPath();
        path.AddPolygon(points);
        pen.Stroke.IsAntialias = SmoothingMode == SmoothingMode.AntiAlias;
        Canvas.DrawPath(path.Path, pen.Stroke);
    }

    public void DrawLine(Pen pen, Point start, Point end)
    {
        pen.Stroke.IsAntialias = SmoothingMode == SmoothingMode.AntiAlias;
        Canvas.DrawLine(start.X, start.Y, end.X, end.Y, pen.Stroke);
    }

    public void DrawString(string text, Font font, SolidBrush brush, RectangleF rect, StringFormat format)
    {
        var flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak;
        if (format.Alignment == StringAlignment.Center) flags |= TextFormatFlags.HorizontalCenter;
        if (format.Alignment == StringAlignment.Far) flags |= TextFormatFlags.Right;
        if (format.LineAlignment == StringAlignment.Center) flags |= TextFormatFlags.VerticalCenter;
        if (format.LineAlignment == StringAlignment.Far) flags |= TextFormatFlags.Bottom;
        TextRenderer.DrawText(this, text, font, Rectangle.Round(rect), brush.Color, flags);
    }

    public void Dispose() => Canvas.Dispose();
}

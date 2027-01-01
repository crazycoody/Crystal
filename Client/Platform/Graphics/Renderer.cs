// SPDX-License-Identifier: MIT
#if PORTABLE
global using Vector2 = System.Numerics.Vector2;
global using Vector3 = System.Numerics.Vector3;
using SkiaSharp;
using System.Drawing;

namespace Client.Platform.Graphics;

public enum RenderState { SourceBlend, DestinationBlend }
public enum Blend { SourceAlpha, One, Zero, SourceColor, InverseSourceAlpha }
public enum SpriteFlags { AlphaBlend }
public enum ClearFlags { Target }

// Crystal sets row-vector transforms on sprites; Skia uses column vectors.
public struct Matrix
{
    public float M11, M12, M21, M22, M41, M42;
    public static Matrix Identity => Scaling(1, 1, 1);
    public static Matrix Scaling(float x, float y, float z) => new() { M11 = x, M22 = y };
    internal readonly SKMatrix ToSkia() => new(M11, M21, M41, M12, M22, M42, 0, 0, 1);
}

public sealed class Device : IDisposable
{
    internal readonly Texture Buffer;
    internal Surface Target;
    internal SKCanvas Canvas => Target.Canvas;
    internal SKBlendMode Mode = SKBlendMode.SrcOver;
    private Blend _source = Blend.SourceAlpha;
    private Blend _destination = Blend.InverseSourceAlpha;

    internal Device(int width, int height)
    {
        Buffer = new Texture(width, height);
        Target = Buffer.GetSurfaceLevel(0);
    }

    public void Clear(ClearFlags flags, Color color, float depth, int stencil) =>
        Canvas.Clear(new SKColor((uint)color.ToArgb()));

    public void BeginScene() => Canvas.Save();
    public void EndScene() => Canvas.Restore();
    public void Present() => Canvas.Flush();

    public void SetRenderState(RenderState state, Blend value)
    {
        if (state == RenderState.SourceBlend) _source = value;
        else _destination = value;
        Mode = (_source, _destination) switch
        {
            (Blend.Zero, Blend.SourceColor) => SKBlendMode.Modulate,
            (Blend.SourceAlpha, Blend.One) => SKBlendMode.Plus,
            _ => SKBlendMode.SrcOver
        };
    }

    public void Dispose()
    {
        Target.Dispose();
        Buffer.Dispose();
    }
}

public sealed class Sprite(Device device) : IDisposable
{
    private readonly SKPaint _paint = new();
    private readonly Dictionary<(int, bool), SKColorFilter> _filters = new();
    public Matrix Transform = Matrix.Identity;

    public void Begin(SpriteFlags flags)
    {
        Transform = Matrix.Identity;
        device.Mode = SKBlendMode.SrcOver;
    }

    public void Flush() => device.Canvas.Flush();
    public void End() => Flush();

    // Sprite tint multiplies RGB only. Instance alpha is supplied independently
    // through the paint, preserving transparent edges and the original mask plane.
    private SKColorFilter Filter(Color tint, bool gray)
    {
        var key = (tint.ToArgb() & 0x00ffffff, gray);
        if (key == (0x00ffffff, false)) return null;
        if (_filters.TryGetValue(key, out var filter)) return filter;
        if (_filters.Count >= 256) ClearFilters();
        float r = tint.R / 255f, g = tint.G / 255f, b = tint.B / 255f;
        filter = SKColorFilter.CreateColorMatrix(gray
            ? [ .299f*r, .587f*g, .114f*b, 0, 0,
                .299f*r, .587f*g, .114f*b, 0, 0,
                .299f*r, .587f*g, .114f*b, 0, 0,
                0, 0, 0, 1, 0 ]
            : [ r, 0, 0, 0, 0,
                0, g, 0, 0, 0,
                0, 0, b, 0, 0,
                0, 0, 0, 1, 0 ]);
        _filters.Add(key, filter);
        return filter;
    }

    internal void Draw(Texture texture, Rectangle? source, Vector3? position, Color color, float opacity, bool gray)
    {
        if (texture == null || texture.Disposed || opacity <= 0 || color.A == 0) return;
        var bitmap = texture.Bitmap;
        var rect = source ?? new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        if (rect.Width <= 0 || rect.Height <= 0) return;
        var pos = position.GetValueOrDefault();
        if (!float.IsFinite(pos.X) || !float.IsFinite(pos.Y)) return;
        var destination = SKRect.Create(pos.X, pos.Y, rect.Width, rect.Height);
        var crop = SKRect.Create(rect.Left, rect.Top, rect.Width, rect.Height);
        var canvas = device.Canvas;
        _paint.Color = SKColors.White.WithAlpha((byte)Math.Clamp(color.A * opacity + .5f, 0, 255));
        _paint.BlendMode = device.Mode;
        _paint.ColorFilter = Filter(color, gray);
        var matrix = Transform.ToSkia();
        if (matrix.IsIdentity)
        {
            _paint.FilterQuality = SKFilterQuality.None;
            canvas.DrawBitmap(bitmap, crop, destination, _paint);
        }
        else
        {
            _paint.FilterQuality = SKFilterQuality.Low;
            canvas.Save();
            try
            {
                canvas.Concat(ref matrix);
                canvas.DrawBitmap(bitmap, crop, destination, _paint);
            }
            finally { canvas.Restore(); }
        }
        // Texture creation, hit testing and rejected draws are not evidence of rendering.
        if (Program.MetricsOnly) texture.DrawnInVerification = true;
    }

    private void ClearFilters()
    {
        _paint.ColorFilter = null;
        foreach (var filter in _filters.Values) filter.Dispose();
        _filters.Clear();
    }

    public void Dispose()
    {
        ClearFilters();
        _paint.Dispose();
    }
}

public sealed class Line(Device device) : IDisposable
{
    private readonly SKPaint _paint = new() { Style = SKPaintStyle.Stroke, StrokeWidth = 1 };
    public void Draw(Vector2[] vertices, Color color)
    {
        if (vertices == null) return;
        _paint.Color = new SKColor((uint)color.ToArgb());
        for (int i = 0; i + 1 < vertices.Length; i += 2)
        {
            var a = vertices[i];
            var b = vertices[i + 1];
            device.Canvas.DrawLine(a.X + .5f, a.Y + .5f, b.X + .5f, b.Y + .5f, _paint);
        }
    }

    public void Dispose() => _paint.Dispose();
}
#endif

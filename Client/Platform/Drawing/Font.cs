// SPDX-License-Identifier: MIT
using System.Collections.Concurrent;
using SkiaSharp;

namespace Client.Platform.Drawing;

[Flags]
public enum FontStyle { Regular = 0, Bold = 1, Italic = 2 }
public enum GraphicsUnit { Pixel, Point }
public enum StringAlignment { Near, Center, Far }

public sealed class StringFormat : IDisposable
{
    public StringAlignment Alignment { get; set; }
    public StringAlignment LineAlignment { get; set; }
    public void Dispose() { }
}

/// <summary>Immutable font description. Native faces are shared by the game's controls.</summary>
public sealed class Font : IDisposable
{
    private static readonly ConcurrentDictionary<(string Name, FontStyle Style), SKTypeface> Faces = new();
    private static readonly ConcurrentDictionary<FontStyle, SKTypeface> ChineseFaces = new();

    public string Name { get; }
    public float Size { get; }
    public FontStyle Style { get; }
    public GraphicsUnit Unit { get; }
    internal float Pixels => Unit == GraphicsUnit.Pixel ? Size : Size * (96f / 72f);
    internal SKTypeface Face { get; }
    public int Height { get; }
    internal float Baseline { get; }

    public Font(string name, float size, FontStyle style = FontStyle.Regular, GraphicsUnit unit = GraphicsUnit.Point)
    {
        if (!float.IsFinite(size) || size <= 0) throw new ArgumentOutOfRangeException(nameof(size));
        Name = name;
        Size = size;
        Style = style;
        Unit = unit;
        Face = Faces.GetOrAdd((name, style), static key =>
            SKTypeface.FromFamilyName(key.Name, ToStyle(key.Style)) ?? SKTypeface.Default);

        using var paint = CreatePaint();
        var metrics = paint.FontMetrics;
        Height = (int)MathF.Ceiling(metrics.Descent - metrics.Ascent + metrics.Leading);
        Baseline = MathF.Round((Height - metrics.Descent - metrics.Ascent) / 2);
    }

    private static SKFontStyle ToStyle(FontStyle style) => style switch
    {
        FontStyle.Bold => SKFontStyle.Bold,
        FontStyle.Italic => SKFontStyle.Italic,
        FontStyle.Bold | FontStyle.Italic => SKFontStyle.BoldItalic,
        _ => SKFontStyle.Normal
    };

    internal SKTypeface FaceFor(int codepoint)
    {
        if (Face.ContainsGlyph(codepoint)) return Face;
        // The desktop default is Arial. Ask the system for its localized CJK
        // fallback once per style, instead of matching each Chinese glyph.
        var chinese = ChineseFaces.GetOrAdd(Style, static style =>
            SKFontManager.Default.MatchCharacter(null, ToStyle(style), ["zh-Hans"], '晶') ?? SKTypeface.Default);
        if (chinese.ContainsGlyph(codepoint)) return chinese;
        return SKFontManager.Default.MatchCharacter(codepoint) ?? Face;
    }

    internal SKPaint CreatePaint() => new()
    {
        Typeface = Face,
        TextSize = Pixels,
        IsAntialias = true,
        HintingLevel = SKPaintHinting.Normal,
        SubpixelText = false
    };

    public void Dispose() { } // No per-instance native resources.
}

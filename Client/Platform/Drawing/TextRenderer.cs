// SPDX-License-Identifier: MIT
using System.Drawing;
using System.Text;
using SkiaSharp;

namespace Client.Platform.Drawing;

[Flags]
public enum TextFormatFlags
{
    Default = 0, Left = 0, HorizontalCenter = 1, Right = 2, VerticalCenter = 4,
    Bottom = 8, WordBreak = 16, ExpandTabs = 32, NoPadding = 64, NoPrefix = 128,
    RightToLeft = 256, TextBoxControl = 512
}

public static class TextRenderer
{
    public static Size MeasureText(Graphics graphics, string text, Font font,
        Size proposedSize = default, TextFormatFlags flags = TextFormatFlags.Default)
    {
        if (string.IsNullOrEmpty(text)) return Size.Empty;
        return new Layout(text, font, proposedSize.Width, flags).Size;
    }

    public static void DrawText(Graphics graphics, string text, Font font, Rectangle bounds,
        Color color, TextFormatFlags flags = TextFormatFlags.Default)
    {
        if (string.IsNullOrEmpty(text) || bounds.Width <= 0 || bounds.Height <= 0 || color.A == 0) return;
        // Outlined MirLabels draw the same glyphs five times with small offsets.
        var layout = graphics.LastText;
        if (layout == null || !layout.Matches(text, font, bounds.Width, flags))
            graphics.LastText = layout = new Layout(text, font, bounds.Width, flags);
        layout.Draw(graphics.Canvas, bounds, color);
    }

    internal sealed class Layout
    {
        private readonly string _text;
        private readonly Font _font;
        private readonly TextFormatFlags _flags;
        private readonly int _width, _padding;
        private readonly List<Line> _lines = [];
        private readonly record struct Run(SKTypeface Face, string Text, float Width);
        private readonly record struct Line(List<Run> Runs, float Width);
        public Size Size { get; }

        public bool Matches(string text, Font font, int width, TextFormatFlags flags) =>
            text == _text && font == _font && width == _width && flags == _flags;

        public Layout(string text, Font font, int width, TextFormatFlags flags)
        {
            _text = text;
            _font = font;
            _flags = flags;
            _width = width;
            _padding = Has(TextFormatFlags.NoPadding) ? 0 : (int)MathF.Ceiling(font.Pixels / 6);
            if (!Has(TextFormatFlags.NoPrefix) && text.Contains('&'))
                text = text.Replace("&&", "\0").Replace("&", "").Replace('\0', '&');
            text = text.ReplaceLineEndings("\n")
                .Replace("\t", Has(TextFormatFlags.ExpandTabs) ? "        " : " ");

            using var paint = font.CreatePaint();
            foreach (string paragraph in text.Split('\n'))
                AppendParagraph(paint, paragraph);
            int longest = (int)MathF.Ceiling(_lines.Max(line => line.Width)) + 2 * _padding;
            Size = new Size(width > 0 ? Math.Min(longest, width) : longest, _lines.Count * font.Height);
        }

        private bool Has(TextFormatFlags flag) => (_flags & flag) != 0;

        private void AppendParagraph(SKPaint paint, string text)
        {
            int limit = Math.Max(1, _width - 2 * _padding);
            var whole = MeasureRuns(paint, text);
            if (_width <= 0 || !Has(TextFormatFlags.WordBreak) || whole.Width <= limit)
            {
                _lines.Add(whole);
                return;
            }

            int start = 0, next = 0, lastBreak = 0;
            float width = 0, breakWidth = 0;
            // Iterate Unicode scalars, preserving surrogate pairs when wrapping
            // mixed Chinese and English labels. Prefer a break after whitespace.
            foreach (var rune in text.EnumerateRunes())
            {
                paint.Typeface = _font.FaceFor(rune.Value);
                float advance = paint.MeasureText(text.AsSpan(next, rune.Utf16SequenceLength));
                if (Rune.IsWhiteSpace(rune))
                {
                    next += rune.Utf16SequenceLength;
                    width += advance;
                    lastBreak = next;
                    breakWidth = width;
                    continue;
                }

                if (width + advance > limit && lastBreak > start)
                {
                    _lines.Add(MeasureRuns(paint, text[start..lastBreak].TrimEnd()));
                    start = lastBreak;
                    width -= breakWidth;
                }
                // A word can be wider than a whole line, including immediately
                // after wrapping at the prior space.
                if (width + advance > limit && next > start)
                {
                    _lines.Add(MeasureRuns(paint, text[start..next]));
                    start = next;
                    width = 0;
                }
                width += advance;
                next += rune.Utf16SequenceLength;
                if (rune.Value >= 0x2E80)
                {
                    lastBreak = next;
                    breakWidth = width;
                }
            }
            _lines.Add(MeasureRuns(paint, text[start..].TrimEnd()));
        }

        private Line MeasureRuns(SKPaint paint, string text)
        {
            if (text.Length == 0) return new Line([], 0);
            // A single native measurement covers the usual Latin labels and
            // avoids matching fonts for every character of chat substrings.
            if (_font.Face.ContainsGlyphs(text))
            {
                paint.Typeface = _font.Face;
                float advance = paint.MeasureText(text);
                return new Line([new Run(_font.Face, text, advance)], advance);
            }
            var runs = new List<Run>();
            int start = 0, next = 0;
            float width = 0;
            SKTypeface current = null;
            foreach (var rune in text.EnumerateRunes())
            {
                var face = _font.FaceFor(rune.Value);
                if (current != null && current != face) FinishRun();
                current = face;
                next += rune.Utf16SequenceLength;
            }
            if (next > start) FinishRun();
            return new Line(runs, width);

            void FinishRun()
            {
                paint.Typeface = current;
                string part = text[start..next];
                float advance = paint.MeasureText(part);
                runs.Add(new Run(current, part, advance));
                width += advance;
                start = next;
            }
        }

        public void Draw(SKCanvas canvas, Rectangle bounds, Color color)
        {
            using var paint = _font.CreatePaint();
            paint.Color = color.ToSkia();
            using var restore = new SKAutoCanvasRestore(canvas);
            canvas.ClipRect(new SKRect(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom));
            float y = bounds.Top + _font.Baseline;
            if (Has(TextFormatFlags.VerticalCenter)) y += (bounds.Height - Size.Height) / 2;
            else if (Has(TextFormatFlags.Bottom)) y += bounds.Height - Size.Height;

            foreach (var line in _lines)
            {
                float x = bounds.Left + _padding;
                if (Has(TextFormatFlags.HorizontalCenter)) x = bounds.Left + (bounds.Width - line.Width) / 2;
                else if (Has(TextFormatFlags.Right) || Has(TextFormatFlags.RightToLeft))
                    x = bounds.Right - line.Width - _padding;
                foreach (var run in line.Runs)
                {
                    paint.Typeface = run.Face;
                    canvas.DrawText(run.Text, MathF.Round(x), y, paint);
                    x += run.Width;
                }
                y += _font.Height;
            }
        }
    }
}

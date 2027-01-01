// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Runtime.InteropServices;
using Client.Platform.Drawing;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

// Use a larger stride than the row size to catch writes outside the locked texture.
const int stride = 80;
var pixels = Marshal.AllocHGlobal(stride * 8);
try
{
    Marshal.Copy(Enumerable.Repeat((byte)0xcd, stride * 8).ToArray(), 0, pixels, stride * 8);
    using (var image = new Bitmap(16, 8, stride, PixelFormat.Format32bppArgb, pixels))
    using (var g = Graphics.FromImage(image))
    {
        g.Clear(Color.Transparent);
        using var red = new SolidBrush(Color.FromArgb(128, 255, 0, 0));
        g.TranslateTransform(0, 5);
        g.FillRectangle(red, 3, 0, 4, 1);
    }

    Check(Marshal.ReadInt32(pixels, stride * 5 + 12) == unchecked((int)0x80800000), "Expected premultiplied BGRA.");
    Check(Marshal.ReadInt32(pixels, 12) == 0, "Unexpected pixels before translation.");
    for (int row = 0; row < 8; row++)
        Check(Marshal.ReadByte(pixels, row * stride + 64) == 0xcd, "Overwrote row padding.");
}
finally
{
    Marshal.FreeHGlobal(pixels);
}

using var bitmap = new Bitmap(192, 76);
using var graphics = Graphics.FromImage(bitmap);
using var font = new Font("Arial", 13, FontStyle.Bold, GraphicsUnit.Pixel);
using var points = new Font("Arial", 9.75f, FontStyle.Bold);
Check(points.Height == font.Height && graphics.DpiX == 96, "Point-to-pixel scaling mismatch.");
Check(TextRenderer.MeasureText(graphics, "", font) == Size.Empty, "Empty text must be empty.");
Check(TextRenderer.MeasureText(graphics, "A\r\nB", font).Height == 2 * font.Height, "CRLF handling.");
const TextFormatFlags noPad = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
int glyph = TextRenderer.MeasureText(graphics, "晶", font, default, noPad).Width;
Check(TextRenderer.MeasureText(graphics, "晶晶晶", font, new Size(glyph, 100),
    noPad | TextFormatFlags.WordBreak).Height == 3 * font.Height, "CJK wrapping.");
var wordSize = TextRenderer.MeasureText(graphics, "word", font, default, noPad);
Check(TextRenderer.MeasureText(graphics, "word word", font, wordSize, noPad | TextFormatFlags.WordBreak)
    == new Size(wordSize.Width, 2 * wordSize.Height), "Space exactly at a line boundary.");
Check(TextRenderer.MeasureText(graphics, "word\n\nword", font, wordSize, noPad | TextFormatFlags.WordBreak)
    == new Size(wordSize.Width, 3 * wordSize.Height), "Preserve blank lines.");
Check(TextRenderer.MeasureText(graphics, "A&&B", font).Width ==
    TextRenderer.MeasureText(graphics, "A&B", font, default, TextFormatFlags.NoPrefix).Width, "Literal ampersand.");
Check(TextRenderer.MeasureText(graphics, "A\tB", font, default, TextFormatFlags.ExpandTabs).Width >
    TextRenderer.MeasureText(graphics, "A B", font).Width, "Tabs.");
if (OperatingSystem.IsMacOS())
    Check(font.FaceFor('晶').ContainsGlyph('晶') && font.FaceFor('鸣').ContainsGlyph('鸣'), "No macOS Chinese fallback.");

graphics.SmoothingMode = SmoothingMode.AntiAlias;
using var gradient = new LinearGradientBrush(new Point(0, 0), new Point(0, 38), Color.Red, Color.Blue);
using var pen = new Pen(Color.White);
Point[] polygon = [new(1, 18), new(14, 1), new(177, 1), new(190, 18), new(177, 36), new(14, 36)];
graphics.FillPolygon(gradient, polygon);
graphics.DrawPolygon(pen, polygon);
var upper = bitmap.Pixels.GetPixel(94, 5);
var lower = bitmap.Pixels.GetPixel(94, 30);
Check(upper.Red > upper.Blue && lower.Blue > lower.Red, "Vertical gradient orientation.");
Check(bitmap.Pixels.GetPixel(0, 0).Alpha == 0, "Polygon exceeded bounds.");
using var path = new GraphicsPath();
path.AddEllipse(new Rectangle(0, 50, 20, 20));
graphics.FillPath(Brushes.White, path);
Check(bitmap.Pixels.GetPixel(10, 60).Alpha == 255 && bitmap.Pixels.GetPixel(0, 50).Alpha == 0, "Ellipse path.");

graphics.Clear(Color.Transparent);
using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
graphics.DrawString("等级 26", font, Brushes.White, new RectangleF(0, 0, 192, 38), center);
var ink = FindInk(bitmap);
Check(Math.Abs(ink.Left + ink.Right - 192) <= 5 && Math.Abs(ink.Top + ink.Bottom - 38) <= 5,
    $"Uncentered text {ink}.");

graphics.Clear(Color.Transparent);
var flags = TextFormatFlags.RightToLeft | TextFormatFlags.Right | TextFormatFlags.NoPadding;
TextRenderer.DrawText(graphics, "123", font, new Rectangle(0, 0, 100, 30), Color.Red, flags);
TextRenderer.DrawText(graphics, "123", font, new Rectangle(0, 38, 100, 30), Color.White, flags);
ink = FindInk(bitmap);
Check(ink.Left > 65 && ink.Right <= 100 && ink.Bottom > 38, "Right-aligned shop totals.");

graphics.Clear(Color.Transparent);
TextRenderer.DrawText(graphics, "等级", font, new Rectangle(2, 3, 10, 10), Color.White, noPad);
ink = FindInk(bitmap);
Check(new Rectangle(2, 3, 10, 10).Contains(ink), "Text must clip to its label.");
graphics.FillRectangle(Brushes.White, 150, 60, 1, 1);
Check(bitmap.Pixels.GetPixel(150, 60).Alpha == 255, "Clip leaked into subsequent draws.");
EntryTests.Run(args.Length == 2 && args[0] == "--preview" ? Path.GetFullPath(args[1]) : null);
Console.WriteLine($"PASS MacDrawing • {font.Face.FamilyName} / {font.FaceFor('晶').FamilyName} • {glyph}x{font.Height}");

static Rectangle FindInk(Bitmap image)
{
    int left = image.Width, top = image.Height, right = -1, bottom = -1;
    for (int y = 0; y < image.Height; y++)
    for (int x = 0; x < image.Width; x++)
    {
        if (image.Pixels.GetPixel(x, y).Alpha == 0) continue;
        left = Math.Min(left, x);
        top = Math.Min(top, y);
        right = Math.Max(right, x);
        bottom = Math.Max(bottom, y);
    }
    Check(right >= left && bottom >= top, "No text drawn.");
    return Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
}

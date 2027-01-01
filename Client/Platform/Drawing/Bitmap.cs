// SPDX-License-Identifier: MIT
using SkiaSharp;

namespace Client.Platform.Drawing;

public enum PixelFormat { Format32bppArgb }

/// <summary>A BGRA drawing target, owned here or borrowed from a locked Crystal texture.</summary>
public sealed class Bitmap : IDisposable
{
    internal SKBitmap Pixels { get; }
    public int Width => Pixels.Width;
    public int Height => Pixels.Height;

    static SKImageInfo Info(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        return new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
    }

    public Bitmap(int width, int height)
    {
        Pixels = new SKBitmap(Info(width, height));
        Pixels.Erase(SKColors.Transparent);
    }

    // Format32bppArgb is the legacy control call site. The portable texture and
    // canvas both store premultiplied BGRA, so no conversion or copy is needed.
    // InstallPixels without a release callback leaves ownership with Texture.
    public Bitmap(int width, int height, int stride, PixelFormat format, IntPtr address)
    {
        var info = Info(width, height);
        if (format != PixelFormat.Format32bppArgb) throw new ArgumentOutOfRangeException(nameof(format));
        if (address == IntPtr.Zero) throw new ArgumentNullException(nameof(address));
        if (stride < checked(width * 4)) throw new ArgumentOutOfRangeException(nameof(stride));

        Pixels = new SKBitmap();
        if (Pixels.InstallPixels(info, address, stride)) return;
        Pixels.Dispose();
        throw new ArgumentException("Cannot attach the locked texture to a drawing surface.");
    }

    public void Dispose() => Pixels.Dispose();
}

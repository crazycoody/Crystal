// SPDX-License-Identifier: MIT
#if PORTABLE
using SkiaSharp;

namespace Client.Platform.Graphics;

// Keep the engine's texture creation contract. All portable targets have one BGRA plane.
public enum Usage { None, RenderTarget }
public enum Format { A8R8G8B8 }
public enum Pool { Managed, Default }
public enum LockFlags { None, Discard }
public readonly record struct PixelBuffer(IntPtr DataPointer);
public readonly record struct DataRectangle(int Pitch, PixelBuffer Data);

public sealed class Texture : IDisposable
{
    internal SKBitmap Bitmap { get; }
    public bool Disposed { get; private set; }
    internal bool DrawnInVerification;
    private bool _locked;

    public Texture(Device device, int width, int height, int levels, Usage usage, Format format, Pool pool)
        : this(width, height)
    {
        if (levels != 1 || format != Format.A8R8G8B8)
            throw new NotSupportedException("Crystal uses single-level BGRA textures.");
    }

    internal Texture(int width, int height)
    {
        // Some controls are measured before a library is loaded. Use an empty pixel for
        // their zero-sized render target; their source rectangle still has zero area.
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        if ((long)width * height > 32 * 1024 * 1024)
            throw new InvalidDataException($"Invalid texture dimensions: {width}x{height}.");
        Bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        Bitmap.Erase(SKColors.Transparent);
    }

    public Surface GetSurfaceLevel(int level)
    {
        ObjectDisposedException.ThrowIf(Disposed, this);
        if (level != 0) throw new ArgumentOutOfRangeException(nameof(level));
        return new Surface(this);
    }

    public DataRectangle LockRectangle(int level, LockFlags flags)
    {
        ObjectDisposedException.ThrowIf(Disposed, this);
        if (level != 0) throw new ArgumentOutOfRangeException(nameof(level));
        if (_locked) throw new InvalidOperationException("Texture is already locked.");
        _locked = true;
        if (flags == LockFlags.Discard) Bitmap.Erase(SKColors.Transparent);
        return new DataRectangle(Bitmap.RowBytes, new PixelBuffer(Bitmap.GetPixels()));
    }

    public void UnlockRectangle(int level)
    {
        if (level != 0 || !_locked) throw new InvalidOperationException("No matching texture lock.");
        _locked = false;
        Bitmap.NotifyPixelsChanged();
    }

    // .Lib stores straight BGRA bytes. Convert once on upload. Keeping this bitmap
    // alive also preserves the address MImage.VisiblePixel uses for hit testing.
    internal unsafe void Upload(Stream source)
    {
        var pixels = new Span<byte>((void*)Bitmap.GetPixels(), Bitmap.ByteCount);
        source.ReadExactly(pixels);
        if (source.ReadByte() != -1) throw new InvalidDataException("Sprite size does not match its header.");
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int a = pixels[i + 3];
            if (a == 255) continue;
            pixels[i] = (byte)((pixels[i] * a + 127) / 255);
            pixels[i + 1] = (byte)((pixels[i + 1] * a + 127) / 255);
            pixels[i + 2] = (byte)((pixels[i + 2] * a + 127) / 255);
        }
        Bitmap.NotifyPixelsChanged();
    }

    public void Dispose()
    {
        if (Disposed) return;
        Disposed = true;
        Bitmap.Dispose();
    }
}

// Each lease owns a canvas, never the texture. MirControl disposes the lease
// right after rendering, and reuses the texture until it is invalidated.
public sealed class Surface : IDisposable
{
    internal SKCanvas Canvas { get; }
    internal Texture Target { get; }
    public bool Disposed { get; private set; }

    internal Surface(Texture texture)
    {
        Target = texture;
        Canvas = new SKCanvas(texture.Bitmap);
    }

    public void Dispose()
    {
        if (Disposed) return;
        Disposed = true;
        Canvas.Dispose();
    }
}
#endif

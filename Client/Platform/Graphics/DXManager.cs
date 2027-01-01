// SPDX-License-Identifier: MIT
#if PORTABLE
using Client.MirControls;
using Client.Platform.Graphics;
using SkiaSharp;
using System.Drawing;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MacAssets")]

namespace Client.MirGraphics;

// Same entry points as the Windows renderer, backed by a software Skia canvas.
// The window host reads FrameBuffer only after Present and on the game thread.
internal static class DXManager
{
    internal static readonly SpriteCache TextureList = new();
    public static readonly List<MirControl> ControlList = new();
    public static Device Device { get; private set; }
    public static Sprite Sprite { get; private set; }
    public static Line Line { get; private set; }
    public static SKBitmap FrameBuffer => Device?.Buffer.Bitmap;
    public static Surface CurrentSurface => Device?.Target;
    public static Surface MainSurface { get; private set; }
    public static bool DeviceLost;
    public static float Opacity = 1;
    public static bool Blending;
    public static float BlendingRate = 1;
    public static BlendMode BlendingMode;
    public static bool GrayScale;
    public static Texture RadarTexture, PoisonDotBackground;
    public static Texture FloorTexture, LightTexture;
    public static Surface FloorSurface, LightSurface;
    public static readonly List<Texture> Lights = new();
    public static readonly Point[] LightSizes =
    [
        new(125, 95), new(205, 156), new(285, 217), new(365, 277), new(445, 338),
        new(525, 399), new(605, 460), new(685, 521), new(765, 581), new(845, 642), new(925, 703)
    ];

    public static void Create() => Resize(Settings.ScreenWidth, Settings.ScreenHeight);

    public static void Resize(int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        if (Device != null && FrameBuffer.Width == width && FrameBuffer.Height == height && !DeviceLost) return;
        // Allocate first. A rejected size must leave the current frame usable.
        var next = new Device(width, height);
        ReleaseTargets();
        Device = next;
        MainSurface = Device.Target;
        try
        {
            Sprite = new Sprite(Device);
            Line = new Line(Device);
            // Skia sprites, previews and light masks are CPU bitmaps independent
            // of the window size. Preserve them across scene resolution changes.
            if (RadarTexture == null)
            {
                RadarTexture = new Texture(2, 2);
                RadarTexture.Bitmap.Erase(SKColors.White);
                PoisonDotBackground = new Texture(5, 5);
                PoisonDotBackground.Bitmap.Erase(SKColors.White);
                CreateLights();
            }
            DeviceLost = false;
            AttemptRecovery();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private static void CreateLights()
    {
        static SKColor Gray(byte c) => new(c, c, c, 255);
        using var shader = SKShader.CreateRadialGradient(SKPoint.Empty, 1,
            [Gray(255), Gray(210), Gray(160), Gray(70), Gray(40), SKColors.Transparent],
            [0, .2f, .4f, .6f, .8f, 1], SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader };
        for (int i = 1; i < LightSizes.Length; i++)
        {
            var size = LightSizes[i];
            var texture = new Texture(size.X, size.Y);
            Lights.Add(texture);
            using var canvas = new SKCanvas(texture.Bitmap);
            canvas.Translate(size.X / 2f, size.Y / 2f);
            canvas.Scale(size.X / 2f, size.Y / 2f);
            canvas.DrawCircle(0, 0, 1, paint);
        }
    }

    public static void SetSurface(Surface surface)
    {
        if (Device == null || surface == null || surface.Disposed || surface.Target.Disposed)
            throw new ObjectDisposedException(nameof(surface));
        if (surface == CurrentSurface) return;
        // The previous temporary render target may have been released by a
        // failing control. Never send a flush to a disposed native canvas.
        if (CurrentSurface is { Disposed: false, Target.Disposed: false }) Sprite.Flush();
        Device.Target = surface;
    }

    public static void SetGrayscale(bool enabled) => GrayScale = enabled;

    public static void SetOpacity(float opacity) => Opacity = opacity is >= 0 and <= 1 ? opacity : 1;

    public static void SetBlend(bool value, float rate = 1, BlendMode mode = BlendMode.NORMAL)
    {
        Blending = value;
        BlendingRate = rate;
        BlendingMode = mode;
        Device.Mode = !value ? SKBlendMode.SrcOver :
            mode == BlendMode.INVLIGHT ? SKBlendMode.Screen : SKBlendMode.Plus;
    }

    public static void DrawOpaque(Texture texture, Rectangle? sourceRect, Vector3? position, Color color, float opacity)
    {
        Draw(texture, sourceRect, position, Color.FromArgb((int)(255 * Math.Clamp(opacity, 0, 1)), color));
    }

    public static void Draw(Texture texture, Rectangle? sourceRect, Vector3? position, Color color)
    {
        Sprite.Draw(texture, sourceRect, position, color, Opacity * (Blending ? BlendingRate : 1), GrayScale);
        CMain.DPSCounter++;
    }

    public static void ResetDevice()
    {
        DeviceLost = true;
        Create();
    }

    public static void AttemptReset() => ResetDevice();

    public static void AttemptRecovery()
    {
        if (Device == null) return;
        Device.Target = MainSurface;
        Device.Canvas.RestoreToCount(1);
        Sprite.Begin(SpriteFlags.AlphaBlend);
        SetGrayscale(false);
        SetOpacity(1);
        SetBlend(false);
    }

    public static void Clean()
    {
        TextureList.Expire(CMain.Time);
        for (int i = ControlList.Count - 1; i >= 0; i--)
            if (CMain.Time > ControlList[i].CleanTime) ControlList[i].DisposeTexture();
    }

    private static void ReleaseTargets()
    {
        if (Device == null) return;
        Sprite?.Dispose();
        Line?.Dispose();
        Sprite = null;
        Line = null;
        // End any in-flight canvas lease before disposing its backing bitmap.
        if (CurrentSurface != MainSurface) CurrentSurface?.Dispose();
        Device.Target = MainSurface;
        Device.Dispose();
        MainSurface = null;
        Device = null;
        var controls = ControlList.ToArray();
        ControlList.Clear();
        foreach (var control in controls) control.DisposeTexture();
        FloorSurface?.Dispose();
        LightSurface?.Dispose();
        FloorTexture?.Dispose();
        LightTexture?.Dispose();
        FloorSurface = LightSurface = null;
        FloorTexture = LightTexture = null;
    }

    public static void Dispose()
    {
        ReleaseTargets();
        DialogArt.Clear();
        TextureList.Clear();
        foreach (var light in Lights) light.Dispose();
        Lights.Clear();
        RadarTexture?.Dispose();
        PoisonDotBackground?.Dispose();
        RadarTexture = PoisonDotBackground = null;
    }
}
#endif

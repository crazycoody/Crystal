// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Numerics;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using Client.Platform.Graphics;
using SkiaSharp;

internal static class ResolutionTests
{
    private sealed class Marker : MirControl
    {
        internal Texture Target => ControlTexture;
    }

    internal static void Run(Action<bool, string> check)
    {
        var saved = (Settings.ScreenWidth, Settings.ScreenHeight, Settings.Effect, GameScene.User);
        Settings.ScreenWidth = 1024;
        Settings.ScreenHeight = 768;
        Settings.Effect = true;
        DXManager.Create();
        var lights = DXManager.Lights.ToArray();
        var radar = DXManager.RadarTexture;
        using var marker = new Marker { Size = new Size(8, 8), BackColour = Color.Blue, DrawControlTexture = true };
        var origin = new Point(2, 2);
        GameScene.User = new UserObject { CurrentLocation = origin, Movement = origin };
        using var map = new MapControl { Width = 4, Height = 4, M2CellInfo = new CellInfo[4, 4] };
        for (int x = 0; x < map.Width; x++)
            for (int y = 0; y < map.Height; y++)
                map.M2CellInfo[x, y] = new CellInfo();
        map.M2CellInfo[2, 2].BackImage = 1; // Synthetic 96x64 tile from TempAssets.
        MapControl.Effects.Add(new LightEffect(100, origin, lightDistance: -1));
        var effect = new LightEffect(100, origin, lightDistance: 100);
        MapControl.Effects.Add(effect);

        void DrawFrame()
        {
            int w = Settings.ScreenWidth, h = Settings.ScreenHeight;
            DXManager.Device.BeginScene();
            DXManager.Sprite.Begin(SpriteFlags.AlphaBlend);
            map.EnsureFloor();
            int dx = w / 2 / MapControl.CellWidth, dy = h / 2 / MapControl.CellHeight - 1;
            check(map.Size == new Size(w, h) && MapControl.OffSetX == dx && MapControl.OffSetY == dy &&
                MapControl.ViewRangeX == dx + 6 && MapControl.ViewRangeY == dy + 6, "Viewport follows resolution");
            Point anchor = MapControl.ToMouseLocation(origin);
            MapControl.MouseLocation = new Point(anchor.X + 24, anchor.Y + 16);
            check(MapControl.MapLocation == origin && anchor == new Point(dx * 48, dy * 32), "Screen-to-map round trip");
            check(map.FloorValid && DXManager.FloorTexture.Bitmap.Width == w && DXManager.FloorTexture.Bitmap.Height == h &&
                DXManager.FloorTexture.Bitmap.GetPixel(anchor.X, anchor.Y).Alpha == 128, "Floor cache contains the supplied tile");
            DXManager.Device.Clear(ClearFlags.Target, Color.White, 0, 0);
            effect.DrawLocation = new Point(w / 2, h / 2);
            map.DrawLights(LightSetting.Night);
            check(DXManager.LightTexture.Bitmap.Width == w && DXManager.LightTexture.Bitmap.Height == h &&
                DXManager.FrameBuffer.GetPixel(w / 2, h / 2).Red > 180 && DXManager.FrameBuffer.GetPixel(0, 0) == SKColors.Black,
                "Lightmap covers the current frame and bounds effect indices");
            DXManager.Draw(DXManager.FloorTexture, null, Vector3.Zero, Color.White);
            marker.Location = new Point(w - 8, h - 8);
            marker.Draw();
            DXManager.Sprite.End();
            DXManager.Device.EndScene();
            DXManager.Device.Present();
            check(DXManager.CurrentSurface == DXManager.MainSurface && DXManager.FrameBuffer.GetPixel(w - 1, h - 1) == SKColors.Blue,
                "Control texture reaches the bottom right pixel");
        }

        void Switch(int width, int height, bool reset = false)
        {
            var main = DXManager.MainSurface;
            var floor = DXManager.FloorSurface;
            var light = DXManager.LightSurface;
            var control = marker.Target;
            var sprites = DXManager.TextureList.ToArray();
            DXManager.SetSurface(light);
            DXManager.SetBlend(true, .25f);
            DXManager.SetOpacity(.5f);
            DXManager.SetGrayscale(true);
            Settings.ScreenWidth = width;
            Settings.ScreenHeight = height;
            if (reset) DXManager.ResetDevice();
            else DXManager.Create();
            check(main.Disposed && main.Target.Disposed && floor.Disposed && floor.Target.Disposed &&
                light.Disposed && light.Target.Disposed && control.Disposed, "Release all old viewport targets");
            check(DXManager.CurrentSurface == DXManager.MainSurface && DXManager.FloorTexture == null &&
                DXManager.LightTexture == null && marker.Target == null && !DXManager.Blending &&
                !DXManager.GrayScale && DXManager.Opacity == 1, "Reset render state before next frame");
            check(lights.SequenceEqual(DXManager.Lights) && lights.All(t => !t.Disposed) &&
                sprites.SequenceEqual(DXManager.TextureList) && DXManager.RadarTexture == radar,
                "Reuse device-independent sprite and light bitmaps");
            bool rejected = false;
            try { DXManager.SetSurface(main); }
            catch (ObjectDisposedException) { rejected = true; }
            check(rejected, "Old frame cannot be rebound");
            DrawFrame();
        }

        try
        {
            DrawFrame();
            Switch(1920, 1080);
            Switch(1024, 768);
            Switch(1024, 768, reset: true);
            var current = DXManager.MainSurface;
            DXManager.Create();
            DXManager.Resize(0, 0);
            bool invalidSize = false;
            try { DXManager.Resize(65536, 1024); }
            catch (InvalidDataException) { invalidSize = true; }
            check(invalidSize && DXManager.MainSurface == current && !current.Disposed,
                "Redundant, minimized and oversized frames preserve the active device");
            using var temp = new Texture(8, 8);
            using var expired = temp.GetSurfaceLevel(0);
            DXManager.SetSurface(expired);
            expired.Dispose();
            bool rejected = false;
            try { DXManager.SetSurface(expired); }
            catch (ObjectDisposedException) { rejected = true; }
            DXManager.SetSurface(current);
            check(rejected && DXManager.CurrentSurface == current, "Recover from a released temporary canvas");
            DXManager.Dispose();
            DXManager.Dispose();
            check(lights.All(t => t.Disposed) && radar.Disposed && DXManager.Lights.Count == 0 &&
                DXManager.TextureList.Count == 0 && DXManager.Sprite == null && DXManager.Line == null,
                "Shutdown releases reusable native resources exactly once");
        }
        finally
        {
            (Settings.ScreenWidth, Settings.ScreenHeight, Settings.Effect, GameScene.User) = saved;
        }
    }
}

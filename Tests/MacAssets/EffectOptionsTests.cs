// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using Client;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using Client.Platform.Graphics;
using SkiaSharp;

internal static class EffectOptionsTests
{
    internal static void Run(Action<bool, string> check)
    {
        var saved = (Settings.Effect, Settings.EnhancedEffects, CMain.Time, CMain.DPSCounter);
        var surface = DXManager.CurrentSurface;
        var transform = DXManager.Sprite.Transform;
        var blend = (DXManager.Blending, DXManager.BlendingRate, DXManager.BlendingMode);
        using var target = new Texture(192, 144);
        using var canvas = target.GetSurfaceLevel(0);
        try
        {
            DXManager.SetSurface(canvas);
            var translated = Matrix.Identity;
            translated.M41 = 3;
            DXManager.Sprite.Transform = translated;
            DXManager.SetBlend(true, .75f, BlendMode.INVLIGHT);
            var actor = new PlayerObject { DrawLocation = new Point(72, 80), Direction = MirDirection.Right };
            // The temporary two-frame library in Program.cs has populated indices 7 and 8.
            var original = new Effect(Libraries.Monsters[13], 7, 2, 400, actor) { Blend = false };
            var sweep = new BladeSweep(actor);
            actor.Effects.Add(original);
            actor.Effects.Add(sweep);
            CMain.Time = original.Start + 140;

            SKColor[] Render(Effect effect)
            {
                canvas.Canvas.Clear(SKColors.Transparent);
                effect.Draw();
                check(DXManager.Sprite.Transform.Equals(translated) && DXManager.Blending &&
                      DXManager.BlendingRate == .75f && DXManager.BlendingMode == BlendMode.INVLIGHT &&
                      DXManager.Device.Mode == SKBlendMode.Screen, "Combat drawing leaked transform or blend state.");
                return target.Bitmap.Pixels;
            }

            Settings.Effect = true;
            Settings.EnhancedEffects = false;
            var baseline = Render(original);
            check(baseline.Any(c => c.Alpha != 0), "Missing original library frame.");
            original.Accent = new SkillAccent(SkillCue.FireGather, actor.Direction);
            foreach (bool enabled in new[] { false, true, false })
            {
                Settings.EnhancedEffects = enabled;
                original.Process();
                check(Render(original).SequenceEqual(baseline) == !enabled,
                    "Disabling the accent must restore the exact library pixels.");
                check(Render(sweep).Any(c => c.Alpha != 0) == enabled, "Blade sweep ignored the enhancement setting.");
                check(original.CurrentFrame == 0 && original.NextFrame == original.Start + 200 &&
                      original.Duration == 400, "Toggling enhancements changed the original frame clock.");
            }
            sweep.Process();
            check(actor.Effects.Count == 1 && actor.Effects[0] == original, "Disabling a sweep removed a library effect.");
            Settings.Effect = false;
            Settings.EnhancedEffects = true;
            check(!Settings.ShowEnhancedEffects && Render(sweep).All(c => c.Alpha == 0),
                "The master effect switch must suppress enhancements.");
        }
        finally
        {
            (Settings.Effect, Settings.EnhancedEffects, CMain.Time, CMain.DPSCounter) = saved;
            DXManager.Sprite.Transform = transform;
            DXManager.SetBlend(blend.Blending, blend.BlendingRate, blend.BlendingMode);
            DXManager.SetSurface(surface);
        }
    }
}

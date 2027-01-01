using Client.MirGraphics;
using Client.MirObjects;
#if !PORTABLE
using SlimDX;
#endif

namespace Client.MirScenes;

// Follow the four directions swept by HalfMoon in HumanObject.Attack.
// Damage and MP consumption are determined by the server.
internal sealed class BladeSweep : Effect
{
    private readonly float heading;

    internal BladeSweep(PlayerObject actor) : base(null, 0, 1, 420, actor)
    {
        heading = ((int)actor.Direction - 2) * MathF.PI / 4;
        Light = 0;
        Blend = false;
        NextFrame = Start;
    }

    public override void Process()
    {
        if (CMain.Time < NextFrame) return;
        NextFrame = CMain.Time + 16;
        if (!Settings.ShowEnhancedEffects || Owner.Dead || CMain.Time >= Start + Duration) Remove();
        if (GameScene.Scene?.MapControl is { } map) map.TextureValid = false;
    }

    public override void Draw()
    {
        float t = (CMain.Time - Start) / (float)Duration;
        if (t < 0 || t >= 1 || !Settings.ShowEnhancedEffects) return;
        var origin = new Vector2(Owner.DrawLocation.X + 24, Owner.DrawLocation.Y - 4);
        float progress = MathF.Sin(Math.Min(t * 1.35f, 1) * MathF.PI / 2);
        float opacity = Math.Min(1, t * 12) * (1 - t * t);
        var oldTransform = DXManager.Sprite.Transform;
        var oldMode = DXManager.BlendingMode;
        var oldRate = DXManager.BlendingRate;
        bool blending = DXManager.Blending;
        try
        {
            DXManager.SetBlend(true);
            for (int i = 0; i < 38; i++)
            {
                float trail = i / 38f, phase = progress - .72f * trail;
                if (phase < 0) break;
                float angle = heading - 1.13f + 3.06f * phase;
                var (sin, cos) = MathF.SinCos(angle);
                float radius = 46 + 18 * progress - trail * 10;
                var at = origin + new Vector2(radius * cos, radius * sin * .68f);
                float energy = (1 - trail) * opacity;
                CombatArt.Diamond(at, -sin, .68f * cos, 5, 9 * energy, Color.FromArgb((int)(106*energy), 36, 183, 221));
                CombatArt.Diamond(at, -sin, .68f * cos, 4, 2.6f * energy, Color.FromArgb((int)(250*energy), 212, 255, 232));
                if (i % 5 == 1)
                {
                    var spark = at + new Vector2(18 * t * cos, 12 * t * sin - 20 * t * trail);
                    CombatArt.Diamond(spark, cos, sin, 5 * energy, 1.6f, Color.FromArgb((int)(236*energy), 255, 209, 113));
                }
            }
        }
        finally
        {
            DXManager.SetBlend(blending, oldRate, oldMode);
            DXManager.Sprite.Transform = oldTransform;
        }
    }
}

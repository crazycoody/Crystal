// SPDX-License-Identifier: MIT
using Client.MirGraphics;
using Client.MirObjects;
using static System.MathF;
#if !PORTABLE
using SlimDX;
#endif

namespace Client.MirScenes;

internal enum SkillCue
{
    FireGather, FireFlight, FireImpact, HealGather, HealBloom,
    FirstCut, ReturnCut, DrawBow, ArrowFlight, ArrowImpact
}

// A visual layer attached to the original sprite or missile. The frame count,
// destination, completion, target and any resulting combat actions stay in Crystal.
internal sealed class SkillAccent
{
    private static readonly Color Ember = Color.FromArgb(255, 64, 17), Amber = Color.FromArgb(255, 170, 44),
        Ice = Color.FromArgb(55, 190, 255), Gold = Color.FromArgb(255, 214, 115),
        Jade = Color.FromArgb(47, 239, 143), Mint = Color.FromArgb(174, 255, 197),
        Violet = Color.FromArgb(146, 82, 255), Rose = Color.FromArgb(255, 81, 161);
    internal SkillCue Cue { get; }
    private readonly Vector2 heading;
    private long nextRedraw;

    internal SkillAccent(SkillCue cue, MirDirection direction)
    {
        Cue = cue;
        var step = Functions.PointMove(Point.Empty, direction, 1);
        heading = Unit(Pixels(Point.Empty, step), new Vector2(1, 0));
    }

    internal SkillAccent(SkillCue cue, Missile missile)
    {
        Cue = cue;
        heading = Unit(Pixels(missile.Source, missile.Destination), missile.Accent.heading);
    }

    // These actions have no separate sprite effect. Match the actor's own frame
    // clock so skipped frames also shorten the cut or bow draw.
    internal static Effect Motion(PlayerObject actor, SkillCue cue) =>
        new(null, 0, actor.Frame.Count, actor.Frame.Count * actor.FrameInterval, actor)
            { Blend = false, Light = 0, Accent = new SkillAccent(cue, actor.Direction) };

    internal void Refresh(Effect effect)
    {
        if (!Settings.ShowEnhancedEffects || CMain.Time < effect.Start || CMain.Time < nextRedraw) return;
        nextRedraw = CMain.Time + 16;
        if (GameScene.Scene?.MapControl is { } map) map.TextureValid = false;
    }

    internal void Draw(Effect effect)
    {
        if (!Settings.ShowEnhancedEffects || effect.Duration <= 0) return;
        var centre = new Vector2(effect.DrawLocation.X + MapControl.CellWidth / 2, effect.DrawLocation.Y - 4);
        float t = Math.Clamp((CMain.Time - effect.Start) / (float)effect.Duration, 0, 1);
        var transform = DXManager.Sprite.Transform;
        var mode = DXManager.BlendingMode;
        var rate = DXManager.BlendingRate;
        var blending = DXManager.Blending;
        try
        {
            DXManager.SetBlend(true);
            switch (Cue)
            {
                case SkillCue.FireGather: Gather(centre, t, true); break;
                case SkillCue.HealGather: Gather(centre, t, false); break;
                case SkillCue.DrawBow: Bow(centre, t); break;
                case SkillCue.FirstCut:
                case SkillCue.ReturnCut: Slash(centre, t); break;
                case SkillCue.FireFlight:
                case SkillCue.ArrowFlight: Flight((Missile)effect, centre, t); break;
                case SkillCue.FireImpact:
                case SkillCue.ArrowImpact: Impact(centre, t); break;
                case SkillCue.HealBloom: Heal(centre, t); break;
            }
        }
        finally
        {
            DXManager.SetBlend(blending, rate, mode);
            DXManager.Sprite.Transform = transform;
        }
    }

    private static Vector2 Pixels(Point a, Point b) =>
        new((b.X - a.X) * MapControl.CellWidth, (b.Y - a.Y) * MapControl.CellHeight);
    private static Vector2 Perp(Vector2 v) => new(-v.Y, v.X);
    private static float Length(Vector2 v) => Sqrt(v.X * v.X + v.Y * v.Y);
    private static Vector2 Unit(Vector2 v, Vector2 fallback)
    {
        float length = Length(v);
        return length > 0 ? v * (1 / length) : fallback;
    }
    private static Vector2 Polar(float angle) => new(Cos(angle), Sin(angle));
    private static Color Fade(Color color, float strength) => Color.FromArgb((int)(255 * Math.Clamp(strength, 0, 1)), color);

    private static void Shard(Vector2 p, Vector2 axis, float length, float width, Color color, float strength)
    {
        if (strength <= 0 || length <= 0 || width <= 0) return;
        CombatArt.Diamond(p, axis.X, axis.Y, length, width, Fade(color, strength));
    }

    private static void Glow(Vector2 p, float radiusX, float radiusY, Color tint, float energy)
    {
        if (energy <= 0 || radiusX <= 0 || radiusY <= 0) return;
        var size = DXManager.LightSizes[1];
        // The game's light mask has a visible outer rim. Stack a small bright
        // centre and two broad, faint halos to soften it at spell scale.
        if (Max(radiusX, radiusY) < 9) Layer(1, .56f);
        else
        {
            Layer(1, .14f);
            Layer(.79f, .29f);
            Layer(.58f, .57f);
        }

        void Layer(float scale, float strength)
        {
            var matrix = Matrix.Scaling(scale * 2 * radiusX / size.X, scale * 2 * radiusY / size.Y, 1);
            matrix.M41 = p.X - scale * radiusX;
            matrix.M42 = p.Y - scale * radiusY;
            DXManager.Sprite.Transform = matrix;
            DXManager.Draw(DXManager.Lights[0], null, Vector3.Zero, Fade(tint, energy * strength));
        }
    }

    private static void Star(Vector2 p, float angle, float radius, Color tint, float energy)
    {
        var ray = Polar(angle);
        Glow(p, radius, radius, tint, .65f * energy);
        Shard(p, ray, radius * 1.4f, 1.2f, Color.White, energy);
        Shard(p, Perp(ray), radius, 1.4f, tint, energy);
    }

    private void Gather(Vector2 origin, float t, bool fire)
    {
        var centre = origin + heading * (11 + 9 * t) - new Vector2(0, 8 * Sin(t * PI));
        Color tint = fire ? Ember : Jade, edge = fire ? Amber : Mint;
        float energy = Min(1, t * 6);
        Glow(centre, 13 + 17 * t, 12 + 14 * t, tint, .7f * energy);
        for (int i = 0; i < 24; i++)
        {
            // Two contra-rotating streams spiral into the caster's hand.
            float u = (t + i % 12 / 12f) % 1;
            var ray = Polar((i % 2 == 0 ? 1 : -1) * (u * 4 + t * 2) + i * 2.4f);
            var p = centre + ray * ((1 - u) * 32);
            p.Y += (1 - u) * (fire ? -12 : 15);
            Shard(p, Perp(ray), 2 + 3 * u, 1.7f, i < 12 ? edge : tint, Sin(PI * u) * energy);
        }
        Star(centre, 1.4f * t, 4 + 8 * t, edge, energy * t);
    }

    private void Bow(Vector2 origin, float t)
    {
        var normal = Perp(heading);
        var grip = origin + heading * 18;
        float pull = Sin(t * PI * .5f);
        var nock = grip - heading * (9 + 16 * pull);
        for (int side = -1; side <= 1; side += 2)
        {
            var stringHalf = normal * (21 * side) + heading * (16 * pull);
            Shard(nock + stringHalf * .5f, Unit(stringHalf, normal), Length(stringHalf) * .51f, 1.25f, Ice, pull);
            for (int i = 0; i < 10; i++)
            {
                float u = i / 10f;
                var p = grip + normal * (21 * side * u) - heading * (9 * u * u);
                Shard(p, normal * side - heading * (.86f * u), 2.5f, 2.25f - u, Gold, pull);
            }
        }
        Shard(nock + heading * 18, heading, 18, 1.6f, Ice, pull);
        Star(nock + heading * 36, .4f, 8, Gold, pull);
    }

    private void Flight(Missile missile, Vector2 p, float t)
    {
        var path = Pixels(missile.Source, missile.Destination);
        var axis = Unit(path, heading);
        var normal = Perp(axis);
        float frame = missile.CurrentFrame / (float)missile.Count;
        // DrawLocation includes camera motion and the integer missile frame.
        // Interpolate only the remaining fraction up to the next frame.
        float phase = Math.Clamp(t, frame, frame + 1f / missile.Count);
        p += path * (phase - frame);
        float travel = Min(72, phase * Length(path));
        float clock = (CMain.Time - missile.Start) * .019f;
        if (Cue == SkillCue.ArrowFlight)
        {
            Glow(p, 20, 20, Ice, .7f);
            Shard(p - axis * (travel * .5f), axis, travel * .54f, 3, Ice, .42f);
            Shard(p - axis * 14, axis, 18, 1.1f, Color.White, 1);
            for (int side = -1; side <= 1; side += 2)
            {
                var vane = axis - normal * (.52f * side);
                Shard(p - vane * 6, vane, 7, 2.3f, Gold, 1);
                Shard(p - axis * 27 + normal * (2 * side), axis + normal * (-.48f * side), 6, 1.4f, Ice, .94f);
                Shard(p - axis * (travel * .52f) + normal * (5 * side), axis, travel * .36f, .85f, Ice, .7f);
            }
            return;
        }

        for (int i = 1; i <= 16; i++)
        {
            float u = i / 17f, radius = (1 - u) * 11;
            var trail = p - axis * (travel * u) + normal * (u * 6 * Sin(clock - 8 * u));
            trail.Y -= 10 * u * u;
            if (i % 3 == 1) Glow(trail, radius * 2, radius * 1.6f, Ember, .53f);
            Shard(trail, axis, 6, radius * .73f, i % 2 == 0 ? Ember : Amber, .52f * (1 - u));
            var spark = trail + normal * (14 * u * Sin(i * 23 + clock));
            Shard(spark, axis, 2.4f, 1, Gold, .82f * (1 - u));
        }
        Glow(p, 22, 22, Ember, 1);
        Glow(p, 12, 12, Amber, 1);
        Shard(p, axis, 9, 5, Color.White, .9f);
    }

    private void Impact(Vector2 p, float t)
    {
        bool fire = Cue == SkillCue.FireImpact;
        var tint = fire ? Ember : Ice;
        float fade = 1 - t, spread = 1 - fade * fade * fade;
        Glow(p, 50 * fade, 42 * fade, tint, fade);
        Star(p, t + .5f, 17 * fade, fire ? Amber : Gold, fade);
        for (int i = 0; i < 21; i++)
        {
            var ray = Polar(2.4f * i);
            if (!fire) ray = Unit(heading * 1.2f + ray, heading);
            var spark = p + ray * ((17 + i % 7 * 5) * spread);
            spark.Y += fire ? t * (t * 53 - 50) : 17 * t * t;
            Shard(spark, ray, 8 * fade, 2.2f * fade, i % 3 == 0 ? Gold : tint, fade);
            if (fire && i % 3 == 1) Glow(spark, 8 * fade, 12 * fade, Ember, .56f * fade);
        }
        if (!fire) Shard(p + heading * (12 * spread), heading, 46 * fade, 2.6f, Gold, fade * fade);
    }

    private static void Heal(Vector2 centre, float t)
    {
        var feet = centre + new Vector2(0, 23);
        float energy = Sin(PI * Sqrt(t));
        float radius = 18 + 16 * Sin(.78f * PI * t);
        Glow(feet, radius * 1.5f, 16, Jade, energy);
        Glow(centre, 19, 50, Jade, .56f * energy);
        for (int i = 0; i < 36; i++)
        {
            var ray = Polar(Tau * i / 36 + t * 2);
            var p = feet + new Vector2(ray.X * radius, ray.Y * radius * .39f);
            Shard(p, new Vector2(-ray.Y, ray.X * .39f), radius * .14f, 1.5f, Mint, .78f * energy);
            if (i % 3 != 0) continue;
            var petal = new Vector2(ray.X * .62f, ray.Y * .37f - 1);
            var bud = p + petal * (8 * energy);
            Shard(bud, petal, 11 * energy, 3.6f, Jade, .64f * energy);
            Shard(bud, petal, 7 * energy, 1, Gold, .8f * energy);
        }
        for (int i = 0; i < 13; i++)
        {
            float u = (i * .37f + t) % 1;
            var at = feet + new Vector2(Sin(i * 2.4f + u * 3) * (16 + i % 4 * 4), -68 * u);
            Star(at, .18f * Sin(i), 3 + i % 4, i % 3 == 0 ? Gold : Mint, Sin(u * PI) * energy);
        }
    }

    private void Slash(Vector2 origin, float t)
    {
        bool returning = Cue == SkillCue.ReturnCut;
        float side = returning ? -1 : 1;
        Color tint = returning ? Rose : Violet;
        float progress = 1 - Pow(1 - Min(t * 1.18f, 1), 2);
        var normal = Perp(heading);
        float fade = Min(1, t * 9) * (1 - t * t);
        float reach = 1f / Max(Abs(heading.X) / MapControl.CellWidth, Abs(heading.Y) / MapControl.CellHeight);
        for (int i = 0; i < 32; i++)
        {
            float u = i / 32f;
            float phase = progress - .72f * u;
            if (phase < 0) break;
            // Mirror the sweep across the attack axis. Both blades cross at
            // the neighbouring tile, even when the player faces diagonally.
            float a = 2 * phase - 1;
            var p = origin + heading * (reach + 19 * a - 17 * a * a) + normal * (37 * side * a);
            var tangent = Unit(heading * (19 - 34 * a) + normal * (37 * side), normal);
            float energy = fade * (1 - u);
            Shard(p, tangent, 4.5f, 8 * energy, tint, .62f * energy);
            Shard(p, tangent, 3.8f, 1.85f * energy, Color.White, energy);
            if (i == 0) Star(p, a, 9, tint, energy);
            if (i % 4 == 2)
            {
                var spark = p + heading * (23 * u) - new Vector2(0, u * i);
                Shard(spark, heading, 5, 1.5f, Gold, energy);
            }
        }
    }
}

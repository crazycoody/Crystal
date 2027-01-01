using Client.MirGraphics;
using Client.MirObjects;
#if !PORTABLE
using SlimDX;
#endif

namespace Client.MirScenes;

internal static class CombatArt
{
    // Map the diagonals of the shared white 2x2 sprite onto the shard axes.
    internal static void Diamond(Vector2 p, float dx, float dy, float length, float width, Color colour)
    {
        var matrix = Matrix.Identity;
        matrix.M11 = (dx * length + dy * width) * 0.5f;
        matrix.M12 = (dy * length - dx * width) * 0.5f;
        matrix.M21 = (dx * length - dy * width) * 0.5f;
        matrix.M22 = (dy * length + dx * width) * 0.5f;
        matrix.M41 = p.X - dx * length;
        matrix.M42 = p.Y - dy * length;
        DXManager.Sprite.Transform = matrix;
        DXManager.Draw(DXManager.RadarTexture, null, Vector3.Zero, colour);
    }
}

// SPDX-License-Identifier: MIT
using System.Numerics;
using Kiln;

namespace RefinedBodies.Editor;

/// <summary>The pictures on the four tab buttons, drawn here: one colour like the game's own, smooth edges, nothing around them. A standing figure, three sliders,
/// the outline of a waist and hips, and a face.</summary>
internal static class TabIcons
{
    public const int Size = 64;
    private const int Fine = 4;         // how many points a pixel is made of, in each direction
    private static readonly (byte R, byte G, byte B) Ink = (0xf2, 0xe4, 0xc6);

    /// <summary>In the order of <see cref="Tabs.Ids"/>.</summary>
    public static IReadOnlyList<EditorImage> All { get; } = [Draw(Figure), Draw(Sliders), Draw(Waist), Draw(Face)];

    private static bool Figure(Vector2 p)
    {
        p.X = MathF.Abs(p.X - 32);
        if (Vector2.Distance(p, new(0, 10)) < 7.2f) return true;
        var body = p.Y is > 20 and < 39 && p.X < 12.5f - 5f * Smooth(20, 33, p.Y) && Vector2.Distance(p, new(0, 30)) < 15.5f;
        return body || Near(p, new(14.5f, 24), new(18.5f, 39), 2.7f) || Near(p, new(4.9f, 37), new(6.4f, 58), 3.9f);
    }

    private static bool Sliders(Vector2 p)
    {
        foreach (var (y, x) in (ReadOnlySpan<(int, int)>)[(14, 24), (32, 42), (50, 18)])
        {
            var away = MathF.Abs(p.X - x) + MathF.Abs(p.Y - y);
            if (away < 8.5f || (away > 12 && MathF.Abs(p.Y - y) < 2 && p.X is > 6 and < 58)) return true;
        }
        return false;
    }

    private static bool Waist(Vector2 p)
    {
        if (p.Y is < 6 or > 58) return false;
        float Side(float y) => y < 29 ? 17 - 8.5f * Smooth(10, 29, y) : y < 47 ? 8.5f + 13 * Smooth(29, 47, y) : 21.5f - 4.5f * Smooth(47, 62, y);
        var slope = Side(p.Y + .5f) - Side(p.Y - .5f);
        return MathF.Abs(MathF.Abs(p.X - 32) - Side(p.Y)) < 2.5f * MathF.Sqrt(1 + slope * slope);
    }

    private static bool Face(Vector2 p)
    {
        p.X = MathF.Abs(p.X - 32);
        // the head: half a circle above, longer and narrower towards the chin
        var down = MathF.Max(0, (p.Y - 27) / 30);
        var (x, y) = (p.X * (1 + .3f * down * down) / 19.5f, (p.Y - 27) / (p.Y < 27 ? 20.5f : 30f));
        if (MathF.Abs(MathF.Sqrt(x * x + y * y) - 1) < .1f) return true;
        return new Vector2((p.X - 8) / 3.9f, (p.Y - 28.5f) / 2.5f).Length() < 1 || Near(p, new(4.6f, 22), new(12, 20.6f), 1.5f) ||
            Near(p, new(0, 29), new(0, 37), 1.5f) || Near(p, new(0, 38), new(2.6f, 38), 1.5f) || Near(p, new(0, 46.6f), new(6.4f, 45.4f), 1.7f);
    }

    private static float Smooth(float from, float to, float at)
    {
        var t = Math.Clamp((at - from) / (to - from), 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static bool Near(Vector2 p, Vector2 a, Vector2 b, float far) =>
        Vector2.Distance(p, a + (b - a) * Math.Clamp(Vector2.Dot(p - a, b - a) / (b - a).LengthSquared(), 0, 1)) < far;

    private static EditorImage Draw(Func<Vector2, bool> inside)
    {
        var pixels = new byte[Size * Size * 4];
        for (var i = 0; i < Size * Size; i++)
        {
            var hit = 0;
            for (var k = 0; k < Fine * Fine; k++)
                if (inside(new(i % Size + (k % Fine + .5f) / Fine, i / Size + (k / Fine + .5f) / Fine))) hit++;
            // Enshrouded's native UI shader draws textures with premultiplied alpha: transparent pixels must have RGB = 0.
            var scale = hit / (float)(Fine * Fine);
            (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]) = (
                (byte)MathF.Round(Ink.R * scale),
                (byte)MathF.Round(Ink.G * scale),
                (byte)MathF.Round(Ink.B * scale),
                (byte)MathF.Round(255 * scale));
        }
        return EditorImage.FromRgba(Size, Size, pixels);
    }
}

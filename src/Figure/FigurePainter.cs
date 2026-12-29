// SPDX-License-Identifier: MIT
using System.Numerics;
using Kiln;

namespace RefinedBodies.Figure;

/// <summary>Where one drawing of the body is seen from. <paramref name="Turn"/>: 0 from the front, 90 from the body's side,
/// in degrees. The picture shows <paramref name="Bottom"/> to <paramref name="Top"/> in metres.</summary>
internal readonly record struct FigureCamera(float Turn, float Bottom, float Top);

/// <summary>Draws a shaped body in software: smooth shading, one soft key light, on the tab's dark ground. One painter is used
/// by one thread at a time and keeps its buffers.</summary>
internal sealed class FigurePainter
{
    private const int Fine = 2;   // samples per pixel along each side

    private static readonly Vector3 Dark = new(0.0105f, 0.0115f, 0.014f), Glow = new(0.028f, 0.031f, 0.038f);
    private static readonly byte[] ToByte = [.. Enumerable.Range(0, 4096).Select(i => (byte)MathF.Round(255 * Encoded(i / 4095f)))];

    private Vector3[] _places = [], _normals = [], _seen = [], _facing = [];
    private float[] _depth = [];
    private int[] _what = [];

    /// <summary>Skin once for all angles. Follow the hip and neck when the lengths change, and leave room for
    /// the outstretched hands even in the narrower creator. The legs keep a fixed ground line and scale. The head is close up, and
    /// the arms leave the picture.</summary>
    public byte[][] Paint(BodyMesh mesh, IReadOnlyList<BoneSize> sizes, Color skin, string view, int width, int height)
    {
        if (_places.Length != mesh.Vertices)
        {
            _places = new Vector3[mesh.Vertices];
            _normals = new Vector3[mesh.Vertices];
            _seen = new Vector3[mesh.Vertices];
        }
        var (hips, neck) = mesh.Shape(sizes, _places, _normals);
        var top = _places.Max(p => p.Y);
        var (bottom, upper) = view switch
        {
            "portrait" => (hips - 0.41f, top + 0.03f),
            "torso" => (hips - 0.21f, neck + 0.055f),
            "upper" => (hips - 0.22f, top + 0.025f),
            "head" => (neck - 0.17f, top + 0.03f),
            "legs" => (-0.025f, MathF.Max(1.105f, hips + 0.10f)),
            _ => (-0.03f, top + 0.03f),
        };
        var tones = mesh.Palette.Select(m => m.Skin ? Linear(skin.R, skin.G, skin.B) : m.Tone).ToArray();
        int[] angles = view == "portrait" ? [8] : [0, 40, 90];
        var pictures = new byte[angles.Length][];
        for (var i = 0; i < angles.Length; i++)
        {
            var picture = pictures[i] = new byte[width * height * 4];
            PaintOne(mesh, new(angles[i], bottom, upper), tones, picture, width, height, view == "portrait", view == "head");
        }
        return pictures;
    }

    private void PaintOne(BodyMesh mesh, FigureCamera camera, Vector3[] tones, byte[] picture, int columns, int height, bool portrait, bool close)
    {
        int w = columns * Fine, h = height * Fine;
        if (_depth.Length < w * h)
        {
            _depth = new float[w * h];
            _what = new int[w * h];
            _facing = new Vector3[w * h];
        }
        Array.Fill(_depth, float.MinValue, 0, w * h);

        var (sin, cos) = MathF.SinCos(camera.Turn * MathF.PI / 180);
        var toEye = new Vector3(sin, 0, cos);
        var across = new Vector3(cos, 0, -sin);
        var extent = close ? 0.01f : _places.Max(p => MathF.Abs(Vector3.Dot(p, across)));
        // Use a common portrait width unless wider arms need the extra room.
        var scale = MathF.Min(h / (camera.Top - camera.Bottom), w * 0.485f / (portrait ? MathF.Max(0.62f, extent) : extent));
        var center = portrait ? MathF.Max((camera.Top - 0.03f) * 0.5f, camera.Top - h * 0.5f / scale)
                              : (camera.Top + camera.Bottom) * 0.5f;
        for (var v = 0; v < _places.Length; v++)
        {
            var p = _places[v];
            _seen[v] = new Vector3(Vector3.Dot(p, across) * scale + w * 0.5f, (center - p.Y) * scale + h * 0.5f, Vector3.Dot(p, toEye));
        }

        var triangles = mesh.Triangles;
        for (var t = 0; t < triangles.Length; t += 3)
            Fill(triangles[t], triangles[t + 1], triangles[t + 2], mesh.Materials[triangles[t]], w, h);

        var key = Vector3.Normalize(toEye * 0.73f - across * 0.68f + Vector3.UnitY * 0.9f);
        var fill = Vector3.Normalize(toEye * 0.45f + across * 0.89f + Vector3.UnitY * 0.1f);
        for (var y = 0; y < height; y++)
        {
            var ground = Dark + Glow * (1 - 0.7f * MathF.Abs((y + 0.5f) / height * 2 - 1));
            for (var x = 0; x < columns; x++)
            {
                // inside a surface the pixel's samples share one light; at an edge each has its own
                var first = y * Fine * w + x * Fine;
                Vector3 light = Vector3.Zero, together = Vector3.Zero;
                int covered = 0, same = 0;
                for (var sample = 0; sample < Fine * Fine; sample++)
                {
                    var at = first + sample / Fine * w + sample % Fine;
                    if (_depth[at] == float.MinValue) continue;
                    covered++;
                    together += _facing[at];
                    if (_what[at] == _what[first]) same++;
                }
                if (covered == 0) light = ground;
                else if (same == Fine * Fine) light = Lit(together, tones[_what[first]]);
                else
                {
                    for (var sample = 0; sample < Fine * Fine; sample++)
                    {
                        var at = first + sample / Fine * w + sample % Fine;
                        light += _depth[at] == float.MinValue ? ground : Lit(_facing[at], tones[_what[at]]);
                    }
                    light /= Fine * Fine;
                }
                light = Vector3.Clamp(light, Vector3.Zero, Vector3.One) * 4095;
                var to = (y * columns + x) * 4;
                picture[to] = ToByte[(int)light.X];
                picture[to + 1] = ToByte[(int)light.Y];
                picture[to + 2] = ToByte[(int)light.Z];
                picture[to + 3] = 255;
            }
        }

        Vector3 Lit(Vector3 facing, Vector3 tone)
        {
            var n = Vector3.Normalize(facing);
            var rim = 1 - MathF.Max(0, Vector3.Dot(n, toEye));
            var light = 0.20f + 0.78f * MathF.Max(0, Vector3.Dot(n, key)) + 0.16f * MathF.Max(0, Vector3.Dot(n, fill)) + 0.05f * n.Y;
            return tone * light + new Vector3(0.10f * rim * rim * rim);
        }
    }

    private void Fill(int a, int b, int c, int what, int w, int h)
    {
        Vector3 pa = _seen[a], pb = _seen[b], pc = _seen[c];
        var area = (pb.X - pa.X) * (pc.Y - pa.Y) - (pc.X - pa.X) * (pb.Y - pa.Y);
        if (area > -1e-6f) return;   // seen from behind (y points down here), or no size
        var x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(pa.X, MathF.Min(pb.X, pc.X)) - 0.5f));
        var x1 = Math.Min(w - 1, (int)MathF.Ceiling(MathF.Max(pa.X, MathF.Max(pb.X, pc.X)) - 0.5f));
        var y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(pa.Y, MathF.Min(pb.Y, pc.Y)) - 0.5f));
        var y1 = Math.Min(h - 1, (int)MathF.Ceiling(MathF.Max(pa.Y, MathF.Max(pb.Y, pc.Y)) - 0.5f));
        Vector3 na = _normals[a], nb = _normals[b], nc = _normals[c];
        var bx = (pc.Y - pa.Y) / area;
        var by = -(pc.X - pa.X) / area;
        var cx = -(pb.Y - pa.Y) / area;
        var cy = (pb.X - pa.X) / area;
        var da = -(bx + cx);
        var stepDepth = pa.Z * da + pb.Z * bx + pc.Z * cx;
        var stepFacing = na * da + nb * bx + nc * cx;
        for (var y = y0; y <= y1; y++)
        {
            var wb = (x0 + 0.5f - pa.X) * bx + (y + 0.5f - pa.Y) * by;
            var wc = (x0 + 0.5f - pa.X) * cx + (y + 0.5f - pa.Y) * cy;
            var wa = 1 - wb - wc;
            // the part of the row that all three edges leave
            float from = 0, to = x1 - x0;
            Clip(wa, da, ref from, ref to);
            Clip(wb, bx, ref from, ref to);
            Clip(wc, cx, ref from, ref to);
            if (from > to) continue;
            var start = (int)MathF.Ceiling(from);
            var depth = wa * pa.Z + wb * pb.Z + wc * pc.Z + start * stepDepth;
            var facing = na * wa + nb * wb + nc * wc + start * stepFacing;
            var end = y * w + x0 + (int)to;
            for (var at = y * w + x0 + start; at <= end; at++, depth += stepDepth, facing += stepFacing)
            {
                if (depth <= _depth[at]) continue;
                _depth[at] = depth;
                _what[at] = what;
                _facing[at] = facing;
            }
        }
    }

    // where a weight that starts at "at" and grows by "step" per pixel is not below 0 (a hair less, so that no seam opens)
    private static void Clip(float at, float step, ref float from, ref float to)
    {
        const float hair = 1e-4f;
        if (step > 0) from = MathF.Max(from, (-hair - at) / step);
        else if (step < 0) to = MathF.Min(to, (-hair - at) / step);
        else if (at < -hair) to = -1;
    }

    private static Vector3 Linear(byte r, byte g, byte b) => new(Decoded(r / 255f), Decoded(g / 255f), Decoded(b / 255f));

    private static float Decoded(float v) => v <= 0.04045f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f);

    private static float Encoded(float v) => v <= 0.0031308f ? v * 12.92f : 1.055f * MathF.Pow(v, 1 / 2.4f) - 0.055f;
}

// SPDX-License-Identifier: MIT
using System.Numerics;
using System.Runtime.InteropServices;
using Kiln;

namespace RefinedBodies.Figure;

internal readonly record struct BodyMaterial(bool Skin, Vector3 Tone);

/// <summary>A small body of our own on the player's skeleton, and the same reshaping of it as Kiln does with the real one
/// (native/services/visuals/body_proportions_core.h): a bone's length moves what hangs on it, its thickness widens what
/// is skinned to it, the head is one block, and the feet stay on the ground. y is up, +z is forward. Immutable.</summary>
internal sealed class BodyMesh
{
    private const int Pelvis = 1, Head = 17, FirstLoose = 100;
    private static readonly int[] Toes = [5, 9];

    private readonly int[] _parent = new int[BodyJoints.Count];
    private readonly Bone[] _local = new Bone[BodyJoints.Count];
    private readonly Bone[] _inverseBind = new Bone[BodyJoints.Count];
    private readonly bool[] _inHead = new bool[BodyJoints.Count];
    private readonly Vector3[] _places, _normals;
    private readonly byte[] _joints;
    private readonly float[] _weights;

    /// <summary>Reads a file tools/sync_data.py wrote; the layout is described there.</summary>
    public BodyMesh(ReadOnlySpan<byte> file)
    {
        if (!file.StartsWith("FIG2"u8)) throw new InvalidDataException("not a preview body");
        var r = new NetReader(file[4..]);
        var vertices = r.Int32();
        var triangles = r.Int32();
        Palette = new BodyMaterial[r.Int32()];
        for (var i = 0; i < Palette.Length; i++) Palette[i] = new BodyMaterial(r.Bool(), Place(ref r));
        for (var i = 0; i < BodyJoints.Count; i++)
        {
            _parent[i] = r.Int32();
            var turn = new[] { r.Single(), r.Single(), r.Single(), r.Single(), r.Single(), r.Single(), r.Single(), r.Single(), r.Single() };
            _local[i] = new Bone(new(turn[0], turn[3], turn[6]), new(turn[1], turn[4], turn[7]), new(turn[2], turn[5], turn[8]), Place(ref r));
            var b = new float[12];
            for (var k = 0; k < 12; k++) b[k] = r.Single();
            _inverseBind[i] = new Bone(new(b[0], b[4], b[8]), new(b[1], b[5], b[9]), new(b[2], b[6], b[10]), new(b[3], b[7], b[11]));
            if (_parent[i] >= i) throw new InvalidDataException("a preview body's joints must follow their parents");
            _inHead[i] = _parent[i] >= 0 && (_parent[i] == Head || _inHead[_parent[i]]);
        }
        _places = new Vector3[vertices];
        _normals = new Vector3[vertices];
        _joints = new byte[vertices * 4];
        _weights = new float[vertices * 4];
        Materials = new int[vertices];
        for (var i = 0; i < vertices; i++)
        {
            _places[i] = Place(ref r);
            _normals[i] = Place(ref r);
            for (var k = 0; k < 4; k++) _joints[i * 4 + k] = r.Byte();
            for (var k = 0; k < 4; k++) _weights[i * 4 + k] = r.Single();
            Materials[i] = r.Int32();
        }
        Triangles = MemoryMarshal.Cast<byte, int>(r.Raw(triangles * 12)).ToArray();

        static Vector3 Place(ref NetReader r) => new(r.Single(), r.Single(), r.Single());
    }

    public static BodyMesh Female { get; } = new(Assets.Bytes("preview-female.bin"));

    public static BodyMesh Male { get; } = new(Assets.Bytes("preview-male.bin"));

    public static BodyMesh Of(BodyType body) => body == BodyType.Male ? Male : Female;

    public int Vertices => _places.Length;

    /// <summary>Three vertices each, counterclockwise from outside.</summary>
    public int[] Triangles { get; }

    /// <summary>What each vertex is made of.</summary>
    public int[] Materials { get; }
    public BodyMaterial[] Palette { get; }

    /// <summary>The body with these bone sizes (<see cref="BodyJoints.Sizes"/>), standing on y = 0.</summary>
    public (float Hips, float Neck) Shape(IReadOnlyList<BoneSize> sizes, Vector3[] places, Vector3[] normals)
    {
        var local = (Bone[])_local.Clone();
        var game = World(_local);
        if (sizes[Head] is var head && (head.Length != 1 || head.Thickness != 1))
        {
            // the head's own size moves everything in it as one block
            var size = new Vector3(head.Length, head.Thickness, head.Thickness);
            var toHead = game[Head].Inverse();
            for (var i = 0; i < local.Length; i++)
            {
                if (!_inHead[i]) continue;
                var up = toHead.Then(game[_parent[i]]);
                var from = _parent[i] == Head ? Vector3.Zero : up.Origin;
                local[i] = local[i] with { Origin = up.InverseTurn((toHead.Then(game[i]).Origin - from) * size) };
            }
        }
        for (var i = 1; i < FirstLoose; i++)
            if (_parent[i] >= 0 && !_inHead[i])
            {
                var up = sizes[_parent[i]];
                local[i] = local[i] with { Origin = local[i].Origin * new Vector3(up.Length, up.Thickness, up.Thickness) };
            }

        var world = World(local);
        var lift = new Vector3(0, Lowest(game) - Lowest(world), 0);
        var root = game[0];
        local[Pelvis] = local[Pelvis] with
        {
            Origin = local[Pelvis].Origin + new Vector3(Vector3.Dot(root.X, lift), Vector3.Dot(root.Y, lift), Vector3.Dot(root.Z, lift)),
        };
        world = World(local);

        var skin = new Bone[world.Length];
        for (var i = 0; i < skin.Length; i++)
        {
            var thick = sizes[i].Thickness;
            // the head's and the shoulders' bones widen along themselves too
            var along = i is >= Head and <= 38 or 39 or 69 ? thick : 1;
            var w = world[i];
            skin[i] = (w with { X = w.X * along, Y = w.Y * thick, Z = w.Z * thick }).Then(_inverseBind[i]);
        }

        var ground = float.MaxValue;
        for (var v = 0; v < _places.Length; v++)
        {
            var m = default(Bone);
            for (var k = v * 4; k < v * 4 + 4; k++)
            {
                var weight = _weights[k];
                if (weight == 0) continue;
                ref readonly var s = ref skin[_joints[k]];
                m = new Bone(m.X + s.X * weight, m.Y + s.Y * weight, m.Z + s.Z * weight, m.Origin + s.Origin * weight);
            }
            var p = _places[v];
            var n = _normals[v];
            places[v] = m.X * p.X + m.Y * p.Y + m.Z * p.Z + m.Origin;
            normals[v] = Vector3.Normalize(Vector3.Cross(m.Y, m.Z) * n.X + Vector3.Cross(m.Z, m.X) * n.Y + Vector3.Cross(m.X, m.Y) * n.Z);
            ground = Math.Min(ground, places[v].Y);
        }
        for (var v = 0; v < places.Length; v++) places[v].Y -= ground;
        return (world[Pelvis].Origin.Y - ground, world[16].Origin.Y - ground);
    }

    private Bone[] World(Bone[] local)
    {
        var world = new Bone[local.Length];
        for (var i = 0; i < local.Length; i++) world[i] = _parent[i] < 0 ? local[i] : world[_parent[i]].Then(local[i]);
        return world;
    }

    private static float Lowest(Bone[] world) => Toes.Min(t => world[t].Origin.Y);

    /// <summary>Three axes and a place, as columns.</summary>
    private readonly record struct Bone(Vector3 X, Vector3 Y, Vector3 Z, Vector3 Origin)
    {
        public Bone Then(in Bone b) => new(Turn(b.X), Turn(b.Y), Turn(b.Z), Turn(b.Origin) + Origin);

        public Vector3 Turn(Vector3 v) => X * v.X + Y * v.Y + Z * v.Z;

        public Vector3 InverseTurn(Vector3 v)
        {
            var a = Vector3.Cross(Y, Z);
            return new Vector3(Vector3.Dot(a, v), Vector3.Dot(Vector3.Cross(Z, X), v), Vector3.Dot(Vector3.Cross(X, Y), v)) / Vector3.Dot(X, a);
        }

        public Bone Inverse()
        {
            var x = InverseTurn(Vector3.UnitX);
            var y = InverseTurn(Vector3.UnitY);
            var z = InverseTurn(Vector3.UnitZ);
            return new Bone(x, y, z, -InverseTurn(Origin));
        }
    }
}

// SPDX-License-Identifier: MIT
using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace RefinedBodies.Offline;

/// <summary>
/// The body as tools/assemble.py put it together, and its levels in the distance (tools/levels.py). Up to 0.3.5 the body had only the near one, and nothing said
/// so. They are read where tools/from_package.py puts them, or in the folder that RB_STAGE names (then it has to be there). Without either the tests are left out.
/// </summary>
public sealed class LevelTests
{
    private static readonly string[] Lights = ["", "unlit-", "strong-"];

    /// <summary>The pieces that come once more without their bandages (since 1.1.1).</summary>
    private static readonly string[] Bare = ["upper-arms-bare", "lower-arms-bare", "hands-bare", "lower-legs-bare", "feet-bare"];

    /// <summary>A point as the game sees it: place, normal, place on the sheet, joints, weights, byte for byte.</summary>
    private sealed record Mesh(string Material, string[] Points, (int X, int Y, int Z)[] Places, int[] Triangles)
    {
        /// <summary>Lines where the surface ends: an odd number of triangles. One, or three at the top of the neck, where two lie on top of each other (tools/necks.py).</summary>
        public IEnumerable<((int, int, int) A, (int, int, int) B)> Edges() => Enumerable.Range(0, Triangles.Length)
            .Select(i => (Places[Triangles[i]], Places[Triangles[i % 3 == 2 ? i - 2 : i + 1]]))
            .Select(e => e.Item1.CompareTo(e.Item2) < 0 ? e : (e.Item2, e.Item1)).GroupBy(e => e).Where(g => g.Count() % 2 == 1).Select(g => g.Key);
    }

    private static string Stage()
    {
        var asked = Environment.GetEnvironmentVariable("RB_STAGE");
        var repo = Path.GetDirectoryName(Look.Folder)!;
        var folder = Path.Combine(repo, asked ?? (Directory.Exists(Path.Combine(repo, "models")) ? "." : "stage-next"));
        if (asked is null) Assert.SkipUnless(Directory.Exists(folder), "no models here: python3 tools/from_package.py PACKAGE.kiln");
        return folder;
    }

    /// <summary>The files of each part: the look's, and for her those of the "worn" step in assets/cook.json, as a look has levels for "model" only.</summary>
    private static Dictionary<(string Sex, string Part), (string[] Models, double[] Sizes)> Files(string stage)
    {
        using var blocks = JsonDocument.Parse(File.ReadAllText(Path.Combine(stage, "blocks", "body.json")));
        using var cook = JsonDocument.Parse(File.ReadAllText(Path.Combine(stage, "assets", "cook.json")));
        var worn = cook.RootElement.GetProperty("steps").EnumerateArray().Where(s => s.GetProperty("op").GetString() == "worn").ToDictionary(s => s.GetProperty("model").GetString()!);
        var files = new Dictionary<(string, string), (string[], double[])>();
        foreach (var part in blocks.RootElement.GetProperty("bodyParts").EnumerateObject())
        {
            var look = part.Value.GetProperty("look");
            if (!look.TryGetProperty("female", out var hers)) continue;                       // a head
            Assert.True(worn.TryGetValue(hers.GetString()!, out var step), $"{part.Name}: no step for her levels");
            Assert.True(JsonElement.DeepEquals(look.GetProperty("materials"), step.GetProperty("materials")), $"{part.Name}: her levels wear other materials than the near one");
            foreach (var (sex, near, levels) in new[] { ("male", look.GetProperty("model"), look), ("female", hers, step) })
            {
                Assert.True(levels.TryGetProperty("lods", out var lods), $"{part.Name}, {sex}: only the near level");
                var sizes = levels.GetProperty("pixelSizes").EnumerateArray().Select(x => x.GetDouble()).ToArray();
                Assert.Equal(lods.GetArrayLength() + 1, sizes.Length);
                Assert.Equal(0, sizes[0]);
                Assert.Equal(sizes.Order().Distinct(), sizes);
                files.Add((sex, part.Name), ([near.GetString()!, .. lods.EnumerateArray().Select(x => x.GetString()!)], sizes));
            }
        }
        return files;
    }

    private static Mesh[] Read(string path)
    {
        var data = File.ReadAllBytes(path);
        var length = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(12));
        using var doc = JsonDocument.Parse(data.AsMemory(20, length));
        var root = doc.RootElement;
        (int At, int Size, int Count) Array(JsonElement index)
        {
            var a = root.GetProperty("accessors")[index.GetInt32()];
            var view = root.GetProperty("bufferViews")[a.GetProperty("bufferView").GetInt32()];
            var width = a.GetProperty("type").GetString() switch { "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, _ => 4 } * a.GetProperty("componentType").GetInt32() switch { 5120 or 5121 => 1, 5122 or 5123 => 2, _ => 4 };
            var at = 28 + length + (view.TryGetProperty("byteOffset", out var o) ? o.GetInt32() : 0) + (a.TryGetProperty("byteOffset", out var p) ? p.GetInt32() : 0);
            return (at, width, a.GetProperty("count").GetInt32());
        }
        return [.. root.GetProperty("meshes").EnumerateArray().SelectMany(m => m.GetProperty("primitives").EnumerateArray()).Select(p =>
        {
            var has = p.GetProperty("attributes");
            var arrays = new[] { "POSITION", "NORMAL", "TEXCOORD_0", "JOINTS_0", "WEIGHTS_0" }.Select(n => Array(has.GetProperty(n))).ToArray();
            var (start, size, count) = Array(p.GetProperty("indices"));
            int Place(int point, int axis) => (int)MathF.Round(BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(arrays[0].At + point * 12 + axis * 4)) * 1e6f);
            return new Mesh(root.GetProperty("materials")[p.GetProperty("material").GetInt32()].GetProperty("name").GetString()!,
                [.. Enumerable.Range(0, arrays[0].Count).Select(i => string.Concat(arrays.Select(a => Convert.ToHexString(data, a.At + i * a.Size, a.Size))))],
                [.. Enumerable.Range(0, arrays[0].Count).Select(i => (Place(i, 0), Place(i, 1), Place(i, 2)))],
                [.. Enumerable.Range(0, count).Select(i => size == 2 ? BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(start + i * 2)) : BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(start + i * 4)))]);
        })];
    }

    [Fact]
    public void Every_part_of_both_bodies_has_levels_in_the_distance() => CheckLevels(Stage());

    [Fact]
    public void A_light_with_fewer_levels_or_other_sizes_fails_the_check()
    {
        var dir = Directory.CreateTempSubdirectory("level-tests-").FullName;
        try
        {
            WriteStage(dir);
            CheckLevels(dir);

            WriteStage(dir, dropLast: ("male", "strong-body-hands"));
            Assert.Contains("strong-body-hands, male: 5 levels", Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => CheckLevels(dir)).Message);

            WriteStage(dir, dropLast: ("female", "strong-body-hands"));
            Assert.Contains("strong-body-hands, female: 5 levels", Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => CheckLevels(dir)).Message);

            WriteStage(dir, dropLast: ("male", "body-hands"));
            Assert.Contains("body-hands has 5", Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => CheckLevels(dir)).Message);

            WriteStage(dir, shiftSize: ("male", "strong-body-hands"));
            Assert.Contains("strong-body-hands, male: other pixel sizes", Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => CheckLevels(dir)).Message);
        }
        finally { Directory.Delete(dir, true); }
    }

    private static void CheckLevels(string stage)
    {
        var files = Files(stage);
        Assert.Equal((11 + Bare.Length) * 2 * Lights.Length, files.Count);
        Assert.All(Bare, b => Assert.True(files.ContainsKey(("female", "body-" + b)), b));
        foreach (var ((sex, part), (levels, _)) in files)
        {
            Assert.True(levels.Length >= 5, $"{part}, {sex}: {levels.Length} levels");
            var triangles = levels.Select(f => Read(Path.Combine(stage, f)).Sum(m => m.Triangles.Length / 3)).ToArray();
            for (var i = 1; i < triangles.Length; i++) Assert.True(triangles[i] <= triangles[i - 1], $"{levels[i]} has more triangles than the level before");
            Assert.True(triangles[^1] * 4 < triangles[0], $"{part}, {sex}: {triangles[^1]} of {triangles[0]} triangles left in the farthest level");
        }
        // Kiln 33.42 cooks a file once: each light has files of its own, and they are the same models
        foreach (var ((sex, part), (levels, sizes)) in files.Where(f => f.Key.Part.StartsWith("body-")))
            foreach (var light in Lights[1..])
            {
                var (other, otherSizes) = files[(sex, light + part)];
                Assert.True(levels.Length == other.Length, $"{light}{part}, {sex}: {other.Length} levels, {part} has {levels.Length}");
                Assert.True(sizes.SequenceEqual(otherSizes), $"{light}{part}, {sex}: other pixel sizes than {part}");
                foreach (var (a, b) in levels.Zip(other)) Assert.Equal(File.ReadAllBytes(Path.Combine(stage, a)), File.ReadAllBytes(Path.Combine(stage, b)));
            }
    }

    private static void WriteStage(string dir, (string Sex, string Part)? dropLast = null, (string Sex, string Part)? shiftSize = null)
    {
        string[] parts = ["neck", "collar", "chest", "waist", "crotch", "upper-arms", "lower-arms", "hands", "upper-legs", "lower-legs", "feet", .. Bare];
        int[] counts = [20, 10, 5, 3, 2, 1];
        double[] baseSizes = [0, 0.0014, 0.0028, 0.0056, 0.0112, 0.0224];
        var meshes = counts.Select(Glb).ToArray();
        var bodyParts = new Dictionary<string, object>();
        var steps = new List<object>();

        foreach (var light in Lights)
        {
            var prefix = light.Length == 0 ? "" : light[..^1] + "/";
            var materials = new Dictionary<string, string> { ["skin"] = light + "skin" };
            foreach (var p in parts)
            {
                var name = light + "body-" + p;
                string[] FilesFor(string sex) => [$"models/{prefix}{sex}/{p}.glb", .. Enumerable.Range(1, counts.Length - 1).Select(i => $"models/{prefix}{sex}/{p}-l{i}.glb")];
                double[] SizesFor(string sex, int len)
                {
                    var s = baseSizes[..len].ToArray();
                    if (shiftSize == (sex, name)) s[^1] *= 2;
                    return s;
                }
                foreach (var sex in new[] { "male", "female" })
                {
                    var paths = FilesFor(sex);
                    for (var i = 0; i < paths.Length; i++)
                    {
                        var full = Path.Combine(dir, paths[i]);
                        if (!File.Exists(full)) { Directory.CreateDirectory(Path.GetDirectoryName(full)!); File.WriteAllBytes(full, meshes[i]); }
                    }
                }
                var male = FilesFor("male");
                var maleLen = dropLast == ("male", name) ? male.Length - 1 : male.Length;
                var female = FilesFor("female");
                var femaleLen = dropLast == ("female", name) ? female.Length - 1 : female.Length;
                bodyParts[name] = new
                {
                    look = new { model = male[0], female = female[0], lods = male[1..maleLen], pixelSizes = SizesFor("male", maleLen), materials }
                };
                steps.Add(new { op = "worn", model = female[0], lods = female[1..femaleLen], pixelSizes = SizesFor("female", femaleLen), materials });
            }
        }
        Directory.CreateDirectory(Path.Combine(dir, "blocks"));
        Directory.CreateDirectory(Path.Combine(dir, "assets"));
        File.WriteAllText(Path.Combine(dir, "blocks", "body.json"), JsonSerializer.Serialize(new { bodyParts }));
        File.WriteAllText(Path.Combine(dir, "assets", "cook.json"), JsonSerializer.Serialize(new { steps }));
    }

    private static byte[] Glb(int triangles)
    {
        var binLen = (120 + triangles * 6 + 3) & ~3;
        var json = JsonSerializer.SerializeToUtf8Bytes(new
        {
            asset = new { version = "2.0" },
            materials = new[] { new { name = "skin" } },
            meshes = new[] { new { primitives = new[] { new { material = 0, indices = 5, attributes = new { POSITION = 0, NORMAL = 1, TEXCOORD_0 = 2, JOINTS_0 = 3, WEIGHTS_0 = 4 } } } } },
            bufferViews = new[]
            {
                new { buffer = 0, byteOffset = 0, byteLength = 36 },
                new { buffer = 0, byteOffset = 36, byteLength = 36 },
                new { buffer = 0, byteOffset = 72, byteLength = 24 },
                new { buffer = 0, byteOffset = 96, byteLength = 12 },
                new { buffer = 0, byteOffset = 108, byteLength = 12 },
                new { buffer = 0, byteOffset = 120, byteLength = triangles * 6 },
            },
            accessors = new[]
            {
                new { bufferView = 0, componentType = 5126, count = 3, type = "VEC3" },
                new { bufferView = 1, componentType = 5126, count = 3, type = "VEC3" },
                new { bufferView = 2, componentType = 5126, count = 3, type = "VEC2" },
                new { bufferView = 3, componentType = 5121, count = 3, type = "VEC4" },
                new { bufferView = 4, componentType = 5121, count = 3, type = "VEC4" },
                new { bufferView = 5, componentType = 5123, count = triangles * 3, type = "SCALAR" },
            },
        });
        var jsonLen = (json.Length + 3) & ~3;
        var glb = new byte[28 + jsonLen + binLen];
        "glTF"u8.CopyTo(glb);
        BinaryPrimitives.WriteInt32LittleEndian(glb.AsSpan(4), 2);
        BinaryPrimitives.WriteInt32LittleEndian(glb.AsSpan(8), glb.Length);
        BinaryPrimitives.WriteInt32LittleEndian(glb.AsSpan(12), jsonLen);
        "JSON"u8.CopyTo(glb.AsSpan(16));
        json.CopyTo(glb, 20);
        Array.Fill(glb, (byte)' ', 20 + json.Length, jsonLen - json.Length);
        BinaryPrimitives.WriteInt32LittleEndian(glb.AsSpan(20 + jsonLen), binLen);
        "BIN\0"u8.CopyTo(glb.AsSpan(24 + jsonLen));
        for (var i = 0; i < triangles * 3; i++) BinaryPrimitives.WriteUInt16LittleEndian(glb.AsSpan(28 + jsonLen + 120 + i * 2), (ushort)(i % 3));
        return glb;
    }

    [Theory]
    [InlineData("male", false)]
    [InlineData("female", false)]
    [InlineData("male", true)]
    [InlineData("female", true)]
    public void The_rings_between_the_parts_are_the_same_in_every_level(string sex, bool bare)
    {
        var stage = Stage();
        var parts = Files(stage).Where(f => f.Key.Sex == sex && f.Key.Part.StartsWith("body-") && Worn(f.Key.Part, bare)).ToDictionary(f => f.Key.Part, f => f.Value.Models.Select(l => Read(Path.Combine(stage, l))).ToArray());
        var edges = parts.ToDictionary(p => p.Key, p => Ends(p.Value[0]));
        foreach (var head in Directory.GetDirectories(Path.Combine(stage, "models"), $"head-{sex}-*")) edges[head] = Ends(Read(Path.Combine(head, "l0.glb")).Where(m => m.Material.Contains("skin")));
        foreach (var (part, levels) in parts)
        {
            // on an edge of this part, and on one of another part or head: there two models meet
            var ring = edges[part].Where(p => edges.Any(e => e.Key != part && e.Value.Contains(p))).ToHashSet();
            Assert.True(ring.Count >= 30, $"{part}: {ring.Count} points on its rings");
            var near = Ring(levels[0], ring);
            for (var i = 1; i < levels.Length; i++)
            {
                var far = Ring(levels[i], ring);
                Assert.True(near.Points.SetEquals(far.Points), $"{part}, {sex}, level {i}: other points, joints or weights on its rings than near");
                Assert.True(near.Lines.IsSubsetOf(far.Lines), $"{part}, {sex}, level {i}: a line of its rings is gone");     // more are fine: a hem may run straight between two of them
            }
        }

        // one body at a time: a piece with bandages never meets the same one without
        static bool Worn(string part, bool bare) => part.EndsWith("-bare") ? bare : !bare || !Bare.Contains(part["body-".Length..] + "-bare");
        static HashSet<(int, int, int)> Ends(IEnumerable<Mesh> meshes) => [.. meshes.SelectMany(m => m.Edges()).SelectMany(e => new[] { e.A, e.B })];
        // of a point: its place (24 letters), and after its normal and its place on the sheet (40) its joints and weights
        static (HashSet<string> Points, HashSet<((int, int, int), (int, int, int))> Lines) Ring(Mesh[] meshes, HashSet<(int, int, int)> ring) => (
            [.. meshes.SelectMany(m => m.Points.Where((_, i) => ring.Contains(m.Places[i])).Select(p => m.Material + p[..24] + p[64..]))],
            [.. meshes.SelectMany(m => m.Edges()).Where(e => ring.Contains(e.A) && ring.Contains(e.B))]);
    }

    [Fact]
    public void A_level_has_only_points_of_the_near_one_so_sliders_and_light_work_in_it()
    {
        var stage = Stage();
        foreach (var ((sex, part), (levels, _)) in Files(stage).Where(f => f.Key.Part.StartsWith("body-")))
        {
            var near = Read(Path.Combine(stage, levels[0]));
            foreach (var file in levels[1..])
            {
                var far = Read(Path.Combine(stage, file));
                Assert.Equal(near.Select(m => m.Material), far.Select(m => m.Material));
                foreach (var (a, b) in near.Zip(far))
                {
                    // all but the place (12 bytes, 24 letters): what lies under a piece of underwear lies deeper there, so that it doesn't come through
                    var known = a.Points.Select(p => p[24..]).ToHashSet();
                    Assert.True(b.Points.All(p => known.Contains(p[24..])), $"{file}: {b.Material} has points the near level hasn't");
                    var there = a.Points.ToHashSet();
                    var moved = b.Points.Count(p => !there.Contains(p));
                    if (near.Length == 1) Assert.True(moved == 0, $"{file}: {moved} points moved, and no underwear covers them");
                }
            }
        }
    }
}

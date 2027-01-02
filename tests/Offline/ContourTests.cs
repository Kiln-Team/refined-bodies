// SPDX-License-Identifier: MIT
using System.Numerics;
using Kiln;
using RefinedBodies.Editor;
using RefinedBodies.Figure;
using RefinedBodies.Net;
using Limits = RefinedBodies.Net.Limits;

namespace RefinedBodies.Offline;

public sealed class ContourTests
{
    private static readonly FigureBook Book = FigureBook.Embedded;

    [Fact]
    public void All_contour_sliders_round_trip_exact_across_full_range()
    {
        var cases = new[]
        {
            // Female: Small A/B, Default C, Large DD, Extra Full F, plus lift & spacing combos
            (BreastSize: -100, BreastLift: 0, BreastSpacing: 0, PenisLen: 0, PenisGirth: 0, PenisAngle: 0, Scrotum: 0, Glutes: 0),
            (BreastSize: 0, BreastLift: 0, BreastSpacing: 0, PenisLen: 0, PenisGirth: 0, PenisAngle: 0, Scrotum: 0, Glutes: 0),
            (BreastSize: 50, BreastLift: 0, BreastSpacing: 0, PenisLen: 0, PenisGirth: 0, PenisAngle: 0, Scrotum: 0, Glutes: 0),
            (BreastSize: 100, BreastLift: 0, BreastSpacing: 0, PenisLen: 0, PenisGirth: 0, PenisAngle: 0, Scrotum: 0, Glutes: 0),
            (BreastSize: 65, BreastLift: -45, BreastSpacing: 80, PenisLen: 0, PenisGirth: 0, PenisAngle: 0, Scrotum: 0, Glutes: 75),
            (BreastSize: -35, BreastLift: 90, BreastSpacing: -60, PenisLen: 0, PenisGirth: 0, PenisAngle: 0, Scrotum: 0, Glutes: -50),
            // Male: Length, Girth, Angle, Scrotum, Glutes combos
            (BreastSize: 0, BreastLift: 0, BreastSpacing: 0, PenisLen: -100, PenisGirth: -100, PenisAngle: -100, Scrotum: -100, Glutes: -100),
            (BreastSize: 0, BreastLift: 0, BreastSpacing: 0, PenisLen: 100, PenisGirth: 100, PenisAngle: 100, Scrotum: 100, Glutes: 100),
            (BreastSize: 0, BreastLift: 0, BreastSpacing: 0, PenisLen: 45, PenisGirth: -30, PenisAngle: 65, Scrotum: 35, Glutes: 40),
            (BreastSize: 0, BreastLift: 0, BreastSpacing: 0, PenisLen: -55, PenisGirth: 85, PenisAngle: -40, Scrotum: -25, Glutes: 15),
        };

        foreach (var c in cases)
        {
            int[] input = [c.BreastSize, c.BreastLift, c.BreastSpacing, c.PenisLen, c.PenisGirth, c.PenisAngle, c.Scrotum, c.Glutes, 0, 0, 0, 0, 0];
            var shape = ContourBook.With(BodyShape.Normal, input, _ => []);
            var back = ContourBook.Values(shape);
            Assert.Equal(input, back);
        }
    }

    [Fact]
    public void Every_step_of_every_contour_slider_comes_back()
    {
        static void Same(params (int Part, int Value)[] set)
        {
            var values = ContourBook.Zero();
            foreach (var (part, value) in set) values[part] = value;
            Assert.Equal(values, ContourBook.Values(ContourBook.With(BodyShape.Normal, values, _ => [])));
        }

        for (var a = FigureBook.Least; a <= FigureBook.Most; a++)
        {
            Same((ContourBook.PenisAngle, a), (ContourBook.Scrotum, a), (ContourBook.GluteSize, a));
            for (var b = FigureBook.Least; b <= FigureBook.Most; b++)
            {
                Same((ContourBook.PenisLength, a), (ContourBook.PenisGirth, b));
                Same((ContourBook.BreastSize, a), (ContourBook.BreastLift, b), (ContourBook.BreastSpacing, -b));
            }
        }
    }

    /// <summary>Every mix of the six sliders of the glutes and hips comes back. Each is read from a number that only it changes, or only it and the size, so each with
    /// every size is every mix; and a hundred thousand of them in full.</summary>
    [Fact]
    public void Every_mix_of_the_six_lower_sliders_comes_back()
    {
        static void Same(int size, int lift, int apart, int round, int curve, int hips)
        {
            var values = ContourBook.Zero();
            (values[ContourBook.GluteSize], values[ContourBook.GluteLift], values[ContourBook.GluteSeparation], values[ContourBook.GluteRoundness], values[ContourBook.GluteThighCurve], values[ContourBook.HipWidth]) =
                (size, lift, apart, round, curve, hips);
            var shape = ContourBook.With(BodyShape.Normal, values, _ => []);
            Assert.True(values.AsSpan().SequenceEqual(ContourBook.Values(shape)), $"{string.Join(", ", values[7..])} came back as {string.Join(", ", ContourBook.Values(shape)[7..])}");
            // and again from what came back: saved a second time it is the same to the last bit
            Assert.Same(shape, ContourBook.With(shape, values, _ => []));
        }

        for (var size = FigureBook.Least; size <= FigureBook.Most; size++)
            for (var v = FigureBook.Least; v <= FigureBook.Most; v++) Same(size, v, -v, v, -v, v);
        foreach (var a in new[] { -100, 0, 100 })
            foreach (var b in new[] { -100, 0, 100 })
                foreach (var c in new[] { -100, 0, 100 })
                    foreach (var d in new[] { -100, 0, 100 })
                        foreach (var e in new[] { -100, 0, 100 })
                            foreach (var f in new[] { -100, 0, 100 }) Same(a, b, c, d, e, f);
        // all 41^6 mixes of the steps of 5 are too many; RB_MIXES: how many of them, picked at random, for once (100,000 without it)
        var many = int.TryParse(Environment.GetEnvironmentVariable("RB_MIXES"), out var asked) ? asked : 100_000;
        Parallel.For(0, 8, part =>
        {
            var random = new Random(111 + part);
            int Any() => part % 2 == 0 ? random.Next(FigureBook.Least, FigureBook.Most + 1) : 5 * random.Next(FigureBook.Least / 5, FigureBook.Most / 5 + 1);
            for (var i = 0; i < many / 8; i++) Same(Any(), Any(), Any(), Any(), Any(), Any());
        });
    }

    [Fact]
    public void Each_of_the_six_moves_what_is_its_own_and_both_sides_alike()
    {
        static Dictionary<string, BoneAdjustment> Of(int part, int value)
        {
            var values = ContourBook.Zero();
            values[part] = value;
            return ContourBook.ComputeBones(values).Where(b => !b.Value.IsNormal).ToDictionary();
        }
        foreach (var part in ContourBook.LowerParts)
            foreach (var value in new[] { -100, -35, 50, 100 })
            {
                var bones = Of(part, value);
                string[] moved = part switch { ContourBook.GluteThighCurve or ContourBook.HipWidth => ["glute_L", "glute_R", "thigh_soft_L", "thigh_soft_R"], _ => ["glute_L", "glute_R"] };
                Assert.Equal(moved, bones.Keys.Order());
                foreach (var left in moved.Where(b => b.EndsWith('L')))
                {
                    var (l, r) = (bones[left], bones[left[..^1] + "R"]);
                    Assert.Equal(l.Scale, r.Scale);
                    Assert.Equal((l.Rotation.X, -l.Rotation.Y, -l.Rotation.Z), (r.Rotation.X, r.Rotation.Y, r.Rotation.Z));
                    if (left == "glute_L") Assert.Equal((l.Offset.X, -l.Offset.Y, l.Offset.Z), (r.Offset.X, r.Offset.Y, r.Offset.Z));
                }
            }
        // up, apart, rounder, fuller below, wider: the way each name says
        Assert.True(Of(ContourBook.GluteLift, 100)["glute_L"].Offset.X > 0 && ContourBook.PitchXDegFromQuaternion(Of(ContourBook.GluteLift, 100)["glute_L"].Rotation) > 0);
        Assert.True(Of(ContourBook.GluteSeparation, 100)["glute_L"].Offset.Y > 0 && Of(ContourBook.GluteSeparation, -100)["glute_L"].Offset.Y < 0);
        Assert.Equal(1f, Of(ContourBook.GluteRoundness, 100)["glute_L"].Scale.Y);
        Assert.True(Of(ContourBook.GluteRoundness, 100)["glute_L"].Scale.Z > 1.1f && Of(ContourBook.GluteRoundness, -100)["glute_L"].Scale.Z < .9f);
        Assert.True(Of(ContourBook.GluteThighCurve, 100)["thigh_soft_L"].Scale.Y > 1.1f && Of(ContourBook.GluteThighCurve, -100)["thigh_soft_L"].Scale.Y < .92f);
        Assert.True(Of(ContourBook.HipWidth, 100)["thigh_soft_L"].Scale.X > 1.05f && Of(ContourBook.HipWidth, -100)["thigh_soft_L"].Scale.X < .95f);
        // a way in the world is as long in the thigh's own frame
        Assert.Equal(.014f, ContourBook.ThighOffset(.014f, 0, 0, left: true).Length(), 5);
        Assert.Equal(.009f, ContourBook.ThighOffset(0, 0, -.009f, left: false).Length(), 5);
    }

    /// <summary>What a character has that was saved with the one slider "glutes", by the first 1.1.1 (the same numbers as today) and by 1.1.0 (others).</summary>
    [Fact]
    public void A_character_saved_with_the_one_slider_has_that_size_and_0_for_the_others()
    {
        for (var v = FigureBook.Least; v <= FigureBook.Most; v++)
        {
            var t = MathF.Abs(v) / 100f;
            float At(float a, float b, float c, float d) => v <= 0 ? a + (b - a) * ((v + 100) / 100f) : v <= 50 ? b + (c - b) * (v / 50f) : c + (d - c) * ((v - 50) / 50f);
            BoneAdjustment first = new()
            {
                Scale = new(At(.90f, 1f, 1.07f, 1.14f), At(.82f, 1f, 1.12f, 1.23f), At(.91f, 1f, 1.10f, 1.19f)),
                Offset = ContourBook.OffsetFromGltfWorld(At(0, 0, .0015f, .003f), At(-.002f, 0, .002f, .004f), At(.014f, 0, -.016f, -.032f)),
            };
            BoneAdjustment released = v >= 0
                ? new() { Scale = new(1 + .10f * t, 1 + .28f * t, 1 + .12f * t), Offset = ContourBook.OffsetFromGltfWorld(0, .010f * t, -.005f * t) }
                : new() { Scale = new(1 - .06f * t, 1 - .18f * t, 1 - .08f * t), Offset = ContourBook.OffsetFromGltfWorld(0, -.006f * t, .002f * t) };
            foreach (var (saved, old) in new[] { (first, false), (released, true) })
            {
                if (v == 0) continue;
                var shape = BodyShape.Normal with { OwnBones = new Dictionary<string, BoneAdjustment> { ["refined-bodies:body-bones/glute_L"] = saved, ["refined-bodies:body-bones/glute_R"] = saved } };
                var values = ContourBook.Values(shape);
                Assert.All(ContourBook.LowerParts[1..], part => Assert.Equal((v, 0), (v, values[part])));
                if (!old) Assert.Equal(v, values[ContourBook.GluteSize]);
                else Assert.InRange(values[ContourBook.GluteSize] * Math.Sign(v), Math.Min(100, MathF.Abs(v)) - .5f, 100);       // its +100 was deeper than ours
            }
        }
    }

    [Fact]
    public void The_shapes_for_one_click_set_all_contours_of_their_sex_and_none_of_the_other()
    {
        Assert.Equal(["natural", "athletic", "perky", "hourglass", "curvy", "voluptuous"], SculptBook.Embedded.For(BodyType.Female).Select(s => s.Id));
        Assert.Equal(["natural", "lean", "athletic", "full"], SculptBook.Embedded.For(BodyType.Male).Select(s => s.Id));
        foreach (var body in new[] { BodyType.Female, BodyType.Male })
        {
            var shapes = SculptBook.Embedded.For(body);
            Assert.Equal(ContourBook.Zero(), shapes[0].Values);
            for (var i = 0; i < shapes.Count; i++)
            {
                Assert.Equal(i, SculptBook.Embedded.Find(body, shapes[i].Values, ContourBook.ForBody(body)));       // no two alike
                Assert.Equal(shapes[i].Values, ContourBook.Values(ContourBook.With(BodyShape.Normal, shapes[i].Values, _ => [])));
                Assert.All(Enumerable.Range(0, ContourBook.Parts.Count).Except(ContourBook.ForBody(body)), p => Assert.Equal(0, shapes[i].Values[p]));
                Assert.All(shapes[i].Values, v => Assert.Equal(0, v % FigureBook.Step));
                if (i > 0) Assert.True(ContourBook.LowerParts.Any(p => shapes[i].Values[p] != 0) && ContourBook.ForBody(body).Except(ContourBook.LowerParts).Any(p => shapes[i].Values[p] != 0), shapes[i].Id);
            }
        }
        Assert.Throws<InvalidDataException>(() => new SculptBook("""{ "female": [], "male": [{ "id": "x", "breastSize": 5 }] }"""));
    }

    [Fact]
    public void Breast_and_male_curves_match_locked_V64_values_and_parent_frame_axes()
    {
        var large = ContourBook.Zero();
        large[ContourBook.BreastSize] = 50;
        var shapeLarge = ContourBook.With(BodyShape.Normal, large, _ => []);
        var bL = shapeLarge.OwnBones[$"{ContourBook.CanonicalSet}/breast_L"];
        Assert.Equal(1.20f, bL.Scale.X, 3);
        Assert.Equal(1.22f, bL.Scale.Y, 3);
        Assert.Equal(1.24f, bL.Scale.Z, 3);
        // -7 mm down in glTF world -> Offset.X = -0.007 on j15_Chest in Kiln game space
        Assert.Equal(-0.007f, bL.Offset.X, 4);
        Assert.Equal(0f, bL.Offset.Y, 4);
        Assert.Equal(-5f, ContourBook.PitchXDegFromQuaternion(bL.Rotation), 2);

        var xfull = ContourBook.Zero();
        xfull[ContourBook.BreastSize] = 100;
        var shapeFull = ContourBook.With(BodyShape.Normal, xfull, _ => []);
        var fL = shapeFull.OwnBones[$"{ContourBook.CanonicalSet}/breast_L"];
        var fR = shapeFull.OwnBones[$"{ContourBook.CanonicalSet}/breast_R"];
        Assert.Equal(-0.013f, fL.Offset.X, 4);
        Assert.Equal(-0.004f, fL.Offset.Y, 4); // breast_L shifts medial (-X glTF -> -Y game parent)
        Assert.Equal(+0.004f, fR.Offset.Y, 4); // breast_R shifts medial (+X glTF -> +Y game parent)
    }

    /// <summary>Measured on the models by tools/check_glutes.py: hemispherical convex dome with balanced 3-axis inflation.</summary>
    [Theory]
    [InlineData(-100, 0.90f, 0.82f, 0.91f, 0f, -0.002f, +0.014f)]
    [InlineData(-50, 0.95f, 0.91f, 0.955f, 0f, -0.001f, +0.007f)]
    [InlineData(25, 1.035f, 1.06f, 1.05f, 0.00075f, +0.001f, -0.008f)]
    [InlineData(50, 1.07f, 1.12f, 1.10f, 0.0015f, +0.002f, -0.016f)]
    [InlineData(75, 1.105f, 1.175f, 1.145f, 0.00225f, +0.003f, -0.024f)]
    [InlineData(100, 1.14f, 1.23f, 1.19f, 0.003f, +0.004f, -0.032f)]
    public void The_glutes_follow_their_curve_the_same_on_both_sides(int value, float sx, float sy, float sz, float side, float up, float forward)
    {
        var values = ContourBook.Zero();
        values[ContourBook.GluteSize] = value;
        var bones = ContourBook.ComputeBones(values);
        Assert.Equal(["glute_L", "glute_R"], bones.Where(b => !b.Value.IsNormal).Select(b => b.Key).Order());
        foreach (var (bone, out_) in new[] { ("glute_L", side), ("glute_R", -side) })
        {
            var (scale, offset) = (bones[bone].Scale, ContourBook.OffsetToGltfWorld(bones[bone].Offset));
            Assert.Equal((sx, sy, sz), (scale.X, scale.Y, scale.Z), Near);
            Assert.Equal((out_, up, forward), offset, Near);
            Assert.Equal(Quaternion.Identity, bones[bone].Rotation);
        }
    }

    private static readonly IEqualityComparer<(float, float, float)> Near = EqualityComparer<(float, float, float)>.Create(
        (a, b) => MathF.Abs(a.Item1 - b.Item1) < 1e-5f && MathF.Abs(a.Item2 - b.Item2) < 1e-5f && MathF.Abs(a.Item3 - b.Item3) < 1e-5f, _ => 0);

    [Fact]
    public void Each_step_of_the_glutes_is_fuller_than_the_one_before_comes_back_and_0_is_the_model()
    {
        Vector3 before = default;
        for (var v = FigureBook.Least; v <= FigureBook.Most; v++)
        {
            var values = ContourBook.Zero();
            values[ContourBook.GluteSize] = v;
            var bones = ContourBook.ComputeBones(values);
            var scale = v == 0 ? Vector3.One : bones["glute_L"].Scale;
            if (v == 0) Assert.Empty(bones);
            Assert.True(scale.X > before.X && scale.Y > before.Y && scale.Z > before.Z, $"{v}: {scale} after {before}");
            Assert.Equal(v, ContourBook.Values(ContourBook.With(BodyShape.Normal, values, _ => []))[ContourBook.GluteSize]);
            before = scale;
        }
    }

    [Fact]
    public void Cross_mod_mirroring_syncs_loaded_sets_and_preserves_third_party_own_bones()
    {
        var thirdParty = new BoneAdjustment { Scale = new(1f, 1.5f, 1f) };
        var initial = BodyShape.Normal with
        {
            OwnBones = new Dictionary<string, BoneAdjustment> { ["elf-ears:ear-bones/ear_L"] = thirdParty },
        };

        var vals = ContourBook.Zero();
        vals[ContourBook.BreastSize] = 50;
        vals[ContourBook.GluteSize] = 40;

        IEnumerable<string> Loaded(string bone) => ["refined-bodies:body-bones", "refined-bodies-nude:body-bones", "armory-collection:body-bones"];

        var shaped = ContourBook.With(initial, vals, Loaded);
        Assert.Equal(thirdParty, shaped.OwnBones["elf-ears:ear-bones/ear_L"]);
        Assert.Equal(shaped.OwnBones["refined-bodies:body-bones/breast_L"], shaped.OwnBones["refined-bodies-nude:body-bones/breast_L"]);
        Assert.Equal(shaped.OwnBones["refined-bodies:body-bones/breast_R"], shaped.OwnBones["armory-collection:body-bones/breast_R"]);
        Assert.Equal(shaped.OwnBones["refined-bodies:body-bones/glute_L"], shaped.OwnBones["refined-bodies-nude:body-bones/glute_L"]);

        // SyncMirrors propagates saved canonical values onto a newly loaded add-on set
        var savedWithoutNude = ContourBook.With(initial, vals, _ => ["refined-bodies:body-bones"]);
        Assert.False(savedWithoutNude.OwnBones.ContainsKey("refined-bodies-nude:body-bones/breast_L"));
        var syncedLook = ContourBook.SyncMirrors(new CharacterLook { Shape = savedWithoutNude }, Loaded);
        Assert.Equal(savedWithoutNude.OwnBones["refined-bodies:body-bones/breast_L"], syncedLook.Shape.OwnBones["refined-bodies-nude:body-bones/breast_L"]);
        Assert.Equal(thirdParty, syncedLook.Shape.OwnBones["elf-ears:ear-bones/ear_L"]);

        // Zeroing contours removes canonical + mirrored copies while keeping third-party bones intact
        var cleared = ContourBook.With(shaped, ContourBook.Zero(), Loaded);
        Assert.Single(cleared.OwnBones);
        Assert.Equal(thirdParty, cleared.OwnBones["elf-ears:ear-bones/ear_L"]);
    }

    [Fact]
    public void Another_mods_bone_of_the_same_name_is_neither_read_nor_written_nor_removed()
    {
        const string tail = "tails:tail-bones/glute_L", like = "refined-bodies:other-bones/glute_R";
        var theirs = new BoneAdjustment { Scale = new(1f, 1.28f, 1f) };
        var shape = BodyShape.Normal with { OwnBones = new Dictionary<string, BoneAdjustment> { [tail] = theirs, [like] = theirs } };
        Assert.Equal(ContourBook.Zero(), ContourBook.Values(shape));

        var vals = ContourBook.Zero();
        vals[ContourBook.GluteSize] = 50;
        IEnumerable<string> Loaded(string bone) => [ContourBook.CanonicalSet, "tails:tail-bones"];
        var set = ContourBook.With(shape, vals, Loaded);
        Assert.Equal((theirs, theirs, 4), (set.OwnBones[tail], set.OwnBones[like], set.OwnBones.Count));
        Assert.Equal(50, ContourBook.Values(set)[ContourBook.GluteSize]);
        Assert.Equal(set, ContourBook.SyncMirrors(new CharacterLook { Shape = set }, Loaded).Shape);
        Assert.Equal(shape, ContourBook.With(set, ContourBook.Zero(), Loaded));
    }

    [Fact]
    public void Only_a_set_with_the_name_and_all_the_bones_is_the_rig()
    {
        Assert.True(ContourBook.IsRig("armory-collection:body-bones", [.. ContourBook.DrivenBones, "spine_extra"]));
        Assert.False(ContourBook.IsRig("other:body-bones", ["breast_L", "breast_R"]));
        Assert.False(ContourBook.IsRig("other:tail-bones", ContourBook.DrivenBones));
    }

    [Theory]
    [InlineData("refined-bodies:body-bones", true)]
    [InlineData("mod:body-bones", true)]
    [InlineData("mod:slug-body-bones", true)]
    [InlineData("refined-bodies-vanity:clockwork-temptress-body-bones", true)]
    [InlineData("body-bones", false)]
    [InlineData("slug-body-bones", false)]
    [InlineData(":body-bones", false)]
    [InlineData(":slug-body-bones", false)]
    [InlineData("mod:-body-bones", false)]
    [InlineData("mod:hair-bones", false)]
    [InlineData("mod:slugbody-bones", false)]
    [InlineData("mod:slug-body-bones-v2", false)]
    [InlineData("mod:slug-Body-Bones", false)]
    [InlineData("mod-body-bones:ears", false)]
    [InlineData("", false)]
    public void A_mod_names_its_rig_body_bones_or_each_of_several_something_body_bones(string set, bool rig)
    {
        Assert.Equal(rig, ContourBook.IsRig(set));
        Assert.Equal(rig, ContourBook.IsRig(set, ContourBook.DrivenBones));
        Assert.False(ContourBook.IsRig(set, ["breast_L", "breast_R", "glute_L", "glute_R"]));       // not all the bones: another mod's own
    }

    /// <summary>The sets of refined-bodies-vanity 1.0.0.</summary>
    internal static readonly string[] Vanity =
    [
        .. new[]
        {
            "seductress", "sunfire-odalisque", "astral-veil", "crimson-shibari", "siren-pearl", "ember-succubus", "sylvan-nymph", "frost-valkyrie", "pharaoh-gilded",
            "kitsune-shrine", "blood-countess", "obsidian-valkyrie", "venom-assassin", "solar-phoenix", "rose-dominion", "jade-empress", "arcane-runebound",
            "moonlit-drow", "primal-huntress", "gilded-seraph", "clockwork-temptress",
        }.Select(slug => $"refined-bodies-vanity:{slug}-body-bones"),
    ];

    [Theory]
    [InlineData(false, 138)]        // 23 sets with the 6 bones a woman's sliders move
    [InlineData(true, 184)]         // and with all 8
    public void Both_bodies_and_all_21_sets_of_the_vanity_collection_get_every_contour(bool all, int ours)
    {
        string[] loaded = [ContourBook.CanonicalSet, "refined-bodies-nude:body-bones", .. Vanity];
        Assert.Equal(23, loaded.Distinct().Count());
        IEnumerable<string> Loaded(string bone) => [.. loaded, "tails:tail-bones"];     // and one that is none of ours
        var theirs = new BoneAdjustment { Scale = new(1f, 1.5f, 1f) };
        string[] others = ["elf-ears:ear-bones/ear_L", "tails:tail-bones/glute_L", "tails:tail-body-bones-v2/breast_L", "refined-bodies-vanity:seductress-body-bones/skirt_L_c0_0"];
        var start = BodyShape.Normal with { OwnBones = others.ToDictionary(name => name, _ => theirs) };
        var values = ContourBook.Zero();
        foreach (var part in all ? Enumerable.Range(0, values.Length) : ContourBook.FemaleParts) values[part] = 40;
        var bones = ContourBook.ComputeBones(values);

        void Complete(BodyShape shape)
        {
            Assert.Equal(ours + others.Length, shape.OwnBones.Count);
            Assert.True(shape.OwnBones.Count <= ContourBook.MostBones);
            foreach (var set in loaded)
                foreach (var (bone, change) in bones) Assert.Equal(change, shape.OwnBones[$"{set}/{bone}"]);
            Assert.All(others, name => Assert.Equal(theirs, shape.OwnBones[name]));
            Assert.Equal(values, ContourBook.Values(shape));
        }

        var shaped = ContourBook.With(start, values, Loaded);
        Complete(shaped);
        Assert.Same(shaped, ContourBook.With(shaped, values, Loaded));

        // a character from before the collection was installed
        var look = ContourBook.SyncMirrors(new CharacterLook { Shape = ContourBook.With(start, values, _ => []) }, Loaded);
        Complete(look.Shape);
        Assert.Same(look, ContourBook.SyncMirrors(look, Loaded));

        // another value reaches all of them, and 0 takes only ours out
        values[ContourBook.GluteSize] = -70;
        bones = ContourBook.ComputeBones(values);
        Complete(ContourBook.With(shaped, values, Loaded));
        Assert.Equal(start, ContourBook.With(shaped, ContourBook.Zero(), Loaded));
    }

    [Fact]
    public void A_mirror_saved_while_its_mod_was_loaded_follows_the_sliders_without_it()
    {
        var vals = ContourBook.Zero();
        vals[ContourBook.GluteSize] = 40;
        var saved = ContourBook.With(BodyShape.Normal, vals, _ => ["refined-bodies-nude:body-bones"]);
        vals[ContourBook.GluteSize] = -30;
        var next = ContourBook.With(saved, vals, _ => []);
        Assert.Equal(next.OwnBones["refined-bodies:body-bones/glute_R"], next.OwnBones["refined-bodies-nude:body-bones/glute_R"]);
        Assert.Equal(-30, ContourBook.Values(next)[ContourBook.GluteSize]);
        Assert.Same(next, ContourBook.With(next, vals, _ => []));
    }

    [Theory]
    [InlineData(248, 8)]        // room for the eight of ours, none for a copy
    [InlineData(254, 2)]
    [InlineData(256, 0)]
    public void A_character_full_of_other_mods_bones_keeps_them_and_never_goes_over_the_limit(int others, int ours)
    {
        var full = BodyShape.Normal with
        {
            OwnBones = Enumerable.Range(0, others).ToDictionary(i => $"elf-ears:ear-bones/b{i}", _ => new BoneAdjustment { Scale = new(1f, 1.5f, 1f) }),
        };
        var vals = Enumerable.Repeat(40, ContourBook.Parts.Count).ToArray();
        IEnumerable<string> Loaded(string bone) => [ContourBook.CanonicalSet, "refined-bodies-nude:body-bones"];

        var shaped = ContourBook.With(full, vals, Loaded);
        Assert.Equal(others, shaped.OwnBones.Keys.Count(k => k.StartsWith("elf-ears:", StringComparison.Ordinal)));
        Assert.Equal(ours, shaped.OwnBones.Keys.Count(k => k.StartsWith("refined-bodies:", StringComparison.Ordinal)));
        Assert.Equal(ContourBook.MostBones, ContourBook.SyncMirrors(new CharacterLook { Shape = shaped }, Loaded).Shape.OwnBones.Count);
    }

    [Fact]
    public void A_bone_another_tab_took_out_of_the_whole_draft_stays_out()
    {
        var figure = Book.With(BodyShape.Normal, Book.Picks[1].Female);
        var bone = new BoneAdjustment { Scale = new(1f, 1.4f, 1f) };
        var saved = figure with { OwnBones = new Dictionary<string, BoneAdjustment> { ["elf-ears:ear-bones/ear_L"] = bone, ["elf-ears:ear-bones/ear_R"] = bone } };
        var draft = saved with { OwnBones = new Dictionary<string, BoneAdjustment> { ["elf-ears:ear-bones/ear_L"] = bone } };
        Assert.Equal("elf-ears:ear-bones/ear_L", Assert.Single(EditorSession.Merge(saved, draft).OwnBones).Key);
    }

    [Fact]
    public void EditorSession_merge_preserves_own_bones_from_saved_and_draft()
    {
        var saved = BodyShape.Normal with
        {
            OwnBones = new Dictionary<string, BoneAdjustment>
            {
                ["elf-ears:ear-bones/ear_L"] = new() { Scale = new(1f, 1.4f, 1f) },
                ["refined-bodies:body-bones/glute_L"] = new() { Scale = new(1.05f, 1.15f, 1.05f) },
            },
        };
        var draft = BodyShape.Normal with
        {
            OwnBones = new Dictionary<string, BoneAdjustment>
            {
                ["refined-bodies:body-bones/breast_L"] = new() { Scale = new(1.2f, 1.22f, 1.24f) },
            },
        };

        var merged = EditorSession.Merge(saved, draft);
        Assert.Equal(3, merged.OwnBones.Count);
        Assert.True(merged.OwnBones.ContainsKey("elf-ears:ear-bones/ear_L"));
        Assert.True(merged.OwnBones.ContainsKey("refined-bodies:body-bones/glute_L"));
        Assert.True(merged.OwnBones.ContainsKey("refined-bodies:body-bones/breast_L"));
    }

    [Fact]
    public void Commands_and_wire_codec_carry_contour_values_cleanly()
    {
        var (values, contours, choice) = FigureCommand.Read(Book, BodyType.Female, new int[Book.Parts.Count], ContourBook.Zero(), "breast", "size", "50");
        Assert.Null(values);
        Assert.NotNull(contours);
        Assert.Equal(50, contours![ContourBook.BreastSize]);
        Assert.True(choice.Figure);

        var (offVals, offContours, offChoice) = FigureCommand.Read(Book, BodyType.Female, new int[Book.Parts.Count], contours, "off", null);
        Assert.NotNull(offVals);
        Assert.NotNull(offContours);
        Assert.All(offContours!, v => Assert.Equal(0, v));
        Assert.Equal(false, offChoice.NewBody);

        var packed = ServerPart.PackValues(Book, new int[Book.Parts.Count], contours, lower: true);
        Assert.Equal(Book.Parts.Count + ContourBook.Parts.Count, packed.Length);
        Assert.True(packed.Length <= Limits.Parts && packed.All(p => p.Part.Length <= Limits.PartIdBytes));
        Assert.Null(ServerPart.CheckAll(Book, packed, out var backVals, out var backContours, out var lower, out _));
        Assert.True(lower);
        Assert.Equal(Book.Parts.Count, backVals.Length);
        Assert.Equal(50, backContours![ContourBook.BreastSize]);

        var wear = new Wear(12, Guid.NewGuid(), choice, packed);
        var w = new NetWriter();
        wear.Encode(w);
        var r = new NetReader(w.ToArray());
        var decoded = Wear.Decode(ref r);
        Assert.Equal(packed, decoded.Values);
    }

    [Fact]
    public void A_message_has_all_contours_the_eight_of_1_1_0_or_none()
    {
        var values = new int[Book.Parts.Count];
        int[] some = [.. Enumerable.Range(1, ContourBook.Parts.Count)];
        Assert.Null(ServerPart.CheckAll(Book, ServerPart.PackValues(Book, values, null, true), out _, out var none, out var lower, out _));
        Assert.Equal((null, false), (none, lower));
        var all = ServerPart.PackValues(Book, values, some, lower: true);
        Assert.Null(ServerPart.CheckAll(Book, all, out _, out var thirteen, out lower, out _));
        Assert.Equal((true, 28), (lower, all.Length));
        Assert.Equal(some, thirteen!);

        // word for word what 1.1.0 and the first 1.1.1 send and take
        var old = ServerPart.PackValues(Book, values, some, lower: false);
        Assert.Equal([.. Book.Parts.Select(p => p.Id), "breastSize", "breastLift", "breastSpacing", "penisLength", "penisGirth", "penisAngle", "scrotum", "glutes"], old.Select(p => p.Part));
        Assert.Null(ServerPart.CheckAll(Book, old, out _, out var eight, out lower, out _));
        Assert.False(lower);
        Assert.Equal([.. some[..8], 0, 0, 0, 0, 0], eight!);
        Assert.Equal([.. some[..8], 51, 52, 53, 54, 55], ContourBook.Filled(eight!, [.. Enumerable.Repeat(0, 8), 51, 52, 53, 54, 55]));

        foreach (var bad in new[] { all[..^1], [.. old, all[^1]], old[..^1], [.. all.Where(p => p.Part != "glutes")] })
            Assert.Equal("wrong number of parts", ServerPart.CheckAll(Book, bad, out _, out _, out _, out _));
        Assert.Equal("glutes twice", ServerPart.CheckAll(Book, [.. all, ("glutes", 5L)], out _, out _, out _, out _));
        Assert.Equal("unknown part of the body", ServerPart.CheckAll(Book, [.. old, ("gluteSize", 5L)], out _, out _, out _, out _));       // its name in messages stays "glutes"
        Assert.StartsWith("hipWidth is outside", ServerPart.CheckAll(Book, [.. all[..^1], ("hipWidth", 101L)], out _, out _, out _, out _));
    }

    [Theory]
    [InlineData("glutes", ContourBook.GluteSize)]
    [InlineData("gluteSize", ContourBook.GluteSize)]
    [InlineData("glute size", ContourBook.GluteSize)]
    [InlineData("GLUTELIFT", ContourBook.GluteLift)]
    [InlineData("glute lift", ContourBook.GluteLift)]
    [InlineData("gluteSeparation", ContourBook.GluteSeparation)]
    [InlineData("gluteRoundness", ContourBook.GluteRoundness)]
    [InlineData("gluteThighCurve", ContourBook.GluteThighCurve)]
    [InlineData("gluteThigh", ContourBook.GluteThighCurve)]
    [InlineData("gluteThighBlend", ContourBook.GluteThighCurve)]
    [InlineData("thighCurve", ContourBook.GluteThighCurve)]
    [InlineData("glute-thigh curve", ContourBook.GluteThighCurve)]
    [InlineData("hipWidth", ContourBook.HipWidth)]
    [InlineData("hip width", ContourBook.HipWidth)]
    public void The_chat_knows_each_slider_by_all_its_names(string typed, int part)
    {
        var words = typed.Split(' ');
        foreach (var body in new[] { BodyType.Female, BodyType.Male })
        {
            var (values, contours, choice) = words.Length == 1 ? FigureCommand.Read(Book, body, new int[15], ContourBook.Zero(), typed, "-35")
                : FigureCommand.Read(Book, body, new int[15], ContourBook.Zero(), words[0], words[1], "-35");
            var wanted = ContourBook.Zero();
            wanted[part] = -35;
            Assert.Equal((null, true), (values, choice.Figure));
            Assert.Equal(wanted, contours);
            var reply = FigureCommand.Describe(Book, choice, new WornLook(new int[15], WornModel.Detailed, WornModel.Detailed, true, [], contours));
            Assert.Equal($"Your figure: {ContourBook.Parts[part].Name.ToLowerInvariant()} -35.", reply);
        }
        // the proportion is another one
        Assert.NotNull(FigureCommand.Read(Book, BodyType.Female, new int[15], ContourBook.Zero(), "hips", "20").Values);
    }

    [Fact]
    public void A_contour_the_body_does_not_have_is_refused_and_not_offered()
    {
        (int[]?, int[]?, Choice) Read(BodyType body, string what) =>
            FigureCommand.Read(Book, body, new int[Book.Parts.Count], ContourBook.Zero(), what, "50");
        Assert.Contains("does nothing on this body", Assert.Throws<CommandException>(() => Read(BodyType.Male, "breastSize")).Message);
        Assert.Contains("does nothing on this body", Assert.Throws<CommandException>(() => Read(BodyType.Female, "scrotum")).Message);
        Assert.Equal(50, Read(BodyType.Male, "glutes").Item2![ContourBook.GluteSize]);
        var help = Assert.Throws<CommandException>(() => Read(BodyType.Female, "nonsense")).Message;
        Assert.Contains("breastSize, breastLift, breastSpacing, gluteSize, gluteLift, gluteSeparation, gluteRoundness, gluteThighCurve, hipWidth", help);
        Assert.DoesNotContain("scrotum", help);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Keep_and_Apply_on_a_server_carry_the_contours(bool apply)
    {
        var game = new EditorTests.Game { Draft = Faces.Hers };
        var session = game.Open(Where.Server);
        game.Answer();
        session.SlideContour(ContourBook.GluteSize, 35);
        if (apply) session.Close(true, Guid.Empty);
        else session.Keep();
        Assert.Equal(35, Assert.Single(game.WornContours)[ContourBook.GluteSize]);
        Assert.Equal(35, ContourBook.Values(game.Character)[ContourBook.GluteSize]);
    }

    [Fact]
    public void The_Sculpt_tab_has_the_sliders_of_each_sex_and_they_change_the_draft()
    {
        foreach (var (look, upper) in new[]
                 {
                     (Faces.Hers, new[] { "contour-breastSize", "contour-breastLift", "contour-breastSpacing", "bounce" }),
                     (Faces.His, ["contour-penisLength", "contour-penisGirth", "contour-penisAngle", "contour-scrotum", "bounce"]),
                 })
        {
            var game = new EditorTests.Game { Draft = look };
            var session = game.Open(Where.Creator);
            EditorSliderRow[] Sliders() => [.. SculptTab.Build(Book, game.Shown, session).Rows.OfType<EditorSliderRow>()];
            Assert.Equal(["contour-gluteSize", "contour-gluteLift", "contour-gluteSeparation", "contour-gluteRoundness", "contour-gluteThighCurve", "contour-hipWidth"], Sliders().Select(s => s.Id));
            for (var i = 0; i < 6; i++) Sliders()[i].OnChange!(10 * i - 25);
            session.TurnSculpt(SculptTab.Upper);
            Assert.Equal(upper, Sliders().Select(s => s.Id));
            Sliders()[0].OnChange!(50);
            var values = ContourBook.Values(game.Draft!.Shape);
            Assert.Equal([-25, -15, -5, 5, 15, 25], ContourBook.LowerParts.Select(p => values[p]));
            Assert.Equal(50, values[look.Body == BodyType.Male ? ContourBook.PenisLength : ContourBook.BreastSize]);
            Assert.Equal(game.Draft.Shape, game.Shown.Shape);
        }
    }

    [Theory]
    [InlineData((int)BodyType.Female)]
    [InlineData((int)BodyType.Male)]
    public void One_click_shapes_the_whole_body_from_both_pages_and_shows_until_a_slider_moves(int body)
    {
        var game = new EditorTests.Game { Draft = new CharacterLook { Body = (BodyType)body } };
        var session = game.Open(Where.Creator);
        EditorTilesRow Shapes() => SculptTab.Build(Book, game.Shown, session).Rows.OfType<EditorTilesRow>().Single(r => r.Id == "shapes");
        EditorButtonRow Reset() => SculptTab.Build(Book, game.Shown, session).Rows.OfType<EditorButtonRow>().Single(r => r.Id == "back-contours");
        var shapes = SculptBook.Embedded.For((BodyType)body);
        Assert.Equal((0, shapes.Count), (Shapes().SelectedIndex, Shapes().Tiles.Count));
        for (var i = shapes.Count - 1; i >= 0; i--)
        {
            session.TurnSculpt(i % 2);
            Shapes().OnSelect!(i);
            Assert.Equal(i, Shapes().SelectedIndex);
            Assert.Equal(shapes[i].Values, ContourBook.Values(game.Draft!.Shape));
        }
        Shapes().OnSelect!(1);
        session.SlideContour(ContourBook.HipWidth, 77);
        Assert.Equal((-1, 75), (Shapes().SelectedIndex, game.Shown.Contours[ContourBook.HipWidth]));

        // each page puts back its own
        session.TurnSculpt(SculptTab.Lower);
        Assert.Equal(("Reset Glutes & Hips", false), (Reset().Label, Reset().Disabled));
        Reset().OnClick!();
        Assert.True(Reset().Disabled);
        Assert.All(ContourBook.LowerParts, p => Assert.Equal(0, game.Shown.Contours[p]));
        session.TurnSculpt(SculptTab.Upper);
        Assert.Equal((body == (int)BodyType.Male ? "Reset Male" : "Reset Bust", false), (Reset().Label, Reset().Disabled));
        Reset().OnClick!();
        Assert.Equal((0, ContourBook.Zero().Length), (Shapes().SelectedIndex, game.Shown.Contours.Count(v => v == 0)));
    }

    [Theory]
    [InlineData((int)Where.OwnWorld)]
    [InlineData((int)Where.Server)]
    public void A_shape_at_the_barber_is_kept_with_Keep_and_goes_with_the_barbers_Reset(int where)
    {
        var game = new EditorTests.Game { Draft = Faces.Hers };
        var session = game.Open((Where)where);
        session.PickSculpt(3);                      // the character isn't read yet
        Assert.False(game.Shown.Unsaved);
        game.Answer();
        session.PickSculpt(0);                      // it is that already
        Assert.False(game.Shown.Unsaved);
        session.PickSculpt(3);
        Assert.True(game.Shown.Unsaved);
        Assert.All(Tabs.All(Book, game.Shown, null, session), t => Assert.False(t.Rows[^1].Disabled));       // "Keep", on each tab
        game.Reset(session, Faces.Hers);
        Assert.Equal((false, 0), (game.Shown.Unsaved, game.Shown.Contours.Count(v => v != 0)));
        Assert.All(Tabs.All(Book, game.Shown, null, session), t => Assert.True(t.Rows[^1].Disabled));

        session.PickSculpt(3);
        session.Keep();
        game.Answer();
        Assert.False(game.Shown.Unsaved);
        Assert.Equal(SculptBook.Embedded.For(BodyType.Female)[3].Values, ContourBook.Values(game.Character));
    }

    /// <summary>A server with 1.1.0 or the first 1.1.1: of the six it knows the size.</summary>
    [Fact]
    public void Where_the_server_knows_only_the_size_the_other_five_are_dim_and_stay_as_they_are()
    {
        var saved = ContourBook.Zero();
        (saved[ContourBook.GluteSize], saved[ContourBook.HipWidth]) = (20, 45);
        var shape = ContourBook.With(BodyShape.Normal, saved, _ => []);
        var game = new EditorTests.Game { Draft = Faces.Hers with { Shape = shape }, Character = shape, KilnKeepsServerDrafts = true, KnowsLower = false };
        var session = game.Open(Where.Server);
        game.Answer();
        Assert.False(game.Shown.LowerKept);
        Assert.Equal((20, 45), (game.Shown.Contours[ContourBook.GluteSize], game.Shown.Contours[ContourBook.HipWidth]));      // from the draft: the answer didn't say
        var rows = SculptTab.Build(Book, game.Shown, session).Rows;
        Assert.Equal(Words.Of("note.oldServer"), rows[0].Label);
        Assert.Equal([false, true, true, true, true, true], rows.OfType<EditorSliderRow>().Select(s => s.Disabled));
        Assert.NotEqual(Words.Of("note.oldServer"), BuildTab.Build(Book, game.Shown, session).Rows[0].Label);

        session.SlideContour(ContourBook.HipWidth, 90);
        Assert.False(game.Shown.Unsaved);
        session.PickSculpt(4);
        var now = game.Shown.Contours;
        Assert.Equal((50, 55, 0, 45), (now[ContourBook.BreastSize], now[ContourBook.GluteSize], now[ContourBook.GluteRoundness], now[ContourBook.HipWidth]));
        Assert.Equal(4, SculptTab.Build(Book, game.Shown, session).Rows.OfType<EditorTilesRow>().Single(r => r.Id == "shapes").SelectedIndex);
        session.ResetContours(ContourBook.LowerParts);
        session.ResetAll();
        Assert.Equal((0, 0, 45), (game.Shown.Contours[ContourBook.BreastSize], game.Shown.Contours[ContourBook.GluteSize], game.Shown.Contours[ContourBook.HipWidth]));
    }
}

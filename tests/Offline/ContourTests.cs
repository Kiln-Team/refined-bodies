// SPDX-License-Identifier: MIT
using System.Numerics;
using Kiln;
using RefinedBodies.Editor;
using RefinedBodies.Figure;
using RefinedBodies.Net;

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
            int[] input = [c.BreastSize, c.BreastLift, c.BreastSpacing, c.PenisLen, c.PenisGirth, c.PenisAngle, c.Scrotum, c.Glutes];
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
            Same((ContourBook.PenisAngle, a), (ContourBook.Scrotum, a), (ContourBook.Glutes, a));
            for (var b = FigureBook.Least; b <= FigureBook.Most; b++)
            {
                Same((ContourBook.PenisLength, a), (ContourBook.PenisGirth, b));
                Same((ContourBook.BreastSize, a), (ContourBook.BreastLift, b), (ContourBook.BreastSpacing, -b));
            }
        }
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
        vals[ContourBook.Glutes] = 40;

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
        vals[ContourBook.Glutes] = 50;
        IEnumerable<string> Loaded(string bone) => [ContourBook.CanonicalSet, "tails:tail-bones"];
        var set = ContourBook.With(shape, vals, Loaded);
        Assert.Equal((theirs, theirs, 4), (set.OwnBones[tail], set.OwnBones[like], set.OwnBones.Count));
        Assert.Equal(50, ContourBook.Values(set)[ContourBook.Glutes]);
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

    [Fact]
    public void A_mirror_saved_while_its_mod_was_loaded_follows_the_sliders_without_it()
    {
        var vals = ContourBook.Zero();
        vals[ContourBook.Glutes] = 40;
        var saved = ContourBook.With(BodyShape.Normal, vals, _ => ["refined-bodies-nude:body-bones"]);
        vals[ContourBook.Glutes] = -30;
        var next = ContourBook.With(saved, vals, _ => []);
        Assert.Equal(next.OwnBones["refined-bodies:body-bones/glute_R"], next.OwnBones["refined-bodies-nude:body-bones/glute_R"]);
        Assert.Equal(-30, ContourBook.Values(next)[ContourBook.Glutes]);
        Assert.Same(next, ContourBook.With(next, vals, _ => []));
    }

    [Theory]
    [InlineData(250, 6)]        // room for the six of ours, none for a copy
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

        var packed = ServerPart.PackValues(Book, new int[Book.Parts.Count], contours);
        Assert.Equal(Book.Parts.Count + ContourBook.Parts.Count, packed.Length);
        Assert.Null(ServerPart.CheckAll(Book, packed, out var backVals, out var backContours));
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
    public void A_message_has_all_contours_or_none()
    {
        var values = new int[Book.Parts.Count];
        Assert.Null(ServerPart.CheckAll(Book, ServerPart.PackValues(Book, values, null), out _, out var none));
        Assert.Null(none);
        var all = ServerPart.PackValues(Book, values, ContourBook.Zero());
        Assert.Null(ServerPart.CheckAll(Book, all, out _, out var zero));
        Assert.Equal(ContourBook.Zero(), zero);
        Assert.Equal("wrong number of parts", ServerPart.CheckAll(Book, all[..^1], out _, out _));
        Assert.Equal("glutes twice", ServerPart.CheckAll(Book, [.. all, ("glutes", 5L)], out _, out _));
        Assert.StartsWith("glutes is outside", ServerPart.CheckAll(Book, [.. all[..^1], ("glutes", 101L)], out _, out _));
    }

    [Fact]
    public void A_contour_the_body_does_not_have_is_refused_and_not_offered()
    {
        (int[]?, int[]?, Choice) Read(BodyType body, string what) =>
            FigureCommand.Read(Book, body, new int[Book.Parts.Count], ContourBook.Zero(), what, "50");
        Assert.Contains("does nothing on this body", Assert.Throws<CommandException>(() => Read(BodyType.Male, "breastSize")).Message);
        Assert.Contains("does nothing on this body", Assert.Throws<CommandException>(() => Read(BodyType.Female, "scrotum")).Message);
        Assert.Equal(50, Read(BodyType.Male, "glutes").Item2![ContourBook.Glutes]);
        var help = Assert.Throws<CommandException>(() => Read(BodyType.Female, "nonsense")).Message;
        Assert.Contains("breastSize", help);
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
        session.SlideContour(ContourBook.Glutes, 35);
        if (apply) session.Close(true, Guid.Empty);
        else session.Keep();
        Assert.Equal(35, Assert.Single(game.WornContours)[ContourBook.Glutes]);
        Assert.Equal(35, ContourBook.Values(game.Character)[ContourBook.Glutes]);
    }

    [Fact]
    public void Contours_tab_page_shows_sex_specific_sliders_and_updates_draft()
    {
        var game = new EditorTests.Game { Draft = Faces.Hers };
        var session = game.Open(Where.Creator);
        session.Turn(Book.Pages.Count + 1);
        var fTab = FigureTab.Build(Book, game.Shown, null, session);
        var fSliders = fTab.Rows.OfType<EditorSliderRow>().Select(s => s.Id).ToArray();
        Assert.Equal(["contour-breastSize", "contour-breastLift", "contour-breastSpacing", "contour-glutes"], fSliders);

        fTab.Rows.OfType<EditorSliderRow>().Single(s => s.Id == "contour-breastSize").OnChange!(50);
        Assert.Equal(50, ContourBook.Values(game.Draft!.Shape)[ContourBook.BreastSize]);
        Assert.True(game.Draft.Shape.OwnBones.ContainsKey($"{ContourBook.CanonicalSet}/breast_L"));

        var mGame = new EditorTests.Game { Draft = Faces.His };
        var mSession = mGame.Open(Where.Creator);
        mSession.Turn(Book.Pages.Count + 1);
        var mTab = FigureTab.Build(Book, mGame.Shown, null, mSession);
        var mSliders = mTab.Rows.OfType<EditorSliderRow>().Select(s => s.Id).ToArray();
        Assert.Equal(["contour-penisLength", "contour-penisGirth", "contour-penisAngle", "contour-scrotum", "contour-glutes"], mSliders);

        mTab.Rows.OfType<EditorSliderRow>().Single(s => s.Id == "contour-penisLength").OnChange!(40);
        Assert.Equal(40, ContourBook.Values(mGame.Draft!.Shape)[ContourBook.PenisLength]);
    }
}

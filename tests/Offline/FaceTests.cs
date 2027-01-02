// SPDX-License-Identifier: MIT
using System.Numerics;
using System.Text;
using System.Text.Json;
using Kiln;
using RefinedBodies.Editor;
using RefinedBodies.Figure;
using RefinedBodies.Net;
using Limits = RefinedBodies.Net.Limits;

namespace RefinedBodies.Offline;

/// <summary>The sliders of the face: what they give the bones and how that is read back, the ready faces, the tab, the messages and the chat command. What the bones do to
/// the faces themselves is measured by tools/check_face.py and tools/test_face.py.</summary>
[Collection("words")]
public sealed class FaceTests(ITestOutputHelper output)
{
    private static readonly FigureBook Book = FigureBook.Embedded;

    private static int[] With(params (string Slider, int Value)[] set)
    {
        var values = FaceBook.Zero();
        foreach (var (slider, value) in set) values[FaceBook.FindWire(slider)] = value;
        return values;
    }

    private static int[] Back(int[] values) => FaceBook.Values(FaceBook.With(BodyShape.Normal, values));

    [Fact]
    public void The_sliders_their_pages_and_their_bones_are_one_whole()
    {
        Assert.Equal(34, FaceBook.Parts.Count);
        Assert.Equal(34, FaceBook.Parts.Select(p => p.Id).Distinct().Count());
        Assert.Equal(34, FaceBook.Parts.Select(p => p.Name).Distinct().Count());
        Assert.Equal(Enumerable.Range(0, 34), FaceBook.Pages.SelectMany(p => p.Parts));                       // each on one page, in this order
        Assert.All(FaceBook.Pages, p => Assert.InRange(p.Parts.Length, 1, 7));
        Assert.All(FaceBook.Parts, p => Assert.Equal(p.Name, Words.English("facePart." + p.Id)));
        // no name of one book is one of another: they stand side by side in the messages and in /figure
        Assert.All(FaceBook.Parts, p => Assert.Equal((-1, -1, -1), (Book.Find(p.Id), ContourBook.Find(p.Id), ContourBook.FindWire(p.Id))));
        Assert.Equal(FaceBook.Parts.Select(p => p.Id).Order(), FaceBook.Moves.Select(m => m.Slider).Distinct().Order());
        Assert.All(FaceBook.Moves, m => Assert.Equal((7, 7), (m.Least.Length, m.Most.Length)));

        Assert.Equal(26, FaceBook.Bones.Count);
        Assert.Equal(26, FaceBook.Bones.Select(b => b.Name).Distinct().Count());
        // every slider has a number of its own, and both its ends are on two sides of 0
        foreach (var part in FaceBook.Parts)
        {
            var move = Assert.Single(FaceBook.Moves, m => m.Slider == part.Id && m.Group == part.Group);
            var still = part.Reads >= FaceBook.Wide ? 1f : 0f;
            Assert.True((move.Least[part.Reads] - still) * (move.Most[part.Reads] - still) < 0, part.Id);
        }
    }

    [Fact]
    public void With_every_slider_at_0_a_face_has_no_bone_of_its_own()
    {
        Assert.Empty(FaceBook.ComputeBones(FaceBook.Zero()));
        Assert.Same(BodyShape.Normal, FaceBook.With(BodyShape.Normal, FaceBook.Zero()));
        Assert.Empty(FaceBook.With(FaceBook.With(BodyShape.Normal, FacePicks.Embedded.For(BodyType.Female)[3].Values), FaceBook.Zero()).OwnBones);
        Assert.Equal(FaceBook.Zero(), FaceBook.Values(BodyShape.Normal));
    }

    [Fact]
    public void Every_slider_alone_is_read_back_exactly_at_every_number()
    {
        for (var part = 0; part < FaceBook.Parts.Count; part++)
            for (var value = -100; value <= 100; value++)
            {
                var values = FaceBook.Zero();
                values[part] = value;
                Assert.Equal(values, Back(values));
            }
    }

    [Fact]
    public void Every_mix_is_read_back_exactly_also_after_Kiln_has_saved_it()
    {
        var random = new Random(1);
        for (var i = 0; i < 6000; i++)
        {
            int[] values = [.. FaceBook.Parts.Select(_ => (i % 4) switch { 0 => random.Next(-20, 21) * 5, 1 => random.Next(-100, 101), 2 => random.Next(-1, 2) * 100, _ => random.Next(4) == 0 ? random.Next(-20, 21) * 5 : 0 })];
            var shape = FaceBook.With(BodyShape.Normal, values);
            Assert.Equal(values, FaceBook.Values(shape));
            if (i % 50 != 0) continue;
            // the numbers go through text and through the game's floats
            var saved = JsonSerializer.Deserialize<Dictionary<string, float[]>>(JsonSerializer.Serialize(shape.OwnBones.ToDictionary(b => b.Key, b => new[] { b.Value.Offset.X, b.Value.Offset.Y, b.Value.Offset.Z,
                b.Value.Rotation.X, b.Value.Rotation.Y, b.Value.Rotation.Z, b.Value.Rotation.W, b.Value.Scale.X, b.Value.Scale.Y, b.Value.Scale.Z })))!;
            var again = BodyShape.Normal with { OwnBones = saved.ToDictionary(b => b.Key, b => new BoneAdjustment { Offset = new(b.Value[0], b.Value[1], b.Value[2]), Rotation = new(b.Value[3], b.Value[4], b.Value[5], b.Value[6]), Scale = new(b.Value[7], b.Value[8], b.Value[9]) }) };
            Assert.Equal(values, FaceBook.Values(again));
        }
    }

    [Fact]
    public void A_lip_that_takes_back_what_the_mouth_does_is_read_back_too()
    {
        // found by search: a lip whose own numbers undo its mouth's has no adjustment left, so nothing is saved for it
        var (mouth, lip) = (FaceBook.Moves.Single(m => m.Slider == "mouthHeight"), FaceBook.Moves.Single(m => m.Slider == "upperLip"));
        var depth = FaceBook.Moves.Single(m => m.Slider == "mouthDepth");
        var up = -lip.Least[FaceBook.Up] / mouth.Most[FaceBook.Up] * 100;
        var forward = -lip.Least[FaceBook.Forward] / depth.Most[FaceBook.Forward] * 100;
        var values = With(("mouthHeight", (int)MathF.Round(up)), ("mouthDepth", (int)MathF.Round(forward)), ("upperLip", -100));
        Assert.Equal(values, Back(values));
        foreach (var gone in new[] { "lip_up", "lip_lo", "mouth_up", "eye_L" })
        {
            var shape = FaceBook.With(BodyShape.Normal, With(("mouthWidth", 40), ("chinOut", 20)));
            var bones = shape.OwnBones.Where(b => b.Key != $"{FaceBook.Set}/{gone}").ToDictionary(b => b.Key, b => b.Value);
            Assert.Equal(20, FaceBook.Values(shape with { OwnBones = bones })[FaceBook.Find("chinOut")]);      // a bone that is missing breaks nothing
        }
    }

    [Fact]
    public void An_offset_is_the_same_way_in_the_world_under_every_joint()
    {
        Vector3 way = new(.003f, -.004f, .005f);
        foreach (var joint in FaceBook.Bones.Select(b => b.Joint).Distinct())
        {
            var offset = FaceBook.Offset(joint, way);
            Assert.Equal(way.Length(), offset.Length(), 1e-6f);
            Assert.InRange(Vector3.Distance(way, FaceBook.Way(joint, offset)), 0, 2e-8f);
        }
        Assert.Equal(ContourBook.OffsetFromGltfWorld(.003f, -.004f, .005f), FaceBook.Offset("j17", way));         // the head stands as the chest does
        // both eyes are mirror images: the same numbers, with the way out to each side
        var bones = FaceBook.ComputeBones(With(("eyeSpacing", 60), ("eyeTilt", 50), ("eyeHeight", 20), ("eyeDepth", -30)));
        foreach (var (left, right) in new[] { ("eye_L", "eye_R"), ("lid_up_L", "lid_up_R"), ("lid_lo_L", "lid_lo_R"), ("eyeball_L", "eyeball_R") })
        {
            var (a, b) = (FaceBook.Way(Joint(left), bones[left].Offset), FaceBook.Way(Joint(right), bones[right].Offset));
            Assert.InRange(Vector3.Distance(a * new Vector3(-1, 1, 1), b), 0, 1e-7f);
            Assert.True(a.X > 0, left);
            Assert.Equal((bones[left].Rotation.Z, bones[left].Rotation.W), (-bones[right].Rotation.Z, bones[right].Rotation.W));
        }

        static string Joint(string bone) => FaceBook.Bones.Single(b => b.Name == bone).Joint;
    }

    [Fact]
    public void The_face_and_this_mods_contours_have_their_place_before_the_copies_for_armor()
    {
        // 23 further sets, as with the nude mod and 22 armor sets
        string[] sets = ["refined-bodies-nude:body-bones", .. Enumerable.Range(1, 22).Select(i => $"refined-bodies-vanity:set-number-{i:00}-body-bones")];
        var random = new Random(3);
        int[] contours = [.. ContourBook.Parts.Select(_ => random.Next(1, 21) * 5)], face = [.. FaceBook.Parts.Select(_ => random.Next(1, 21) * 5)];
        var most = FaceBook.With(ContourBook.With(BodyShape.Normal, contours, _ => sets), face);
        Assert.Equal(8 + 23 * 8 + 26, most.OwnBones.Count);                                                     // the worst case: 218 of 256
        output.WriteLine($"{most.OwnBones.Count} of {ContourBook.MostBones} bones with {sets.Length} further sets");
        Assert.Equal(face, FaceBook.Values(most));
        Assert.Equal(contours, ContourBook.Values(most));

        // with more sets than there is room, whichever is changed last
        string[] many = [.. Enumerable.Range(1, 40).Select(i => $"armor-{i}:body-bones")];
        foreach (var faceLast in new[] { true, false })
        {
            var full = faceLast ? FaceBook.With(ContourBook.With(BodyShape.Normal, contours, _ => many), face) : ContourBook.With(FaceBook.With(BodyShape.Normal, face), contours, _ => many);
            Assert.Equal(ContourBook.MostBones, full.OwnBones.Count);
            Assert.Equal(26, full.OwnBones.Keys.Count(k => k.StartsWith(FaceBook.Set + "/", StringComparison.Ordinal)));
            Assert.Equal(8, full.OwnBones.Keys.Count(k => k.StartsWith(ContourBook.CanonicalSet + "/", StringComparison.Ordinal)));
            Assert.Equal((face, contours), (FaceBook.Values(full), ContourBook.Values(full)), new Same());
        }
        // another mod's own bones stay, whatever this one does
        var ears = most with { OwnBones = new Dictionary<string, BoneAdjustment>(most.OwnBones) { ["elf:head/ear_L"] = new() { Scale = new(2, 2, 2) } } };
        Assert.Equal(new(2, 2, 2), FaceBook.With(ears, FaceBook.Zero()).OwnBones["elf:head/ear_L"].Scale);
        Assert.Equal(contours, ContourBook.Values(FaceBook.With(ears, FaceBook.Zero())));
        Assert.Equal(face, FaceBook.Values(ContourBook.With(ears, ContourBook.Zero(), _ => sets)));
        // the face is never copied onto another set
        Assert.All(ContourBook.SyncMirrors(new CharacterLook { Shape = most }, _ => sets).Shape.OwnBones.Keys.Where(k => FaceBook.Bones.Any(b => k.EndsWith("/" + b.Name, StringComparison.Ordinal))),
            k => Assert.StartsWith(FaceBook.Set + "/", k));
    }

    /// <summary>For tools/test_face.py, which moves the bones as Kiln does and compares that with what the rig was made and measured with.</summary>
    [Fact]
    public void Some_faces_are_written_for_the_rig_s_own_test()
    {
        var random = new Random(5);
        List<int[]> faces = [.. FaceBook.Parts.SelectMany(p => new[] { With((p.Id, 100)), With((p.Id, -100)), With((p.Id, 35)) }), .. FacePicks.Embedded.For(BodyType.Female).Concat(FacePicks.Embedded.For(BodyType.Male)).Select(p => p.Values),
            .. Enumerable.Range(0, 60).Select(_ => FaceBook.Parts.Select(_ => random.Next(-20, 21) * 5).ToArray())];
        var text = JsonSerializer.Serialize(faces.Select(f => new
        {
            values = FaceBook.Parts.Select((p, i) => (p.Id, V: f[i])).Where(v => v.V != 0).ToDictionary(v => v.Id, v => v.V),
            bones = FaceBook.ComputeBones(f).ToDictionary(b => b.Key, b => new[] { b.Value.Offset.X, b.Value.Offset.Y, b.Value.Offset.Z, b.Value.Rotation.X, b.Value.Rotation.Y, b.Value.Rotation.Z, b.Value.Rotation.W, b.Value.Scale.X, b.Value.Scale.Y, b.Value.Scale.Z }),
        }));
        Directory.CreateDirectory(Path.Combine(Look.Folder, "tab-face", "parts"));
        File.WriteAllText(Path.Combine(Look.Folder, "tab-face", "parts", "bones.json"), text);
        Assert.Equal(174, faces.Count);
    }

    private sealed class Same : IEqualityComparer<(int[], int[])>
    {
        public bool Equals((int[], int[]) a, (int[], int[]) b) => a.Item1.SequenceEqual(b.Item1) && a.Item2.SequenceEqual(b.Item2);
        public int GetHashCode((int[], int[]) a) => 0;
    }

    [Fact]
    public void A_draft_with_everything_changed_fits_what_Kiln_sends_and_loses_only_copies()
    {
        string[] sets = ["refined-bodies-nude:body-bones", .. Enumerable.Range(1, 26).Select(i => $"refined-bodies-vanity:set-number-{i:00}-body-bones")];
        int[] contours = [.. ContourBook.Parts.Select((_, i) => 35 + 5 * (i % 7))], face = [.. FaceBook.Parts.Select((_, i) => -65 + 5 * (i % 7))];
        var most = FaceBook.With(ContourBook.With(BodyShape.Normal, contours, _ => sets), face);
        var sent = DraftRoom.Fit(most, BodyShape.Normal);
        output.WriteLine($"{Json(most)} bytes become {Json(sent)}: {most.OwnBones.Count} bones become {sent.OwnBones.Count}");
        Assert.True(Json(most) > 32 * 1024);                            // without that, Kiln would send none of them
        Assert.InRange(Json(sent), DraftRoom.Bytes * 3 / 4, DraftRoom.Bytes + 200);
        Assert.Equal((face, contours), (FaceBook.Values(sent), ContourBook.Values(sent)), new Same());
        Assert.All(most.OwnBones.Keys.Except(sent.OwnBones.Keys), k => Assert.True(ContourBook.IsMirror(k)));
        Assert.Equal(most, ContourBook.SyncMirrors(new CharacterLook { Shape = sent }, _ => sets).Shape);          // the server makes them again
        // what the character had before isn't sent, so it needs no room
        Assert.Same(most, DraftRoom.Fit(most, most));
        var little = FaceBook.With(most, [10, .. face[1..]]);
        Assert.Same(little, DraftRoom.Fit(little, most));
        // and all of it taken off again: the names alone
        Assert.Empty(DraftRoom.Fit(BodyShape.Normal, most).OwnBones);

        static int Json(BodyShape shape) => Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(shape.OwnBones.ToDictionary(b => b.Key, b => new Dictionary<string, float[]>
        {
            ["o"] = [b.Value.Offset.X, b.Value.Offset.Y, b.Value.Offset.Z], ["r"] = [b.Value.Rotation.X, b.Value.Rotation.Y, b.Value.Rotation.Z, b.Value.Rotation.W],
            ["s"] = [b.Value.Scale.X, b.Value.Scale.Y, b.Value.Scale.Z],
        }.Where(n => n.Key switch { "o" => b.Value.Offset != Vector3.Zero, "r" => !b.Value.Rotation.IsIdentity, _ => b.Value.Scale != Vector3.One }).ToDictionary())));
    }

    [Fact]
    public void Each_sex_has_six_ready_faces_that_Kiln_can_keep()
    {
        Assert.Equal(["default", "soft", "sculpted", "elven", "noble", "youthful"], FacePicks.Embedded.For(BodyType.Female).Select(p => p.Id));
        Assert.Equal(["default", "chiseled", "rugged", "elven", "noble", "youthful"], FacePicks.Embedded.For(BodyType.Male).Select(p => p.Id));
        foreach (var body in new[] { BodyType.Female, BodyType.Male })
        {
            var picks = FacePicks.Embedded.For(body);
            Assert.Equal(FaceBook.Zero(), picks[0].Values);
            for (var i = 0; i < picks.Count; i++)
            {
                Assert.All(picks[i].Values, v => Assert.Equal(0, v % FigureBook.Step));
                Assert.Equal(picks[i].Values, Back(picks[i].Values));
                Assert.Equal(i, FacePicks.Embedded.Find(body, picks[i].Values));
                Assert.True(i == 0 || picks[i].Values.Count(v => v != 0) >= 15, picks[i].Id);
            }
        }
        Assert.Throws<InvalidDataException>(() => new FacePicks("""{ "female": [{ "id": "x", "nose": 5 }], "male": [] }"""));
    }

    // ------------------------------------------------------------------------------------------------ the tab

    private static EditorTab Tab(EditorTests.Game game, EditorSession session) => FaceTab.Build(Book, game.Shown, session);
    private static EditorTilesRow Picks(EditorTab tab) => tab.Rows.OfType<EditorTilesRow>().Single(r => r.Id == "faces");
    private static EditorSliderRow[] Sliders(EditorTab tab) => [.. tab.Rows.OfType<EditorSliderRow>()];

    [Fact]
    public void A_ready_face_lights_up_until_a_slider_moves_and_goes_into_the_draft_at_once()
    {
        var game = new EditorTests.Game { Draft = Faces.Hers, NewFace = Faces.Ours };
        var session = game.Open(Where.Creator);
        Assert.Equal((0, 6, false), (Picks(Tab(game, session)).SelectedIndex, Picks(Tab(game, session)).Columns, Picks(Tab(game, session)).Disabled));
        Picks(Tab(game, session)).OnSelect!(3);
        var elven = FacePicks.Embedded.For(BodyType.Female)[3].Values;
        Assert.Equal(3, Picks(Tab(game, session)).SelectedIndex);
        Assert.Equal(elven, FaceBook.Values(game.Draft!.Shape));
        Assert.Equal(new int[Book.Parts.Count], Book.Values(game.Draft.Shape));             // the figure isn't touched

        session.TurnFace(3);
        var point = Sliders(Tab(game, session)).Single(s => s.Id == "face-earPoint");
        Assert.Equal((100f, -100f, 100f, 5f, false, true), (point.Value, point.Min, point.Max, point.Step, point.Disabled, point.Small));
        point.OnChange!(61);
        Assert.Equal((60, -1), (FaceBook.Values(game.Draft.Shape)[FaceBook.Find("earPoint")], Picks(Tab(game, session)).SelectedIndex));

        EditorButtonRow Reset() => Tab(game, session).Rows.OfType<EditorButtonRow>().Single();
        Assert.Equal(("back-face", "Reset Cheeks & Ears", false), (Reset().Id, Reset().Label, Reset().Disabled));
        Reset().OnClick!();
        Assert.True(Reset().Disabled);
        int[] others = [.. elven.Select((v, i) => FaceBook.Pages[3].Parts.Contains(i) ? 0 : v)];
        Assert.Equal(others, FaceBook.Values(game.Draft.Shape));
        Picks(Tab(game, session)).OnSelect!(0);                                            // Default: the whole face back
        Assert.Empty(game.Draft.Shape.OwnBones);
        game.Draft = game.Draft with { Body = BodyType.Male, Preset = Faces.His.Preset };
        session.Follow();
        Assert.Equal(["Default", "Chiseled", "Rugged", "Elven", "Noble", "Youthful"], Picks(Tab(game, session)).Tiles.Select(t => t.Label));
    }

    [Fact]
    public void On_the_games_own_face_all_is_dim_and_one_button_puts_ours_on()
    {
        var game = new EditorTests.Game { Draft = Faces.Hers, NewFace = Faces.Ours };
        var session = game.Open(Where.Creator);
        session.PickFace(2);
        session.Switch(null, false);
        var tab = Tab(game, session);
        Assert.Equal(("You wear the game's face. The sliders need the detailed one.", true), (tab.Rows[0].Label, Picks(tab).Disabled));
        Assert.Equal(-1, Picks(tab).SelectedIndex);
        Assert.All(Sliders(tab), s => Assert.True(s.Disabled));
        Assert.Equal(FacePicks.Embedded.For(BodyType.Female)[2].Values, game.Shown.Face);                    // they keep what they were
        var wear = tab.Rows.OfType<EditorButtonRow>().Single();
        Assert.Equal(("face-detail", "Wear the detailed face", false), (wear.Id, wear.Label, wear.Disabled));
        wear.OnClick!();
        tab = Tab(game, session);
        Assert.Equal((true, 2, "back-face"), (game.Shown.NewFace, Picks(tab).SelectedIndex, tab.Rows.OfType<EditorButtonRow>().Single().Id));
        Assert.All(Sliders(tab), s => Assert.False(s.Disabled));

        // a face that has no version of ours, and a package without any
        foreach (var faces in new[] { Faces.Ours, Faces.None })
        {
            var other = new EditorTests.Game { Draft = Faces.Other, NewFace = faces };
            var there = Tab(other, other.Open(Where.Creator));
            Assert.Equal(("This face has no detailed version, so the sliders can't change it.", "back-face", true),
                (there.Rows[0].Label, there.Rows.OfType<EditorButtonRow>().Single().Id, there.Rows.OfType<EditorButtonRow>().Single().Disabled));
            Assert.All(Sliders(there), s => Assert.True(s.Disabled));
        }
    }

    [Fact]
    public void The_barber_keeps_the_face_in_the_own_world_and_on_a_server()
    {
        foreach (var where in new[] { Where.OwnWorld, Where.Server })
        {
            var game = new EditorTests.Game { Draft = Faces.Hers, NewFace = Faces.Ours, WearsNewFace = true, Character = FaceBook.With(BodyShape.Normal, With(("jawWidth", 40))) };
            var session = game.Open(where);
            Assert.All(Sliders(Tab(game, session)), s => Assert.True(s.Disabled));                           // still loading
            game.Answer();
            Assert.Equal(With(("jawWidth", 40)), game.Shown.Face);
            Assert.Equal((true, false), (game.Shown.FaceKept, game.Shown.Unsaved));
            session.SlideFace(FaceBook.Find("chinOut"), -30);
            Assert.True(game.Shown.Unsaved);
            Tab(game, session).Rows.OfType<EditorButtonRow>().Single(r => r.Id == "keep").OnClick!();
            Assert.Equal(With(("jawWidth", 40), ("chinOut", -30)), Assert.Single(game.WornFaces));
            game.Answer();
            Assert.Equal(With(("jawWidth", 40), ("chinOut", -30)), FaceBook.Values(game.Character));
            Assert.Equal(With(("jawWidth", 40), ("chinOut", -30)), game.Shown.Face);
            Assert.False(game.Shown.Unsaved);
            // the barber's own Reset
            session.PickFace(4);
            game.Reset(session, Faces.Hers with { Shape = game.Character });
            Assert.Equal(With(("jawWidth", 40), ("chinOut", -30)), game.Shown.Face);
            Assert.False(game.Shown.Unsaved);
        }
    }

    [Fact]
    public void A_server_from_before_the_face_keeps_it_dim_and_as_it_is()
    {
        var mine = FaceBook.With(BodyShape.Normal, With(("noseLength", 25)));
        var game = new EditorTests.Game { Draft = Faces.Hers with { Shape = mine }, NewFace = Faces.Ours, WearsNewFace = true, Character = mine, KnowsFace = false, KilnKeepsServerDrafts = true };
        var session = game.Open(Where.Server);
        game.Answer();
        session.TurnFace(2);
        var tab = Tab(game, session);
        Assert.Equal("This server has an older Refined Bodies: it can't keep your face here.", tab.Rows[0].Label);
        Assert.All(Sliders(tab), s => Assert.True(s.Disabled));
        Assert.True(Picks(tab).Disabled);
        Assert.Equal(25, Sliders(tab).Single(s => s.Id == "face-noseLength").Value);
        session.SlideFace(FaceBook.Find("noseLength"), 90);
        session.PickFace(3);
        session.ResetFace(FaceBook.Pages[2].Parts);
        Assert.Equal(With(("noseLength", 25)), game.Shown.Face);
        Assert.False(game.Shown.Unsaved);
        session.SlideContour(ContourBook.HipWidth, 50);                                                    // the others work, and take nothing from the face
        session.ResetAll();
        Assert.Equal(With(("noseLength", 25)), FaceBook.Values(game.Draft!.Shape));
        Assert.DoesNotContain("older", SculptTab.Build(Book, game.Shown, session).Rows[0].Label);
    }

    // ------------------------------------------------------------------------------------------------ messages

    [Fact]
    public void A_message_has_the_whole_face_or_nothing_of_it_and_stays_small()
    {
        int[] figure = [.. Book.Parts.Select(_ => -100)], contours = [.. ContourBook.Parts.Select(_ => -100)], face = [.. FaceBook.Parts.Select(_ => -100)];
        var all = ServerPart.PackValues(Book, figure, contours, lower: true, face);
        Assert.Equal(62, all.Length);
        Assert.True(all.Length <= Limits.Parts && all.All(p => Encoding.UTF8.GetByteCount(p.Part) <= Limits.PartIdBytes));
        var w = new NetWriter();
        new Wear(1, Guid.NewGuid(), new Choice(true, true, true, SkinLight.Strong, true), all).Encode(w);
        output.WriteLine($"the largest Wear: {w.ToArray().Length} of {Limits.MessageBytes} bytes");
        Assert.InRange(w.ToArray().Length, 600, Limits.MessageBytes / 2);
        var r = new NetReader(w.ToArray());
        Assert.Equal(all, Wear.Decode(ref r).Values);

        Assert.Null(ServerPart.CheckAll(Book, all, out var figureBack, out var contoursBack, out var lower, out var faceBack));
        Assert.True(lower);
        Assert.Equal((figure, contours), (figureBack, contoursBack!), new Same());
        Assert.Equal(face, faceBack!);
        Assert.Null(ServerPart.CheckAll(Book, ServerPart.PackValues(Book, figure, contours, true), out _, out _, out _, out var none));
        Assert.Null(none);
        Assert.Null(ServerPart.CheckAll(Book, ServerPart.PackValues(Book, figure, null, true, face), out _, out var noContours, out _, out faceBack));
        Assert.Equal((null, 34), (noContours, faceBack!.Length));

        foreach (var bad in new[] { all[..^1], [.. all.Where(p => p.Part != "eyeSize")], [.. all[..28], all[^1]] })
            Assert.Equal("wrong number of parts", ServerPart.CheckAll(Book, bad, out _, out _, out _, out _));
        Assert.Equal("chinOut twice", ServerPart.CheckAll(Book, [.. all, ("chinOut", 5L)], out _, out _, out _, out _));
        Assert.StartsWith("chinOut is outside", ServerPart.CheckAll(Book, [.. all[..^1], ("chinOut", 101L)], out _, out _, out _, out _));
        Assert.Equal("unknown part of the body", ServerPart.CheckAll(Book, [.. all[..^1], ("Chin forward", 5L)], out _, out _, out _, out _));       // its name in messages, not in the chat
        // no more than that is ever read
        var much = new NetWriter().UInt32(1).Guid(Guid.NewGuid()).Byte(4).Byte(2).VarUInt(65);
        for (var i = 0; i < 65; i++) much.String("feet").VarInt(1);
        Assert.Throws<NetFormatException>(() => { var q = new NetReader(much.ToArray()); Wear.Decode(ref q); });
    }

    [Fact]
    public void Only_who_knows_the_face_is_told_of_it()
    {
        uint[] bits = [Limits.KnowsBandages, Limits.KnowsLower, Limits.KnowsFace];
        Assert.Equal(3, bits.Distinct().Count());
        var world = new ServerTests.World();
        var server = new ServerPart(Book, new NewBody(() => []), Faces.Ours, () => new(), world);
        world.Current = Faces.Hers with { Shape = FaceBook.With(BodyShape.Normal, With(("browAngle", 45))) };
        foreach (var request in new[] { 7u, 7 | Limits.KnowsBandages, 7 | Limits.KnowsBandages | Limits.KnowsLower })
        {
            var old = server.Answer(new Ask(request, []), new(1));
            Assert.True(old.Values.Count <= 28);                                // what 1.1.0 and the first 1.1.1 can read
            Assert.DoesNotContain(old.Values, v => FaceBook.FindWire(v.Part) >= 0);
        }
        var has = server.Answer(new Ask(7 | Limits.KnowsLower | Limits.KnowsFace, []), new(1));
        Assert.Equal(45, has.Values.Single(v => v.Part == "browAngle").Value);

        // an older game sets its sliders: the face it doesn't know stays
        var answer = server.Answer(new Wear(8, world.Key.Id, Choice.None with { Figure = true }, ServerPart.PackValues(Book, new int[Book.Parts.Count], ContourBook.Zero(), lower: true)), new(1));
        Assert.Equal("", answer.Refused);
        Assert.Equal(With(("browAngle", 45)), FaceBook.Values(world.Current!.Shape));
        answer = server.Answer(new Wear(9 | Limits.KnowsFace, world.Key.Id, Choice.None with { Figure = true }, ServerPart.PackValues(Book, new int[Book.Parts.Count], ContourBook.Zero(), lower: true, With(("earPoint", 100)))), new(1));
        Assert.Equal("", answer.Refused);
        Assert.Equal(With(("earPoint", 100)), FaceBook.Values(world.Current!.Shape));
    }

    // ------------------------------------------------------------------------------------------------ the chat

    [Fact]
    public void The_chat_sets_sliders_ready_faces_and_puts_back()
    {
        int[]? Read(params string?[] words) => FaceCommand.Read(BodyType.Female, With(("noseLength", 10), ("noseWidth", 10), ("chinOut", 10)), words.ElementAtOrDefault(0), words.ElementAtOrDefault(1), words.ElementAtOrDefault(2));
        Assert.Null(Read());
        Assert.Equal(With(("noseLength", -37), ("noseWidth", 10), ("chinOut", 10)), Read("noselength", "-37"));
        Assert.Equal(With(("noseLength", 10), ("noseWidth", 10), ("chinOut", 10), ("jawWidth", 20)), Read("jaw", "width", "20"));
        Assert.Equal(With(("chinOut", 10)), Read("nose", "reset"));
        Assert.Equal(With(("noseLength", 10), ("noseWidth", 10)), Read("chinOut", "reset"));
        Assert.Equal(FaceBook.Zero(), Read("reset"));
        Assert.Equal(FacePicks.Embedded.For(BodyType.Female)[3].Values, Read("Elven"));
        Assert.Equal("Cheeks & Ears: cheekboneHeight, cheekboneWidth, cheekboneDepth, cheekFullness, earSize, earFlare, earPoint. Each with a number from -100 to 100, or reset.",
            Assert.Throws<CommandException>(() => Read("cheeks")).Message);
        foreach (var bad in new[] { ["rugged"], ["noseLength", "101"], ["noseLength"], ["beard", "5"], new[] { "nose", "5" } })
            Assert.StartsWith("/face and a ready face (default, soft, sculpted, elven, noble, youthful)", Assert.Throws<CommandException>(() => Read(bad)).Message);

        Assert.Equal((true, true, true, false, false, false, false), (FaceCommand.Means("face", "elven", null), FaceCommand.Means("Face", "jawWidth", "20"), FaceCommand.Means("face", "reset", null),
            FaceCommand.Means("face", "on", null), FaceCommand.Means("face", "OFF", null), FaceCommand.Means("face", null, null), FaceCommand.Means("waist", "20", null)));
    }

    [Fact]
    public void The_command_changes_the_character_and_says_what_shows()
    {
        var world = new ServerTests.World();
        var server = new ServerPart(Book, new NewBody(() => []), Faces.Ours, () => new(), world);
        world.Current = Faces.Ours.Put(Faces.Hers, true, SkinLight.On);
        Assert.Equal("Your face: Default.", server.Face(new(1), null, null, null));
        Assert.Equal("Your face: jaw width 20.", server.Face(new(1), "jawWidth", "20", null));
        Assert.Equal("Your face: Elven.", server.Command(new(1), "face", "elven").Reply);                     // the same with /figure face
        Assert.Equal("Your face: Elven. It shows on the detailed face: /figure face on.", (server.Command(new(1), "face", "off"), server.Face(new(1), null, null, null)).Item2);
        Assert.Equal(FacePicks.Embedded.For(BodyType.Female)[3].Values, FaceBook.Values(world.Current!.Shape));
        world.Current = Faces.Other with { Shape = world.Current.Shape };
        Assert.EndsWith("Your face has no detailed version, so it doesn't show it.", server.Face(new(1), null, null, null));
        server.Command(new(1), "waist", "-20");
        Assert.NotEqual(FaceBook.Zero(), FaceBook.Values(world.Current!.Shape));                               // the figure's sliders leave it alone
        server.Command(new(1), "off");                                                                       // the game's own look, all of it
        Assert.Empty(world.Current!.Shape.OwnBones);
    }
}

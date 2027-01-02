// SPDX-License-Identifier: MIT
using Kiln;
using Kiln.TestKit;
using RefinedBodies.Editor;
using RefinedBodies.Figure;
using RefinedBodies.Net;

namespace RefinedBodies.Offline;

public sealed class ServerTests
{
    private static readonly FigureBook Book = FigureBook.Embedded;
    private static readonly EntityId Player = new(1);
    private readonly World _world = new();
    private readonly ServerSettings _settings = new();
    private readonly ServerPart _server;

    public ServerTests() => _server = new ServerPart(Book, new NewBody(() => []), Faces.None, () => _settings, _world);

    [Theory]
    [InlineData(BodyType.Female)]
    [InlineData(BodyType.Male)]
    public void Default_is_once_per_character_even_without_a_model(BodyType sex)
    {
        var original = new BodyShape { Height = 1.12f, Width = 1.25f, Camera = 1.15f, Step = 1.03f, Colliders = 0.97f, Labels = 1.06f };
        _world.Current = new() { Body = sex, Shape = original };
        _server.Welcome(Player, false);
        Assert.Equal(0, _world.Writes);
        _server.Welcome(Player, true);
        Assert.Equal(Book.Picks[1].For(sex), Book.Values(_world.Current.Shape));
        Assert.Equal(original, _world.Current.Shape with { Proportions = null });
        Assert.NotNull(_world.Figure(_world.Key));

        // An external reset, another join, and a different character in the same player slot.
        _world.Current = _world.Current with { Shape = original };
        _server.Welcome(Player, true);
        Assert.Equal(original, _world.Current.Shape);
        _world.Key = new CharacterKey(_world.Key.Account, Guid.NewGuid());
        _server.Welcome(Player, true);
        Assert.Equal(2, _world.Writes);
    }

    [Fact]
    public void Disabled_default_and_existing_sizes_are_left_alone()
    {
        _settings.NewFigureForEverybody = false;
        _server.Welcome(Player, true);
        Assert.Empty(_world.Marked);
        _settings.NewFigureForEverybody = true;
        foreach (var sizes in new BodyProportions[]
        {
            new() { Bones = new Dictionary<string, BoneSize> { ["j50"] = new(1, 1.2f) } },
            new() { Hands = new(1.5f, 1) }, new() { Head = new() },
            Book.With(BodyShape.Normal, Book.Picks[3].Female).Proportions!,
        })
        {
            _world.Current = new() { Shape = new() { Proportions = sizes } };
            _server.Welcome(Player, true);
            Assert.Equal(sizes, _world.Current.Shape.Proportions);
        }
        Assert.Equal(0, _world.Writes);
    }

    /// <summary>Every Refined that was ever shipped, with the book it was made by.</summary>
    private static IEnumerable<(FigureBook Book, BodyType Sex, int[] Values)> Old()
    {
        using var file = System.Text.Json.JsonDocument.Parse(OwnFiles.Text("old-figures.json"));
        foreach (var v in file.RootElement.GetProperty("versions").EnumerateObject())
        {
            var book = new FigureBook(v.Value.GetRawText(), """{ "pages": [], "figures": [] }""");
            yield return (book, BodyType.Female, book.Picks[1].Female);
            yield return (book, BodyType.Male, book.Picks[1].Male);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Old_refined_sizes_become_todays_and_the_rest_of_the_shape_stays(bool marked)
    {
        var plain = new BodyShape { Height = 1.12f, Camera = 1.15f };
        var other = plain with { Proportions = new() { Torso = new(1.05f, 1.2f), Bones = new Dictionary<string, BoneSize> { ["j50"] = new(1, 1.2f) } } };
        Assert.Equal(2 * OldFigures.Embedded.Count, Old().Count());
        foreach (var (old, sex, values) in Old())
            foreach (var before in new[] { plain, other })
                foreach (var now in new[] { BodyType.Female, BodyType.Male })      // a changed sex kept the old sizes
                {
                    _settings.NewFigureForEverybody = marked;                       // it is no new gift, so the setting doesn't matter
                    _world.Marked.Clear();
                    if (marked) _world.Marked[_world.Key] = 0;                      // as 0.2.2 and before left it
                    _world.Current = new() { Body = now, Shape = old.With(before, values) };
                    _server.Welcome(Player, false);
                    Assert.Equal(old.With(before, values), _world.Current.Shape);   // only on joining
                    _server.Welcome(Player, true);
                    Assert.Equal(Book.With(before, Book.Picks[1].For(now)), _world.Current.Shape);
                    Assert.NotNull(_world.Figure(_world.Key));
                    var writes = _world.Writes;
                    _server.Welcome(Player, true);
                    Assert.Equal(writes, _world.Writes);
                }
    }

    [Fact]
    public void Old_refined_under_a_long_bone_name_becomes_todays_unless_edited()
    {
        var other = new BodyShape { Height = 1.12f, Proportions = new() { Bones = new Dictionary<string, BoneSize> { ["j17_Head"] = new(1, 1.2f) } } };
        var start = other with
        {
            Proportions = other.Proportions! with
            {
                Bones = new Dictionary<string, BoneSize>(other.Proportions.Bones) { ["j3_KneeL"] = new(1, 1.13f), ["j15_Chest"] = new(1, 1.13f) },
            },
        };
        foreach (var (old, sex, values) in Old())
        {
            var shape = old.With(start, values);
            Assert.True(shape.Proportions!.Bones.ContainsKey("j3_KneeL") && shape.Proportions.Bones.ContainsKey("j15_Chest"));
            _world.Marked.Clear();
            _world.Current = new() { Body = sex, Shape = shape };
            _server.Welcome(Player, true);
            Assert.Equal(Book.With(other, Book.Picks[1].For(sex)), _world.Current.Shape);
            Assert.Equal(OldFigures.Embedded.Count, _world.Figure(_world.Key));

            var edited = shape with
            {
                Proportions = shape.Proportions with
                {
                    Bones = new Dictionary<string, BoneSize>(shape.Proportions.Bones)
                    {
                        ["j3_KneeL"] = shape.Proportions.Bones["j3_KneeL"] with { Thickness = shape.Proportions.Bones["j3_KneeL"].Thickness + 0.01f },
                    },
                },
            };
            var writes = _world.Writes;
            _world.Marked.Clear();
            _world.Current = new() { Body = sex, Shape = edited };
            _server.Welcome(Player, true);
            Assert.Equal(edited, _world.Current.Shape);
            Assert.Equal(writes, _world.Writes);
        }
    }

    [Fact]
    public void One_slider_moved_away_from_an_old_refined_is_the_players_own_figure()
    {
        foreach (var (old, sex, values) in Old())
            for (var part = 0; part < values.Length; part++)
                foreach (var by in new[] { -1, 1 })
                {
                    int[] mine = [.. values];
                    mine[part] += by;
                    var shape = old.With(BodyShape.Normal, mine);
                    _world.Current = new() { Body = sex, Shape = shape };
                    _server.Welcome(Player, true);
                    Assert.Equal(shape, _world.Current.Shape);
                }
        Assert.Equal(0, _world.Writes);
    }

    [Fact]
    public void A_hand_set_bone_added_since_an_old_refined_stays_on_join()
    {
        var custom = new BoneSize(1f, 1.20f);
        foreach (var (old, _, values) in Old())
            foreach (var bone in new[] { "j10", "j98", "j99" })
            {
                var baseShape = old.With(BodyShape.Normal, values);
                var bones = new Dictionary<string, BoneSize>(baseShape.Proportions!.Bones, StringComparer.Ordinal) { [bone] = custom };
                var shape = baseShape with { Proportions = baseShape.Proportions with { Bones = bones } };
                foreach (var now in new[] { BodyType.Female, BodyType.Male })
                    foreach (var known in new int?[] { 0, null })
                    {
                        _world.Marked.Clear();
                        if (known is { } k) _world.Marked[_world.Key] = k;
                        _world.Current = new() { Body = now, Shape = shape };
                        _server.Welcome(Player, true);
                        Assert.Equal(shape, _world.Current.Shape);
                        Assert.Equal(known, _world.Figure(_world.Key));
                    }
            }
        Assert.Equal(0, _world.Writes);
    }

    [Fact]
    public void Sizes_of_an_old_refined_set_by_hand_on_todays_sliders_stay()
    {
        // Refined up to 0.2.2 is today's with the arm length at 0
        int[] mine = [.. Book.Picks[1].Female];
        Assert.NotEqual(0, mine[Book.Find("armLength")]);
        mine[Book.Find("armLength")] = 0;
        var (old, _, values) = Old().Last(o => o.Sex == BodyType.Female);
        var shape = Book.With(BodyShape.Normal, mine);
        Assert.Equal(old.With(BodyShape.Normal, values), shape);

        _world.Current = new() { Body = BodyType.Female };
        _server.Welcome(Player, true);
        Assert.Equal(Book.Picks[1].Female, Book.Values(_world.Current.Shape));
        Assert.True(_server.Put(Player, FigureCommand.Read(Book, BodyType.Female, Book.Picks[1].Female, "arm", "length", "0").Values, new Choice(true, null, null)));
        for (var join = 0; join < 3; join++) _server.Welcome(Player, true);
        Assert.Equal(shape, _world.Current.Shape);

        // the same sizes from the version whose Refined they were: today's, once
        _world.Marked[_world.Key] = OldFigures.Embedded.Count - 1;
        _server.Welcome(Player, true);
        Assert.Equal(Book.Picks[1].Female, Book.Values(_world.Current.Shape));
        Assert.Equal(OldFigures.Embedded.Count, _world.Figure(_world.Key));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void A_preset_at_the_barber_gets_the_new_body_back_unless_it_is_off_and_keeps_its_head(bool? choice, bool on)
    {
        LookItemRef chest = new(77), head = new(78);
        var server = new ServerPart(Book, new NewBody(() => [(BodyPartSlot.Chest, chest, SkinLight.On)]), Faces.None, () => _settings, _world);
        _world.Switch = choice;
        _world.Current = new CharacterLook { Body = BodyType.Male }.WithPart(BodyPartSlot.Head, head);
        server.AfterBarber(Player, BodyType.Female);
        Assert.Equal((head, on ? chest : (LookItemRef?)null), (_world.Current.Part(BodyPartSlot.Head)!.Value, _world.Current.Part(BodyPartSlot.Chest)));
        Assert.Empty(_world.Marked);
    }

    [Fact]
    public void A_picked_figure_follows_another_sex_at_the_barber_and_a_hand_set_one_stays()
    {
        foreach (var pick in Book.Picks.Skip(1))
        {
            _world.Current = new() { Body = BodyType.Male, Shape = Book.With(new() { Height = 1.1f }, pick.Female) };
            _server.AfterBarber(Player, BodyType.Female);
            Assert.Equal(Book.With(new() { Height = 1.1f }, pick.Male), _world.Current.Shape);
        }
        var writes = _world.Writes;
        int[] mine = [.. Book.Picks[1].Female];
        mine[0]++;
        foreach (var (values, before) in new[] { (mine, BodyType.Female), (Book.Picks[1].Male, BodyType.Male), (new int[mine.Length], BodyType.Female) })
        {
            _world.Current = new() { Body = BodyType.Male, Shape = Book.With(BodyShape.Normal, values) };
            _server.AfterBarber(Player, before);
        }
        Assert.Equal(writes, _world.Writes);
    }

    [Fact]
    public void A_sex_change_at_the_barber_keeps_a_hand_edited_bone_even_when_the_sliders_still_match()
    {
        var female = Book.With(BodyShape.Normal, Book.Picks[1].Female);
        var male = Book.With(BodyShape.Normal, Book.Picks[1].Male);
        BodyShape Edit(BodyShape shape, Action<Dictionary<string, BoneSize>> edit)
        {
            var bones = new Dictionary<string, BoneSize>(shape.Proportions!.Bones, StringComparer.Ordinal);
            edit(bones);
            return shape with { Proportions = shape.Proportions with { Bones = bones } };
        }

        // Only the right calf changes (j7); Values reads Calves from j3, so all 15 slider numbers still look like female Refined.
        var rightCalf = Edit(female, b => b["j7"] = b["j7"] with { Thickness = 1.30f });
        var longName = Edit(female, b => { var s = b["j7"]; b.Remove("j7"); b["j7_KneeR"] = s with { Thickness = 1.30f }; });
        var rounded = Edit(female, b => b["j3"] = b["j3"] with { Thickness = b["j3"].Thickness + 0.001f });
        var rightThigh = Edit(male, b => b["j6"] = new(1f, 1.30f));

        foreach (var (shape, before, now) in new[]
        {
            (rightCalf, BodyType.Female, BodyType.Male),
            (longName, BodyType.Female, BodyType.Male),
            (rounded, BodyType.Female, BodyType.Male),
            (rightThigh, BodyType.Male, BodyType.Female),
        })
        {
            Assert.Equal(Book.Picks[1].For(before), Book.Values(shape));
            _world.Current = new() { Body = now, Shape = shape };
            _server.AfterBarber(Player, before);
            Assert.Equal(shape, _world.Current.Shape);
        }
        Assert.Equal(0, _world.Writes);

        // An unchanged preset on top of another mod's unrelated sizes still follows the new sex.
        var other = new BodyShape
        {
            Height = 1.1f, Width = 1.21f,
            Proportions = new() { Torso = new(1.05f, 1.2f), Bones = new Dictionary<string, BoneSize> { ["j50"] = new(1f, 1.2f) } },
        };
        _world.Current = new() { Body = BodyType.Male, Shape = Book.With(other, Book.Picks[1].Female) };
        _server.AfterBarber(Player, BodyType.Female);
        Assert.Equal(Book.With(other, Book.Picks[1].Male), _world.Current.Shape);
    }

    [Fact]
    public void Off_brings_the_games_body_back_and_leaves_nothing_of_ours()
    {
        var part = new LookItemRef(77);
        var server = new ServerPart(Book, new NewBody(() => [(BodyPartSlot.Chest, part, SkinLight.On)]), Faces.Ours, () => _settings, _world);
        var before = _world.Current = Faces.Hers;
        server.Welcome(Player, true);
        Assert.Equal((part, Faces.Her), (_world.Current!.Part(BodyPartSlot.Chest)!.Value, _world.Current.Part(BodyPartSlot.Head)!.Value));
        var (values, choice) = FigureCommand.Read(Book, BodyType.Female, server.Read(Player)!.Values, "off", null);
        Assert.True(server.Put(Player, values, choice));
        Assert.Equal(before, _world.Current);
        server.Welcome(Player, true);
        server.AfterBarber(Player, BodyType.Female);
        Assert.Equal(before, _world.Current);
    }

    // The same models once more with another skin: the light changes the parts, never which of them are on.
    private static (ServerPart, LookItemRef Chest, LookItemRef Feet, int Off, int Strong) Lit(ServerSettings settings, World world, bool strong = true)
    {
        LookItemRef chest = new(70), feet = new(71);
        LookItemRef At(LookItemRef part, SkinLight light) => new(part.Value + 100 * (uint)light);
        SkinLight[] lights = strong ? Enum.GetValues<SkinLight>() : [SkinLight.On, SkinLight.Off];
        var body = new NewBody(() => [.. from l in lights from p in new[] { (Slot: BodyPartSlot.Chest, Part: chest), (Slot: BodyPartSlot.Feet, Part: feet) } select (p.Slot, At(p.Part, l), l)]);
        var face = new NewFace(() => [.. from l in lights select (Faces.Hers.Preset, BodyType.Female, At(Faces.Her, l), l)]);
        return (new ServerPart(Book, body, face, () => settings, world), chest, feet, 100 * (int)SkinLight.Off, 100 * (int)SkinLight.Strong);
    }

    private uint[] Worn() => [.. new[] { BodyPartSlot.Chest, BodyPartSlot.Feet, BodyPartSlot.Head }.Select(s => _world.Current!.Part(s)?.Value ?? 0)];

    [Fact]
    public void The_light_under_the_skin_is_kept_and_changes_nothing_else()
    {
        var (server, _, _, off, strong) = Lit(_settings, _world);
        uint[] At(int light) => [(uint)(70 + light), (uint)(71 + light), (uint)(501 + light)];
        _world.Current = Faces.Hers;
        server.Welcome(Player, true);
        Assert.Equal(At(0), Worn());
        var before = _world.Current;
        foreach (var (word, light) in new[] { ("strong", strong), ("OFF", off), ("Strong", strong) })
        {
            var (values, choice) = FigureCommand.Read(Book, BodyType.Female, server.Read(Player)!.Values, "skinlight", word);
            Assert.True(server.Put(Player, values, choice));
            Assert.Equal(At(light), Worn());
            Assert.Equal((true, true, choice.Light), (server.Read(Player)!.NewBody, server.Read(Player)!.NewFace, server.Read(Player)!.Light));
        }
        // joining again, the barber, and each switch off and on: the light stays
        server.Welcome(Player, true);
        server.AfterBarber(Player, BodyType.Female);
        Assert.Equal(At(strong), Worn());
        Assert.True(server.Put(Player, null, Choice.None with { NewBody = false }));
        Assert.Equal([0u, 0u, (uint)(501 + strong)], Worn());
        Assert.True(server.Put(Player, null, Choice.None with { Light = SkinLight.Off }));
        Assert.Equal([0u, 0u, (uint)(501 + off)], Worn());
        Assert.True(server.Put(Player, null, Choice.None with { NewBody = true, NewFace = false }));
        Assert.Equal([(uint)(70 + off), (uint)(71 + off), 0u], Worn());
        Assert.True(server.Put(Player, null, Choice.None with { NewFace = true, Light = SkinLight.On }));
        Assert.Equal(before, _world.Current);
        // the preset the player picks at the barber takes every part off, or brings the usual ones: hers come back
        _world.Skin = SkinLight.Strong;
        server.AfterBarber(Player, BodyType.Female);
        Assert.Equal(At(strong), Worn());
        _world.Current = Faces.Hers;
        server.AfterBarber(Player, BodyType.Female);
        Assert.Equal(At(strong), Worn());
        Assert.True(server.Put(Player, null, new Choice(false, false, false)));
        Assert.Equal([0u, 0u, 0u], Worn());
    }

    [Fact]
    public void The_light_leaves_other_mods_parts_alone_and_falls_back_to_the_usual_one()
    {
        var (server, _, _, off, _) = Lit(_settings, _world, strong: false);
        _world.Current = Faces.Hers.WithPart(BodyPartSlot.Chest, new(900));
        server.Welcome(Player, true);
        Assert.Equal([900u, 71u, 501u], Worn());
        Assert.True(server.Put(Player, null, Choice.None with { Light = SkinLight.Off }));
        Assert.Equal([900u, (uint)(71 + off), (uint)(501 + off)], Worn());
        _world.Skin = SkinLight.Strong;                     // chosen with a version that has it
        server.Welcome(Player, true);
        Assert.Equal([900u, 71u, 501u], Worn());
        _world.Refuse = true;
        Assert.False(server.Put(Player, null, Choice.None with { Light = SkinLight.Off }));
        Assert.Equal(SkinLight.Strong, _world.Skin);
    }

    [Theory]
    [InlineData("refined-bodies:body-chest", "body-chest", 0)]
    [InlineData("refined-bodies:unlit-body-chest", "body-chest", 1)]
    [InlineData("refined-bodies:strong-head-female-01", "head-female-01", 2)]
    [InlineData("refined-bodies:strong", null, 0)]
    [InlineData("refined-bodies:other-body-chest", null, 0)]
    [InlineData("other:body-chest", null, 0)]
    [InlineData(null, null, 0)]
    public void Our_models_are_known_by_their_names(string? block, string? name, int light) =>
        Assert.Equal(name is null ? null : (name, (SkinLight)light), SkinLights.Of(block));

    [Theory]
    [InlineData("refined-bodies-nude:nude-body-chest", "refined-bodies:body-chest")]
    [InlineData("refined-bodies-nude:unlit-nude-body-upper-legs", "refined-bodies:unlit-body-upper-legs")]
    [InlineData("refined-bodies-nude:strong-nude-body-feet", "refined-bodies:strong-body-feet")]
    [InlineData("refined-bodies:body-chest", null)]
    [InlineData("other:nude-body-chest", null)]
    [InlineData(null, null)]
    public void The_nude_add_ons_part_stands_for_ours_under_it(string? block, string? ours) => Assert.Equal(ours, SkinLights.UnderAddOn(block));

    [Fact]
    public void A_face_of_ones_own_sex_with_a_new_version_becomes_ours_and_every_other_face_stays()
    {
        _settings.NewFigureForEverybody = false;
        var server = new ServerPart(Book, new NewBody(() => []), Faces.Ours, () => _settings, _world);
        foreach (var preset in CharacterCatalog.Presets.Where(p => p.Offered))
            foreach (var sex in new[] { BodyType.Female, BodyType.Male })
            {
                var plain = _world.Current = preset.Look with { Body = sex };
                server.Welcome(Player, true);
                var ours = sex != preset.Body ? (LookItemRef?)null : preset.Number switch { 1 => Faces.Him, 2 => Faces.Her, 17 => Faces.Him09, _ => null };
                Assert.Equal(ours is { } part ? plain.WithPart(BodyPartSlot.Head, part) : plain, _world.Current);
                Assert.Equal((true, ours is not null), (server.Read(Player)!.NewFace, server.Read(Player)!.FaceFits));
            }
        Assert.Equal(3, _world.Writes);
        _settings.NewFaceForEverybody = false;
        _world.Current = Faces.Hers;
        server.Welcome(Player, true);
        Assert.Equal(Faces.Hers, _world.Current);
        Assert.Null(_world.FaceSwitch);                 // a default is no choice
    }

    [Fact]
    public void A_face_switched_off_stays_off_and_ours_goes_with_the_face_it_belongs_to()
    {
        _settings.NewFigureForEverybody = false;
        var server = new ServerPart(Book, new NewBody(() => []), Faces.Ours, () => _settings, _world);
        void Barber(CharacterLook picked)
        {
            var before = _world.Current!.Body;
            _world.Current = picked;
            server.AfterBarber(Player, before);
        }
        LookItemRef? Head() => _world.Current!.Part(BodyPartSlot.Head);

        _world.Current = Faces.Hers;
        server.Welcome(Player, true);
        Assert.Equal(Faces.Her, Head());
        Barber(_world.Current with { Preset = Faces.Other.Preset });        // even if the barber left our part on
        Assert.Null(Head());
        Barber(Faces.His);
        Assert.Equal(Faces.Him, Head());
        Barber(_world.Current with { Preset = Faces.His09.Preset });        // from one of ours to another
        Assert.Equal(Faces.Him09, Head());
        Barber(_world.Current with { Preset = Faces.Hers.Preset, Body = BodyType.Female });
        Assert.Equal(Faces.Her, Head());

        Assert.True(server.Put(Player, null, Choice.None with { NewFace = false }));
        Assert.Null(Head());
        server.Welcome(Player, true);
        Barber(Faces.His);
        Barber(Faces.Hers);
        Assert.Null(Head());
        Assert.False(server.Read(Player)!.NewFace);

        Barber(Faces.Other);                                                // switched on while another face is on: for later
        Assert.True(server.Put(Player, null, Choice.None with { NewFace = true }));
        Assert.Equal(Faces.Other, _world.Current);
        Barber(Faces.Hers);
        Assert.Equal(Faces.Her, Head());

        var theirs = Faces.Hers.WithPart(BodyPartSlot.Head, new(900));      // another mod's head
        Barber(theirs);
        server.Welcome(Player, true);
        Assert.False(server.Read(Player)!.NewFace);
        Assert.True(server.Put(Player, null, Choice.None with { NewFace = false }));
        Assert.Equal(theirs, _world.Current);
    }

    [Fact]
    public void Every_row_of_the_table_is_a_face_a_player_can_pick()
    {
        Assert.Equal(NewFace.Table.Count, NewFace.Table.Select(f => f.Block).Distinct().Count());
        Assert.Equal(NewFace.Table.Count, NewFace.Table.Select(f => f.Face).Distinct().Count());
        foreach (var (block, face, body, _) in NewFace.Table)
        {
            var preset = Assert.Single(CharacterCatalog.Presets, p => p.Id == face);
            Assert.Equal((true, body), (preset.Offered, preset.Body));
            Assert.StartsWith("head-" + body.ToString().ToLowerInvariant() + "-", block, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_creator_choice_of_the_face_counts_once_and_never_undoes_a_later_one()
    {
        var server = new ServerPart(Book, new NewBody(() => []), Faces.Ours, () => _settings, _world);
        var me = _world.Key.Id;
        _world.Current = Faces.His.WithPart(BodyPartSlot.Head, Faces.Him);
        var has = server.Answer(new Ask(1, [(me, Choice.None with { NewFace = false })]), Player);
        Assert.True(has.Taken);
        Assert.False(has.NewFace);
        Assert.Null(_world.Current.Part(BodyPartSlot.Head));
        Assert.True(server.Answer(new Wear(2, me, Choice.None with { NewFace = true }, null), Player).NewFace);
        Assert.True(server.Answer(new Ask(3, [(me, Choice.None with { NewFace = false })]), Player).NewFace);
        Assert.Equal(Faces.Him, _world.Current.Part(BodyPartSlot.Head));
    }

    [Theory]
    [InlineData("off")]
    [InlineData("Game")]
    public void Explicit_zero_is_a_choice_even_on_a_normal_character(string command)
    {
        var zero = FigureCommand.Read(Book, BodyType.Female, Book.Values(_world.Current!.Shape), command, null).Values;
        Assert.True(_server.Put(Player, zero, new Choice(true, null, null)));
        _server.Welcome(Player, true);
        Assert.Equal(0, _world.Writes);
        Assert.NotNull(_world.Figure(_world.Key));
    }

    [Fact]
    public void Only_a_single_matching_creator_choice_prevents_the_default()
    {
        var other = Guid.NewGuid();
        var me = _world.Key.Id;
        var game = new Choice(true, null, null);
        Assert.False(_server.Answer(new Ask(1, [(other, game)]), Player).Taken);
        Assert.False(_server.Answer(new Ask(2, [(me, game), (me, game)]), Player).Taken);
        Assert.Empty(_world.Marked);
        var answer = _server.Answer(new Ask(3, [(other, game), (me, game)]), Player);
        Assert.True(answer.Taken);
        Assert.Equal(me, answer.Character);
        Assert.Equal(3u, answer.Request);
        _server.Welcome(Player, true);
        Assert.Equal(0, _world.Writes);
    }

    [Fact]
    public void Early_or_stale_edits_and_refused_changes_leave_no_choice()
    {
        var me = _world.Key.Id;
        var wear = new Wear(7, me, new Choice(true, false, null), [.. Book.Parts.Select(p => (p.Id, 15L))]);
        _world.Key = default;
        Assert.Empty(_server.Answer(wear, Player).Values);
        _world.Key = new CharacterKey(1, Guid.NewGuid());
        Assert.Empty(_server.Answer(wear, Player).Values);
        _world.Key = new CharacterKey(1, me);
        _world.Current = null;
        Assert.Empty(_server.Answer(wear, Player).Values);
        Assert.False(_server.Answer(new Ask(1, [(me, wear.Choice)]), Player).Taken);
        _world.Current = new();
        _world.Refuse = true;
        Assert.NotEmpty(_server.Answer(wear, Player).Refused);
        _server.Welcome(Player, true);
        Assert.Empty(_world.Marked);
        Assert.Equal(0, _world.Writes);
    }

    [Fact]
    public void The_handshake_can_bring_a_creator_choice_even_with_character_imports_off()
    {
        Assert.True(RefinedBodiesMod.WaitForPeer(false, false, null, false));
        Assert.True(RefinedBodiesMod.WaitForPeer(false, false, NetPeerState.Connecting, false));
        Assert.False(RefinedBodiesMod.WaitForPeer(false, false, NetPeerState.Ready, true));
        Assert.True(RefinedBodiesMod.WaitForPeer(false, true, NetPeerState.Ready, true));
        Assert.False(RefinedBodiesMod.WaitForPeer(false, true, NetPeerState.Vanilla, false));
        Assert.False(RefinedBodiesMod.WaitForPeer(true, false, null, false));
    }

    [Fact]
    public void A_refused_host_creator_choice_leaves_original_alone_and_logs_the_refusal()
    {
        LookItemRef chest = new(77);
        _settings.NewFigureForEverybody = true;
        _settings.NewBodyForEverybody = false;
        _settings.NewFaceForEverybody = false;
        _world.Allow = look => look.Part(BodyPartSlot.Chest) != chest;
        var server = new ServerPart(Book, new NewBody(() => [(BodyPartSlot.Chest, chest, SkinLight.On)]), Faces.None, () => _settings, _world);
        using var kiln = new KilnHarness();
        var mod = kiln.Load<RefinedBodiesMod>();
        kiln.Step();
        var channel = kiln.As(mod, () => Network.Channel("refined-bodies:host-refusal-test", "1", required: false));
        try
        {
            using (var editor = new LiveEditorGame(Book, mod.Context, server, channel))
            {
                var me = _world.Key.Id;
                editor.Remember(me, new Choice(true, true, null));

                var handled = editor.TransferLocal(Player, me);
                if (!handled) server.Welcome(Player, true);
                Assert.True(handled);
                Assert.Null(_world.Current!.Shape.Proportions);
                Assert.Null(_world.Current.Part(BodyPartSlot.Chest));
                Assert.Empty(_world.Marked);
                Assert.Equal(0, _world.Writes);
                Assert.Contains(kiln.LogsOf(mod), l => l.Level == LogLevel.Warn && l.Text.Contains("creator choice"));
            }

            // The pending choice stayed saved: once the model is allowed, Original is kept and the model goes on.
            using (var editor = new LiveEditorGame(Book, mod.Context, server, channel))
            {
                var me = _world.Key.Id;
                _world.Allow = null;
                var handled = editor.TransferLocal(Player, me);
                if (!handled) server.Welcome(Player, true);
                Assert.True(handled);
                Assert.Null(_world.Current!.Shape.Proportions);
                Assert.Equal(chest, _world.Current.Part(BodyPartSlot.Chest));
                Assert.NotNull(_world.Figure(_world.Key));
                Assert.Equal(true, _world.Body(_world.Key));

                _world.Key = new CharacterKey(1, Guid.NewGuid());
                _world.Current = new();
                _world.Switch = null;
                Assert.False(editor.TransferLocal(Player, _world.Key.Id));
                server.Welcome(Player, true);
                Assert.Equal(Book.Picks[1].For(BodyType.Female), Book.Values(_world.Current.Shape));
            }
        }
        finally
        {
            kiln.As(mod, channel.Dispose);
        }
    }

    [Fact]
    public void Request_bursts_are_bounded_and_a_new_peer_has_its_own_budget()
    {
        var gate = new Requests();
        Assert.Equal(3, Enumerable.Range(0, 1000).Count(_ => gate.Admit(100)));
        Assert.True(new Requests().Admit(100));
        Assert.True(gate.Admit(300));
        Assert.False(gate.Admit(300));
    }

    internal sealed class World : IFigureWorld
    {
        public CharacterKey Key = new(1, Guid.NewGuid());
        public CharacterLook? Current = new();
        public readonly Dictionary<CharacterKey, int> Marked = [];
        public bool Refuse;
        public Func<CharacterLook, bool>? Allow;
        public int Writes;
        public CharacterKey Who(EntityId player) => Key;
        public CharacterLook? Look(EntityId player) => Current;
        public int? Figure(CharacterKey key) => Marked.TryGetValue(key, out var known) ? known : null;
        public bool? Switch;
        public bool? Body(CharacterKey key) => Switch;
        public bool? FaceSwitch;
        public bool? Face(CharacterKey key) => FaceSwitch;
        public SkinLight? Skin;
        public SkinLight? Light(CharacterKey key) => Skin;
        public bool? Wraps;
        public bool? Bandages(CharacterKey key) => Wraps;
        public void Record(CharacterKey key, Choice choice)
        {
            if (choice.Figure) Marked[key] = OldFigures.Embedded.Count;
            Switch = choice.NewBody ?? Switch;
            FaceSwitch = choice.NewFace ?? FaceSwitch;
            Skin = choice.Light ?? Skin;
            Wraps = choice.Bandages ?? Wraps;
        }
        public bool Set(EntityId player, CharacterLook look)
        {
            if (Refuse || Allow?.Invoke(look) == false) return false;
            Current = look;
            Writes++;
            return true;
        }
    }
}

/// <summary>A face that is really new: a mod's preset with a head of its own, picked as a tile in the game's list.</summary>
public sealed class TileTests
{
    // The tile stands on the game's ninth face of his, which has a version of ours: the tile's head counts, not that one.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_switch_has_no_say_over_a_face_that_brings_its_own_head(bool on)
    {
        var ours = new NewFace(() => [(new(0x8dda1c5c), BodyType.Male, Faces.Him, SkinLight.On), (new(0x661de1ac), BodyType.Male, Faces.Him09, SkinLight.On)],
            preset => preset == Faces.His09.Preset);
        var picked = Faces.His09.WithPart(BodyPartSlot.Head, new(777));
        Assert.Equal(picked, ours.Put(picked, on));
        Assert.Equal((false, false), (ours.Fits(picked), ours.IsOn(picked)));
        Assert.Equal(on ? Faces.Him : null, ours.Put(Faces.His, on).Part(BodyPartSlot.Head));
    }
}

/// <summary>Three faces of ours without a package, two of them his, and the game's looks they belong to.</summary>
internal static class Faces
{
    public static readonly LookItemRef Her = new(501), Him = new(502), Him09 = new(503);
    public static readonly CharacterLook His = CharacterCatalog.Presets[0].Look, Hers = CharacterCatalog.Presets[1].Look, Other = CharacterCatalog.Presets[3].Look,
        His09 = CharacterCatalog.Presets.Single(p => p.Id == new CharacterPresetRef(0x661de1ac)).Look;
    public static readonly NewFace None = new(() => []),
        Ours = new(() => [(new(0x4275c6ca), BodyType.Female, Her, SkinLight.On), (new(0x8dda1c5c), BodyType.Male, Him, SkinLight.On), (new(0x661de1ac), BodyType.Male, Him09, SkinLight.On)]);
}

// SPDX-License-Identifier: MIT
using Kiln;
using Kiln.TestKit;
using RefinedBodies.Editor;
using RefinedBodies.Figure;
using RefinedBodies.Net;

namespace RefinedBodies.Offline;

/// <summary>The tab's rules against a simulated game: one character, a draft, and answers that come when the test lets them.</summary>
[Collection("words")]
public sealed class EditorTests
{
    private static readonly FigureBook Book = FigureBook.Embedded;
    private static readonly int Waist = Book.Find("waist"), Hips = Book.Find("hips");

    [Fact]
    public void Barber_in_ones_own_world_drafts_on_top_of_what_the_character_has()
    {
        var game = new Game { Character = new BodyShape { Height = 1.2f, Proportions = new() { Bones = new Dictionary<string, BoneSize> { ["j50"] = new(1, 2) } } } };
        game.Character = Book.With(game.Character, With((Waist, -40)));
        var tab = game.Open(Where.OwnWorld);
        Assert.False(game.Shown.Ready);          // nothing to move until the character is read
        tab.Slide(Waist, 50);
        Assert.Empty(game.Drafts);

        game.Answer();
        Assert.True(game.Shown.Ready);
        Assert.Equal(-40, game.Shown.Values[Waist]);
        tab.Slide(Hips, 22);                     // the bar's own steps are of 5
        var draft = Assert.Single(game.Drafts).Shape;
        Assert.Equal(1.2f, draft.Height);
        Assert.Equal(new BoneSize(1, 2), draft.Proportions!.Bones["j50"]);
        Assert.Equal((-40, 20), (Book.Values(draft)[Waist], Book.Values(draft)[Hips]));
        Assert.Empty(game.Worn);                 // so Cancel cancels
        tab.Close(applied: false, Guid.Empty);
        Assert.Empty(game.Worn);
    }

    [Theory]
    [InlineData((int)Where.OwnWorld)]
    [InlineData((int)Where.Server)]
    public void A_visit_without_a_click_in_the_tab_touches_nothing(int where)
    {
        var game = new Game { Character = Book.With(BodyShape.Normal, With((Waist, -40))) };
        var tab = game.Open((Where)where);
        game.Answer();
        tab.TurnBuild(2);
        tab.Close(applied: true, Guid.Empty);
        Assert.Empty(game.Drafts);
        Assert.Empty(game.Worn);
    }

    [Fact]
    public void On_a_server_the_figure_is_sent_once_and_only_with_apply()
    {
        var game = new Game();
        var tab = game.Open(Where.Server);
        game.Answer();
        tab.Slide(Waist, -40);
        Assert.Empty(game.Drafts);
        Assert.Empty(game.Worn);
        tab.Close(applied: true, Guid.Empty);
        tab.Close(applied: true, Guid.Empty);
        Assert.Equal(-40, Assert.Single(game.Worn).Values[Waist]);

        // a Kiln that keeps the draft there itself: drafted, not sent as well
        game = new Game { KilnKeepsServerDrafts = true };
        tab = game.Open(Where.Server);
        game.Answer();
        tab.Slide(Waist, -40);
        tab.Close(applied: true, Guid.Empty);
        Assert.Single(game.Drafts);
        Assert.Empty(game.Worn);
    }

    [Fact]
    public void Keep_works_without_the_barbers_apply_and_apply_after_it_sends_nothing_again()
    {
        var game = new Game();
        var tab = game.Open(Where.Server);
        game.Answer();
        Assert.False(game.Shown.Unsaved);
        tab.Slide(Waist, -40);
        Assert.True(game.Shown.Unsaved);
        tab.Keep();
        Assert.Single(game.Worn);
        game.Answer();
        Assert.False(game.Shown.Unsaved);
        Assert.Equal(-40, game.Shown.Values[Waist]);
        tab.Close(applied: true, Guid.Empty);
        Assert.Single(game.Worn);
    }

    [Fact]
    public void A_refusal_is_told_and_the_players_figure_stays_on_the_sliders()
    {
        var game = new Game { Refuses = "too fast" };
        var tab = game.Open(Where.Server);
        game.Refuses = "";
        game.Answer();
        tab.Slide(Waist, -40);
        game.Refuses = "too fast";
        tab.Keep();
        game.Answer();
        Assert.Contains("too fast", game.Shown.Note);
        Assert.Equal(-40, game.Shown.Values[Waist]);
        Assert.True(game.Shown.Unsaved);
    }

    [Fact]
    public void An_answer_to_an_earlier_visit_changes_nothing()
    {
        var game = new Game { Character = Book.With(BodyShape.Normal, With((Waist, -40))) };
        var tab = game.Open(Where.OwnWorld);
        var late = game.TakeAnswer();
        tab.Close(applied: false, Guid.Empty);
        game.Character = BodyShape.Normal;
        tab.Open(Where.OwnWorld, new());
        game.Answer();
        late();
        Assert.Equal(0, game.Shown.Values[Waist]);
    }

    [Fact]
    public void Back_to_the_games_body_is_kept_in_ones_own_world()
    {
        // the draft carries the game's body too: a size that is named counts, also the normal one
        var game = new Game { Character = Book.With(BodyShape.Normal, With((Waist, -40))) };
        var tab = game.Open(Where.OwnWorld);
        game.Answer();
        tab.Pick(0);
        tab.Close(applied: true, Guid.Empty);
        Assert.True(game.Drafts[^1].Shape.IsNormal);
        Assert.Empty(game.Worn);
        Assert.True(Assert.Single(game.Marks).Figure);
    }

    [Fact]
    public void One_slider_goes_back_to_the_figure_picked_last()
    {
        var game = new Game();
        var tab = game.Open(Where.Creator);
        Assert.Equal(0, game.Shown.Figure);
        tab.Pick(3);
        tab.Slide(Waist, 90);
        tab.Slide(Hips, 90);
        tab.Back([Waist]);
        Assert.Equal((3, Book.Picks[3].Female[Waist], 90), (game.Shown.Figure, game.Shown.Values[Waist], game.Shown.Values[Hips]));
        game.Draft = game.Draft! with { Body = BodyType.Male };     // still the player's own numbers: they stay
        tab.Follow();
        Assert.Equal(90, game.Shown.Values[Hips]);
        tab.Back([.. Enumerable.Range(0, Book.Parts.Count)]);
        Assert.Equal(Book.Picks[3].Male, game.Shown.Values);
        Assert.Equal(Book.Picks[3].Male, Book.Values(game.Draft!.Shape));
        game.Draft = game.Draft with { Body = BodyType.Female };    // the whole figure again: it follows the sex
        tab.Follow();
        Assert.Equal(Book.Picks[3].Female, game.Shown.Values);
    }

    [Fact]
    public void At_the_barber_a_slider_goes_back_to_the_nearest_figure_until_one_is_picked()
    {
        var values = Book.Picks[4].Female.ToArray();
        values[Waist] += 10;
        var game = new Game { Character = Book.With(BodyShape.Normal, values) };
        var tab = game.Open(Where.Server);
        tab.Back([Waist]);                      // the character isn't read yet
        Assert.False(game.Shown.Unsaved);
        game.Answer();
        Assert.Equal(4, game.Shown.Figure);
        tab.Back([Hips]);                       // nothing differs there: nothing to keep
        Assert.False(game.Shown.Unsaved);
        tab.Back([Waist]);
        Assert.True(game.Shown.Unsaved);
        Assert.Equal(Book.Picks[4].Female, game.Shown.Values);

        tab.Pick(2);
        tab.Slide(Waist, 100);
        tab.Slide(Hips, 100);
        tab.Keep();
        game.Answer();
        Assert.Equal((2, false), (game.Shown.Figure, game.Shown.Unsaved));      // kept, and still the figure it came from
    }

    [Fact]
    public void Where_the_large_figure_shows_nothing_a_note_says_so_until_there_is_something_else_to_say()
    {
        var game = new Game { FigureShows = false };
        var tab = game.Open(Where.Server);
        Assert.Equal(Words.Of("note.loading"), game.Shown.Note);
        game.Answer();
        Assert.Equal(Words.Of("note.unseen"), game.Shown.Note);
        tab.Slide(Waist, 50);
        Assert.Equal(Words.Of("note.unseen"), game.Shown.Note);
        game = new Game();
        game.Open(Where.Creator);
        Assert.Empty(game.Shown.Note);
    }

    [Fact]
    public void A_question_that_never_left_is_asked_again_with_the_next_look_at_the_tab()
    {
        var game = new Game { Answers = false };
        var tab = game.Open(Where.Server);
        game.Answers = true;                    // the channel is there a moment later
        tab.Refresh();
        Assert.Equal(Words.Of("note.loading"), game.Shown.Note);
        tab.Refresh();                          // one question is enough
        game.Answer();
        Assert.True(game.Shown.Ready);
        Assert.Throws<InvalidOperationException>(game.Answer);
    }

    [Fact]
    public void A_server_without_the_mod_is_named()
    {
        var game = new Game { Answers = false };
        var tab = game.Open(Where.Server);
        Assert.Equal(Words.Of("note.noMod"), game.Shown.Note);
        tab.Slide(Waist, 50);
        tab.Close(applied: true, Guid.Empty);
        Assert.Empty(game.Worn);
    }

    [Fact]
    public void The_creator_drafts_and_remembers_the_body_only_when_it_was_switched()
    {
        var part = new LookItemRef(77);
        var game = new Game { NewBody = new NewBody(() => [(BodyPartSlot.Chest, part, SkinLight.On)]) };
        var who = Guid.NewGuid();
        var tab = game.Open(Where.Creator);
        Assert.Equal(part, game.Draft!.Part(BodyPartSlot.Chest));   // on for everybody, and one sees it
        tab.Close(applied: true, who);
        Assert.Empty(game.Remembered);

        tab.Open(Where.Creator, new());
        tab.Pick(1);
        tab.Switch(false, null);
        Assert.Null(game.Draft!.Part(BodyPartSlot.Chest));
        Assert.Equal(Book.Picks[1].Female, Book.Values(game.Draft.Shape));
        tab.Close(applied: true, who);
        Assert.Equal((who, new Choice(true, false, null)), Assert.Single(game.Remembered));
        Assert.Empty(game.Worn);
    }

    [Fact]
    public void The_creator_shows_our_face_with_the_games_first_face_and_remembers_it_only_when_it_was_switched()
    {
        var who = Guid.NewGuid();
        var game = new Game { NewFace = Faces.Ours, Draft = Faces.Hers };
        var tab = game.Open(Where.Creator);
        Assert.Equal(Faces.Her, game.Draft.Part(BodyPartSlot.Head));
        Assert.Equal((true, true), (game.Shown.NewFace, game.Shown.FaceFits));
        game.Draft = Faces.Other;                       // another face on the game's tab: nothing of ours, and the row says why
        tab.Follow();
        Assert.Equal(Faces.Other, game.Draft);
        Assert.False(game.Shown.FaceFits);
        game.Draft = Faces.His;
        tab.Follow();
        Assert.Equal(Faces.Him, game.Draft.Part(BodyPartSlot.Head));
        tab.Close(applied: true, who);
        Assert.Empty(game.Remembered);

        game.Draft = Faces.His;
        tab.Open(Where.Creator, new());
        tab.Switch(null, false);
        Assert.Equal(Faces.His, game.Draft);
        game.Draft = Faces.Hers;
        tab.Follow();
        Assert.Equal(Faces.Hers, game.Draft);
        tab.Close(applied: true, who);
        Assert.Equal((who, Choice.None with { NewFace = false }), Assert.Single(game.Remembered));

        game = new Game { NewFace = Faces.Ours, Draft = Faces.Hers, Defaults = new() { NewFaceForEverybody = false } };
        game.Open(Where.Creator);
        Assert.Equal(Faces.Hers, game.Draft);
        Assert.False(game.Shown.NewFace);
    }

    [Theory]
    [InlineData((int)Where.OwnWorld)]
    [InlineData((int)Where.Server)]
    public void The_face_switched_at_the_barber_is_sent_with_apply_or_keep_and_never_drafted(int where)
    {
        var game = new Game { NewFace = Faces.Ours, Draft = Faces.Hers, WearsNewFace = true };
        var tab = game.Open((Where)where);
        game.Answer();
        Assert.True(game.Shown.NewFace);
        tab.Switch(null, false);
        Assert.True(game.Shown.Unsaved);
        tab.Close(applied: false, Guid.Empty);
        Assert.Empty(game.Marks);

        tab.Open((Where)where, new());
        game.Answer();
        Assert.True(game.Shown.NewFace);
        tab.Switch(null, false);
        tab.Keep();
        game.Answer();
        Assert.Equal((false, false), (game.Shown.NewFace, game.Shown.Unsaved));
        tab.Switch(null, true);
        tab.Close(applied: true, Guid.Empty);
        Assert.Equal([Choice.None with { NewFace = false }, Choice.None with { NewFace = true }], game.Marks);
        Assert.Empty(game.Worn);
        Assert.Empty(game.Drafts);
    }

    [Theory]
    [InlineData((int)Where.OwnWorld)]
    [InlineData((int)Where.Server)]
    public void Detail_shows_on_the_barbers_large_figure_at_once_and_is_not_drafted(int where)
    {
        var chest = new LookItemRef(900);
        var game = new Game { NewFace = Faces.Ours, NewBody = new(() => [(BodyPartSlot.Chest, chest, SkinLight.On)]), Draft = Faces.Hers, WearsNewFace = true, WearsNewBody = true,
            KilnKeepsServerDrafts = true, OnTheCharacter = { [BodyPartSlot.Head] = Faces.Her, [BodyPartSlot.Chest] = chest } };
        var tab = game.Open((Where)where);
        game.Answer();
        tab.Follow();
        tab.TurnBuild(1);
        Assert.Equal(0, game.Previews);

        tab.Switch(false, false);                           // off: the game's own parts lie over ours
        Assert.Equal(Named("VC_Body_Chest_01"), game.Previewed!.Part(BodyPartSlot.Chest));
        Assert.Equal(Named("VC_Body_Head_Female_01_young_caucasian"), game.Previewed.Part(BodyPartSlot.Head));
        tab.Follow();
        Assert.Equal(1, game.Previews);

        game.Draft = game.Draft! with { Skin = Faces.His.Skin };            // another colour on the game's tab: the figure shows both
        tab.Follow();
        Assert.Equal((Faces.His.Skin, Named("VC_Body_Chest_01")), (game.Previewed.Skin, game.Previewed.Part(BodyPartSlot.Chest)));

        tab.Switch(true, null);
        Assert.Null(game.Previewed.Part(BodyPartSlot.Chest));
        tab.Switch(null, true);                             // as the character is: nothing to show
        Assert.Null(game.Previewed);

        tab.Switch(false, false);
        game.Draft = Faces.His;                             // there the draft carries them
        tab.Follow();
        Assert.Null(game.Previewed);
        Assert.All(game.Drafts, d => Assert.Empty(d.Parts));

        tab.Close(applied: false, Guid.Empty);
        game.Draft = Faces.Hers;
        game.OnTheCharacter.Clear();
        game.WearsNewBody = game.WearsNewFace = false;
        tab.Open((Where)where, new());
        game.Answer();
        tab.Switch(true, true);                             // on, for one that wears the game's
        Assert.Equal((Faces.Her, chest), (game.Previewed!.Part(BodyPartSlot.Head), game.Previewed.Part(BodyPartSlot.Chest)));
        Assert.Empty(game.Marks);
    }

    [Fact]
    public void The_large_figure_keeps_what_another_mod_gave_or_hid()
    {
        LookItemRef chest = new(900), feet = new(901);
        var game = new Game { NewFace = Faces.Ours, NewBody = new(() => [(BodyPartSlot.Chest, chest, SkinLight.On), (BodyPartSlot.Feet, feet, SkinLight.On)]),
            Draft = Faces.Hers, OnTheCharacter = { [BodyPartSlot.Head] = new(7), [BodyPartSlot.Chest] = LookItemRef.None } };
        var tab = game.Open(Where.OwnWorld);
        game.Answer();
        tab.Switch(true, true);
        Assert.Equal((BodyPartSlot.Feet, feet), (Assert.Single(game.Previewed!.Parts).Key, game.Previewed.Part(BodyPartSlot.Feet)));
        tab.Switch(false, false);
        Assert.Null(game.Previewed);
    }

    [Fact]
    public void The_game_has_a_part_of_its_own_for_every_face_and_slot()
    {
        BodyPartSlot[] slots = [BodyPartSlot.Head, BodyPartSlot.Neck, BodyPartSlot.Collar, BodyPartSlot.Chest, BodyPartSlot.Waist, BodyPartSlot.Crotch, BodyPartSlot.UpperArms,
            BodyPartSlot.LowerArms, BodyPartSlot.Hands, BodyPartSlot.UpperLegs, BodyPartSlot.LowerLegs, BodyPartSlot.Feet];
        foreach (var face in NewFace.Table)
            foreach (var slot in slots)
                Assert.Equal((slot, false), CharacterCatalog.FindPart(slot, NewFace.GamePart(CharacterLook.FromPreset(face.Face), slot)!) is { } part ? (part.Part, part.IsMod) : default);
        var old = NewFace.Table.Single(f => f.Head == "VC_Body_Head_Male_06_elder_asian").Face;
        Assert.Equal("VC_Body_Hands_Male_04_elder", NewFace.GamePart(CharacterLook.FromPreset(old), BodyPartSlot.Hands));
        Assert.Null(NewFace.GamePart(CharacterLook.FromPreset(new(1)), BodyPartSlot.Hands));
    }

    private static LookItemRef? Named(string name) => CharacterCatalog.FindPart(name)!.Id;

    // Picking a face takes every part off the figure on the screen: ours come back with the draft, and with them no figure.
    [Theory]
    [InlineData((int)Where.OwnWorld, false)]
    [InlineData((int)Where.Server, false)]
    [InlineData((int)Where.OwnWorld, true)]
    public void A_face_picked_at_the_barber_shows_ours_at_once(int where, bool beforeTheAnswer)
    {
        var chest = new LookItemRef(900);
        var game = new Game { NewFace = Faces.Ours, NewBody = new(() => [(BodyPartSlot.Chest, chest, SkinLight.On)]), Draft = Faces.Other, WearsNewFace = true, WearsNewBody = true,
            KilnKeepsServerDrafts = true };
        var tab = game.Open((Where)where);
        if (!beforeTheAnswer) game.Answer();
        tab.Follow();
        Assert.Empty(game.Drafts);
        game.Draft = Faces.His;
        tab.Follow();
        if (beforeTheAnswer) game.Answer();
        var shown = Assert.Single(game.Drafts);
        Assert.Equal((Faces.Him, chest), (shown.Part(BodyPartSlot.Head), shown.Part(BodyPartSlot.Chest)));
        Assert.Equal(Faces.His.Shape, shown.Shape);
        Assert.Equal((true, true, false), (game.Shown.NewFace, game.Shown.FaceFits, game.Shown.Unsaved));

        tab.Switch(null, false);                          // there the switch shows too
        Assert.Null(game.Draft.Part(BodyPartSlot.Head));
        tab.Switch(null, true);
        Assert.Equal(Faces.Him, game.Draft.Part(BodyPartSlot.Head));

        game.Draft = Faces.Hers;
        tab.Follow();
        Assert.Equal(Faces.Her, game.Draft.Part(BodyPartSlot.Head));
        game.Draft = Faces.Other with { Skin = Faces.His.Skin };        // the face the screen opened with: the figure wears the character's own parts again
        tab.Follow();
        Assert.Null(game.Draft.Part(BodyPartSlot.Chest));
    }

    [Theory]
    [InlineData((int)Where.OwnWorld, true)]
    [InlineData((int)Where.Server, true)]
    [InlineData((int)Where.Server, false)]
    public void Reopening_the_tab_while_loading_still_follows_a_picked_preset(int where, bool keeps)
    {
        var chest = new LookItemRef(900);
        var values = Book.Picks[1].Female.ToArray();
        values[Hips] += 5;
        var nearRefined = Book.With(BodyShape.Normal, values);
        var game = new Game
        {
            Character = nearRefined,
            NewFace = Faces.Ours,
            NewBody = new(() => [(BodyPartSlot.Chest, chest, SkinLight.On)]),
            Draft = Faces.Hers,
            WearsNewFace = true,
            WearsNewBody = true,
            KilnKeepsServerDrafts = keeps,
        };
        var tab = game.Open((Where)where);
        game.Draft = Faces.His;
        tab.Refresh();
        Assert.Empty(game.Drafts);

        game.Answer();
        Assert.Equal((BodyType.Male, 1, false), (game.Shown.Body, game.Shown.Figure, game.Shown.Unsaved));
        if (keeps)
        {
            var shown = Assert.Single(game.Drafts);
            Assert.Equal((Faces.Him, chest), (shown.Part(BodyPartSlot.Head), shown.Part(BodyPartSlot.Chest)));
            Assert.Equal(Faces.His.Shape, shown.Shape);
        }
        else Assert.Empty(game.Drafts);

        tab.Back([Waist]);
        Assert.Equal(Book.Picks[1].Male[Waist], game.Shown.Values[Waist]);
        Assert.True(game.Shown.Unsaved);
        if (keeps)
        {
            Assert.Equal(Book.Picks[1].Male[Waist], Book.Values(game.Draft!.Shape)[Waist]);
            Assert.Equal((Faces.Him, chest), (game.Draft.Part(BodyPartSlot.Head), game.Draft.Part(BodyPartSlot.Chest)));
        }

        // Switching preset and reopening the tab while Keep is waiting still follows after the reply.
        tab.Keep();
        game.Draft = keeps ? Faces.His09 : Faces.Hers;
        tab.Refresh();
        game.Answer();
        if (keeps)
            Assert.Equal((Faces.Him09, chest), (game.Draft!.Part(BodyPartSlot.Head), game.Draft.Part(BodyPartSlot.Chest)));
        else
        {
            tab.Back([Waist]);
            Assert.Equal(Book.Picks[1].Female[Waist], game.Shown.Values[Waist]);
        }

        // A second visit resets what was seen before, and turning a page during loading doesn't hide a new preset either.
        tab.Close(false, Guid.Empty);
        game.Drafts.Clear();
        game.Character = nearRefined;
        game.Draft = Faces.Hers;
        tab.Open((Where)where, new());
        game.Draft = Faces.His;
        tab.TurnBuild(1);
        game.Answer();
        if (keeps)
        {
            var shown = Assert.Single(game.Drafts);
            Assert.Equal((Faces.Him, chest), (shown.Part(BodyPartSlot.Head), shown.Part(BodyPartSlot.Chest)));
        }
        tab.Back([Waist]);
        Assert.Equal(Book.Picks[1].Male[Waist], game.Shown.Values[Waist]);
    }

    [Fact]
    public void A_face_picked_where_kiln_drops_the_draft_waits_for_the_server()
    {
        var game = new Game { NewFace = Faces.Ours, Draft = Faces.Other, WearsNewFace = true };
        var tab = game.Open(Where.Server);
        game.Answer();
        game.Draft = Faces.His;
        tab.Follow();
        Assert.Empty(game.Drafts);
    }

    [Fact]
    public void The_new_body_leaves_other_mods_parts_alone()
    {
        LookItemRef ours = new(77), theirs = new(78);
        var body = new NewBody(() => [(BodyPartSlot.Chest, ours, SkinLight.On), (BodyPartSlot.Feet, ours, SkinLight.On)]);
        var look = new CharacterLook().WithPart(BodyPartSlot.Chest, theirs);
        var on = body.Put(look, true);
        Assert.Equal((theirs, ours), (on.Part(BodyPartSlot.Chest), on.Part(BodyPartSlot.Feet)));
        Assert.Equal(look, body.Put(on, false));
    }

    // At the barber on the opening preset the draft has none of the character's held custom parts: dressing it would overwrite another mod's.
    [Theory]
    [InlineData((int)Where.OwnWorld)]
    [InlineData((int)Where.Server)]
    public void A_slider_edit_at_the_barber_leaves_parts_out_of_the_draft(int where)
    {
        LookItemRef ourChest = new(77), ourFeet = new(78), theirs = new(79);
        var body = new NewBody(() => [(BodyPartSlot.Chest, ourChest, SkinLight.On), (BodyPartSlot.Feet, ourFeet, SkinLight.On)]);
        Assert.True(body.IsOn(Faces.Hers.WithPart(BodyPartSlot.Chest, theirs).WithPart(BodyPartSlot.Feet, ourFeet)));
        var game = new Game { NewBody = body, NewFace = Faces.Ours, Draft = Faces.Hers, WearsNewBody = true, WearsNewFace = true,
            KilnKeepsServerDrafts = true };
        var tab = game.Open((Where)where);
        game.Answer();
        tab.Slide(Waist, -40);
        Assert.Equal(-40, Book.Values(game.Draft!.Shape)[Waist]);
        Assert.Empty(game.Draft.Parts);
        game.Draft = game.Draft with { Hair = new(99) };
        tab.Follow();
        Assert.Empty(game.Draft.Parts);
        tab.Close(applied: true, Guid.Empty);
        Assert.Empty(game.Draft.Parts);
        Assert.Equal(new Choice(true, null, null), Assert.Single(game.Marks));

        // Switches on the opening preset still go with Wear, and returning to it after another face stays undressed.
        game.Answer();                                  // the reply to Close's Wear
        game.Draft = Faces.Hers;
        tab.Open((Where)where, new());
        game.Answer();
        Assert.True(game.Shown.Ready);
        tab.Pick(1);
        Assert.Equal(Book.Picks[1].Female, Book.Values(game.Draft!.Shape));
        Assert.Empty(game.Draft.Parts);
        var drafts = game.Drafts.Count;
        tab.Switch(false, null);
        tab.Switch(null, false);
        tab.Switch(true, null);
        tab.Switch(null, true);
        Assert.Equal(drafts, game.Drafts.Count);
        Assert.Empty(game.Draft.Parts);
        game.Draft = Faces.His with { Shape = game.Draft.Shape };
        tab.Follow();
        Assert.Equal((ourChest, ourFeet, Faces.Him), (game.Draft.Part(BodyPartSlot.Chest), game.Draft.Part(BodyPartSlot.Feet), game.Draft.Part(BodyPartSlot.Head)));
        Assert.Equal(Book.Picks[1].Male, Book.Values(game.Draft.Shape));
        game.Draft = Faces.Hers with { Shape = game.Draft.Shape };
        tab.Follow();
        Assert.Equal(Book.Picks[1].Female, Book.Values(game.Draft.Shape));
        Assert.Empty(game.Draft.Parts);
    }

    [Fact]
    public void Creator_game_at_zero_is_remembered_only_on_finish()
    {
        var game = new Game();
        var tab = game.Open(Where.Creator);
        tab.Pick(0);
        tab.Close(false, Guid.NewGuid());
        Assert.Empty(game.Remembered);
        var character = Guid.NewGuid();
        tab.Open(Where.Creator, new());
        tab.Pick(0);
        tab.Close(true, character);
        Assert.Equal((character, new Choice(true, null, null)), Assert.Single(game.Remembered));
    }

    [Fact]
    public void Creator_preset_follows_a_sex_change_but_manual_sliders_stay()
    {
        var game = new Game();
        var tab = game.Open(Where.Creator);
        tab.Pick(1);
        game.Draft = game.Draft! with { Body = BodyType.Male };
        tab.Follow();
        Assert.Equal(Book.Picks[1].Male, game.Shown.Values);
        Assert.Equal(game.Shown.Values, Book.Values(game.Draft.Shape));
        tab.Slide(Waist, 50);
        game.Draft = new CharacterLook { Body = BodyType.Female };
        tab.Follow();
        Assert.Equal(BodyType.Female, game.Shown.Body);
        Assert.Equal(50, game.Shown.Values[Waist]);
        Assert.Equal(50, Book.Values(game.Draft.Shape)[Waist]);
        var writes = game.Drafts.Count;
        tab.Follow();
        Assert.Equal(writes, game.Drafts.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_preset_in_the_creator_gets_the_new_body_back_and_keeps_its_head(bool on)
    {
        LookItemRef body = new(77), head = new(78);
        var game = new Game { NewBody = new NewBody(() => [(BodyPartSlot.Chest, body, SkinLight.On)]) };
        var tab = game.Open(Where.Creator);
        if (!on) tab.Switch(false, null);
        // one of the game's presets: another sex, no parts; then a mod's, which brings a head
        game.Draft = new CharacterLook { Body = BodyType.Male, Preset = new(5) };
        tab.Follow();
        Assert.Equal(on ? body : null, game.Draft.Part(BodyPartSlot.Chest));
        game.Draft = new CharacterLook { Body = BodyType.Female, Preset = new(6) }.WithPart(BodyPartSlot.Head, head);
        tab.Follow();
        Assert.Equal((head, on ? body : (LookItemRef?)null), (game.Draft.Part(BodyPartSlot.Head)!.Value, game.Draft.Part(BodyPartSlot.Chest)));
    }

    [Theory]
    [InlineData((int)Where.OwnWorld)]
    [InlineData((int)Where.Server)]
    public void A_figure_picked_at_the_barber_follows_another_sex_and_sliders_stay(int where)
    {
        var game = new Game();
        var tab = game.Open((Where)where);
        game.Answer();
        tab.Pick(1);
        game.Draft = game.Draft! with { Body = BodyType.Male };
        tab.Follow();
        Assert.Equal(Book.Picks[1].Male, game.Shown.Values);
        tab.Slide(Waist, 50);
        game.Draft = game.Draft! with { Body = BodyType.Female };
        tab.Follow();
        Assert.Equal(50, game.Shown.Values[Waist]);
        tab.Close(true, Guid.Empty);
        if ((Where)where == Where.Server) Assert.Equal(50, Assert.Single(game.Worn).Values[Waist]);
        else Assert.Equal(50, Book.Values(game.Draft!.Shape)[Waist]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Keep_in_a_hosted_world_writes_once_and_leaves_the_same_shape_in_the_draft(bool apply)
    {
        var game = new Game();
        var tab = game.Open(Where.OwnWorld);
        game.Answer();
        tab.Slide(Waist, 40);
        tab.Keep();
        Assert.Equal(40, Book.Values(game.Draft!.Shape)[Waist]);
        game.Answer();
        tab.Close(apply, Guid.Empty);
        Assert.Equal(40, Book.Values(game.Character)[Waist]);
        Assert.Single(game.Worn);
        Assert.Single(game.Marks);
    }

    [Fact]
    public void Apply_records_the_choice_without_resending_a_kept_draft_and_preserves_another_tabs_edits()
    {
        var game = new Game { Character = new() { Height = 1.1f, Camera = 0.88f, Step = 1.04f, Labels = 1.02f,
            Proportions = new() { Bones = new Dictionary<string, BoneSize> { ["j50"] = new(1, 1.1f) } } } };
        var tab = game.Open(Where.OwnWorld);
        game.Answer();
        game.Draft = game.Draft! with { Shape = new() { Colliders = 0.8f,
            Proportions = new() { Bones = new Dictionary<string, BoneSize> { ["j51"] = new(1.2f, 1) } } } };
        tab.Slide(Waist, 15);
        var draft = game.Draft.Shape;
        Assert.Equal((1.1f, 0.88f, 1.04f, 1.02f, 0.8f), (draft.Height, draft.Camera, draft.Step, draft.Labels, draft.Colliders));
        Assert.Equal(1.1f, draft.Proportions!.Bones["j50"].Thickness);
        Assert.Equal(1.2f, draft.Proportions.Bones["j51"].Length);
        tab.Close(true, Guid.Empty);
        Assert.Empty(game.Worn);
        Assert.True(Assert.Single(game.Marks).Figure);
    }

    [Fact]
    public void A_joined_game_that_keeps_the_whole_draft_also_keeps_a_reset_without_a_second_write()
    {
        var game = new Game { Character = Book.With(BodyShape.Normal, With((Waist, 25))), KilnKeepsServerDrafts = true };
        game.Draft = new() { Shape = game.Character };
        var tab = game.Open(Where.Server);
        game.Answer();
        tab.Pick(0);
        tab.Close(true, Guid.Empty);
        Assert.True(game.Draft!.Shape.IsNormal);
        Assert.True(Assert.Single(game.Marks).Figure);
        Assert.Empty(game.Worn);
    }

    [Fact]
    public void Editing_waist_at_a_remote_barber_that_keeps_drafts_leaves_an_untouched_calf_alone()
    {
        var calf = new BoneSize(1, 1.13f);
        var character = new BodyShape { Height = 1.2f, Proportions = new() { Bones = new Dictionary<string, BoneSize> { ["j3"] = calf, ["j50"] = new(1, 2) } } };
        var game = new Game { Character = character, KilnKeepsServerDrafts = true, Draft = new() { Shape = character } };
        var tab = game.Open(Where.Server);
        game.Answer();
        tab.Slide(Waist, -40);
        tab.Close(true, Guid.Empty);
        var draft = game.Draft!.Shape;
        Assert.Equal(calf, draft.Proportions!.Bones["j3"]);
        Assert.False(draft.Proportions.Bones.ContainsKey("j7"));
        Assert.Equal(-40, Book.Values(draft)[Waist]);
        Assert.Empty(game.Worn);

        // Keep and a second edit in the same visit must still preserve the custom shape and leave j7 absent.
        game = new Game { Character = character, KilnKeepsServerDrafts = true, Draft = new() { Shape = character } };
        tab = game.Open(Where.Server);
        game.Answer();
        tab.Slide(Waist, -40);
        tab.Keep();
        game.Answer();
        tab.Slide(Hips, 20);
        draft = game.Draft!.Shape;
        Assert.Equal(1.2f, draft.Height);
        Assert.Equal(new BoneSize(1, 2), draft.Proportions!.Bones["j50"]);
        Assert.Equal(calf, draft.Proportions.Bones["j3"]);
        Assert.False(draft.Proportions.Bones.ContainsKey("j7"));
        Assert.Equal((-40, 20), (Book.Values(draft)[Waist], Book.Values(draft)[Hips]));
        tab.Close(true, Guid.Empty);
        Assert.Single(game.Worn);
    }

    [Fact]
    public void A_creator_that_gets_its_id_at_finish_keeps_original_and_switch_choices_for_that_character_only()
    {
        var chest = new LookItemRef(77);
        var player = new EntityId(1);
        var settings = new ServerSettings();
        var world = new JoinedWorld();
        var server = new ServerPart(Book, new NewBody(() => [(BodyPartSlot.Chest, chest, SkinLight.On)]), Faces.None, () => settings, world);
        using var kiln = new KilnHarness();
        var mod = kiln.Load<RefinedBodiesMod>();
        kiln.Step();
        using var editor = new LiveEditorGame(Book, mod.Context, server, null!);
        var session = new EditorSession(Book, editor);

        void Finish(CharacterEditorMode mode, bool applied, Guid id)
        {
            if (!editor.Matches(mode, id)) return;
            session.Close(applied && editor.SameWorld, id);
            editor.Closed();
        }

        bool Join(Guid id)
        {
            world.Key = new(1, id);
            world.Current = new();
            var taken = editor.TransferLocal(player, id);
            if (!taken) server.Welcome(player, true);
            return taken;
        }

        // Opened without an id, finished with the assigned id: both picks stay on first join.
        var assigned = Guid.NewGuid();
        editor.Begin(CharacterEditorMode.Creation, Guid.Empty);
        session.Open(Where.Creator, settings);
        session.Pick(0);
        session.Switch(false, null);
        Finish(CharacterEditorMode.Creation, true, assigned);
        Assert.False(editor.Matches(CharacterEditorMode.Creation, Guid.NewGuid()));
        Assert.False(editor.Matches(CharacterEditorMode.None, Guid.Empty));
        Assert.True(Join(assigned));
        Assert.True(world.Current!.Shape.IsNormal);
        Assert.Null(world.Current.Part(BodyPartSlot.Chest));
        server.Welcome(player, true);
        Assert.True(world.Current.Shape.IsNormal);
        Assert.Null(world.Current.Part(BodyPartSlot.Chest));

        // Cancelled creations never keep a choice and still close the visit.
        var cancelled = Guid.NewGuid();
        foreach (var cancelId in new[] { cancelled, Guid.Empty })
        {
            editor.Begin(CharacterEditorMode.Creation, Guid.Empty);
            session.Open(Where.Creator, settings);
            session.Pick(0);
            session.Switch(false, null);
            Finish(CharacterEditorMode.Creation, false, cancelId);
            Assert.False(editor.Matches(CharacterEditorMode.Creation, Guid.NewGuid()));
        }
        Assert.False(Join(cancelled));
        Assert.Equal(Book.Picks[1].Female, Book.Values(world.Current!.Shape));
        Assert.Equal(chest, world.Current.Part(BodyPartSlot.Chest));

        // A known creator never hands its choices to another character or an empty finish.
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        editor.Begin(CharacterEditorMode.Creation, first);
        session.Open(Where.Creator, settings);
        session.Pick(0);
        session.Switch(false, null);
        Finish(CharacterEditorMode.Creation, true, second);
        Finish(CharacterEditorMode.Creation, true, Guid.Empty);
        Assert.False(Join(second));
        Finish(CharacterEditorMode.Creation, true, first);
        Assert.True(Join(first));
        Assert.True(world.Current!.Shape.IsNormal);
        Assert.Null(world.Current.Part(BodyPartSlot.Chest));

        // Barber still matches only barber with no character id.
        editor.Begin(CharacterEditorMode.Barber, Guid.Empty);
        Assert.True(editor.Matches(CharacterEditorMode.Barber, Guid.Empty));
        Assert.False(editor.Matches(CharacterEditorMode.Barber, Guid.NewGuid()));
        Assert.False(editor.Matches(CharacterEditorMode.Creation, Guid.Empty));
        editor.Closed();
    }

    [Theory]
    [InlineData((int)Where.OwnWorld)]
    [InlineData((int)Where.Server)]
    public void Barber_reset_discards_unsaved_figure_and_switches_and_apply_saves_nothing(int where)
    {
        var opened = Faces.Hers;
        var game = new Game { NewFace = Faces.Ours, Draft = opened, WearsNewFace = true, KilnKeepsServerDrafts = true };
        var tab = game.Open((Where)where);
        game.Answer();
        tab.Slide(Waist, 40);
        tab.Switch(null, false);
        game.Draft = game.Draft! with { Hair = new(55) };
        tab.Follow();
        Assert.Equal((40, false, true), (game.Shown.Values[Waist], game.Shown.NewFace, game.Shown.Unsaved));

        // Kiln clears the staged draft, and the look is the opening one with the character's shape.
        game.Reset(tab, opened with { Shape = game.Character });
        tab.Refresh();
        tab.Refresh();
        Assert.Equal((0, true, false), (game.Shown.Values[Waist], game.Shown.NewFace, game.Shown.Unsaved));
        tab.Keep();
        Assert.Empty(game.Worn);
        Assert.Empty(game.Marks);

        game.Draft = opened with { Hair = new(66), Shape = game.Character };
        tab.Follow();
        tab.Close(applied: true, Guid.Empty);
        Assert.Empty(game.Worn);
        Assert.Empty(game.Marks);
        Assert.True(game.WearsNewFace);
    }

    // Kiln puts the draft back at once, but its event may come some pictures later.
    [Theory]
    [InlineData((int)Where.OwnWorld)]
    [InlineData((int)Where.Server)]
    public void Barber_reset_whose_event_comes_late_leaves_no_picked_figure_in_the_draft(int where)
    {
        var opened = Faces.Hers;
        var game = new Game { Draft = opened, KilnKeepsServerDrafts = true };
        var tab = game.Open((Where)where);
        game.Answer();
        tab.Pick(2);
        game.Draft = game.Draft! with { Preset = Faces.His.Preset };
        tab.Follow();

        game.Draft = opened;
        tab.Follow();
        tab.Reset(opened);
        tab.Follow();
        Assert.Equal(opened, game.Draft);
        Assert.False(game.Shown.Unsaved);

        tab.Close(applied: true, Guid.Empty);
        Assert.Empty(game.Worn);
        Assert.Empty(game.Marks);
    }

    // The draft doesn't change with "Detail" on the opening face, so nothing but the event tells of a Reset there.
    [Theory]
    [InlineData((int)Where.OwnWorld, true)]
    [InlineData((int)Where.Server, true)]
    [InlineData((int)Where.Server, false)]
    public void Barber_reset_takes_back_a_change_of_Detail_alone(int where, bool keeps)
    {
        var game = new Game { NewFace = Faces.Ours, Draft = Faces.Hers, WearsNewFace = true, KilnKeepsServerDrafts = keeps, OnTheCharacter = { [BodyPartSlot.Head] = Faces.Her } };
        var tab = game.Open((Where)where);
        game.Reset(tab, Faces.Hers);                        // before the character is known: nothing to take back
        game.Answer();
        tab.Switch(null, false);
        Assert.Equal((false, true), (game.Shown.NewFace, game.Shown.Unsaved));
        Assert.NotNull(game.Previewed);

        game.Reset(tab, Faces.Hers);
        Assert.Equal((true, false), (game.Shown.NewFace, game.Shown.Unsaved));
        Assert.Null(game.Previewed);
        tab.Close(applied: true, Guid.Empty);
        Assert.Empty(game.Marks);
        Assert.Empty(game.Drafts);
    }

    [Theory]
    [InlineData((int)Where.OwnWorld)]
    [InlineData((int)Where.Server)]
    public void Barber_reset_keeps_an_earlier_keep_and_discards_only_edits_after_it(int where)
    {
        var opened = Faces.Hers;
        var game = new Game { NewFace = Faces.Ours, Draft = opened, WearsNewFace = true, KilnKeepsServerDrafts = true };
        var tab = game.Open((Where)where);
        game.Answer();
        tab.Pick(2);
        tab.Slide(Waist, -30);
        tab.Switch(null, false);
        tab.Keep();
        game.Answer();
        Assert.Equal((-30, false, false, 2), (game.Shown.Values[Waist], game.Shown.NewFace, game.Shown.Unsaved, game.Shown.Figure));

        tab.Pick(3);
        tab.Slide(Waist, 50);
        tab.Switch(null, true);
        game.Draft = game.Draft! with { Hair = new(55) };
        tab.Follow();
        game.Reset(tab, opened with { Shape = game.Character });
        tab.Refresh();
        Assert.Equal((-30, false, false, 2), (game.Shown.Values[Waist], game.Shown.NewFace, game.Shown.Unsaved, game.Shown.Figure));

        game.Draft = opened with { Hair = new(66), Shape = game.Character };
        tab.Follow();
        tab.Close(applied: true, Guid.Empty);
        Assert.Single(game.Worn);
        Assert.Single(game.Marks);
        Assert.Equal(-30, Book.Values(game.Character)[Waist]);
        Assert.False(game.WearsNewFace);
    }

    [Fact]
    public void Barber_reset_on_a_shaped_character_restores_saved_shape_while_another_tabs_shape_stays()
    {
        var saved = Book.With(BodyShape.Normal, With((Waist, -40)));
        var opened = Faces.Hers;
        var game = new Game { Character = saved, NewFace = Faces.Ours, Draft = opened with { Shape = saved }, WearsNewFace = true };
        var tab = game.Open(Where.OwnWorld);
        game.Answer();

        // Another tab's shape edit on top of our draft is not a Reset.
        tab.Slide(Waist, 30);
        tab.Switch(null, false);
        game.Draft = game.Draft! with { Shape = game.Draft.Shape with { Height = 1.2f } };
        tab.Follow();
        Assert.Equal((30, false, true), (game.Shown.Values[Waist], game.Shown.NewFace, game.Shown.Unsaved));

        // Reset restores the character's shape and discards the other tab's height too.
        game.Reset(tab, opened with { Shape = game.Character });
        Assert.Equal((-40, true, false, 1f), (game.Shown.Values[Waist], game.Shown.NewFace, game.Shown.Unsaved, game.Shown.Shape.Height));

        // Picking Game (Normal) on a shaped character and then pressing Reset restores the saved shape.
        tab.Pick(0);
        tab.Switch(null, false);
        game.Draft = game.Draft! with { Hair = new(55) };
        tab.Follow();
        game.Reset(tab, opened with { Shape = game.Character });
        Assert.Equal((-40, true, false), (game.Shown.Values[Waist], game.Shown.NewFace, game.Shown.Unsaved));
        tab.Close(applied: true, Guid.Empty);
        Assert.Empty(game.Marks);
    }

    [Theory]
    [InlineData((int)Where.OwnWorld)]
    [InlineData((int)Where.Server)]
    public void Barber_reset_after_picking_another_face_discards_unsaved_edits(int where)
    {
        var chest = new LookItemRef(77);
        var opened = Faces.His;
        var game = new Game
        {
            NewBody = new(() => [(BodyPartSlot.Chest, chest, SkinLight.On)]),
            NewFace = Faces.Ours,
            Draft = opened,
            WearsNewBody = true,
            WearsNewFace = true,
            KilnKeepsServerDrafts = true,
        };
        var tab = game.Open((Where)where);
        game.Answer();

        game.Draft = Faces.His09;
        tab.Follow();
        tab.Slide(Waist, 40);
        tab.Switch(null, false);
        Assert.Equal((40, false, true), (game.Shown.Values[Waist], game.Shown.NewFace, game.Shown.Unsaved));
        Assert.Equal(40, Book.Values(game.Draft!.Shape)[Waist]);

        var drafts = game.Drafts.Count;
        game.Reset(tab, opened with { Shape = game.Character });
        tab.Refresh();
        Assert.Equal(drafts, game.Drafts.Count);
        Assert.True(game.Draft.Shape.IsNormal);
        Assert.Empty(game.Draft.Parts);
        Assert.Equal((0, true, false), (game.Shown.Values[Waist], game.Shown.NewFace, game.Shown.Unsaved));

        game.Draft = opened with { Hair = new(66), Shape = game.Character };
        tab.Follow();
        tab.Close(applied: true, Guid.Empty);
        Assert.True(game.Draft.Shape.IsNormal);
        Assert.Empty(game.Worn);
        Assert.Empty(game.Marks);
        Assert.True(game.WearsNewFace);
    }

    [Fact]
    public void Barber_reset_after_another_sex_restores_body_while_manual_return_keeps_edits()
    {
        var values = Book.Picks[1].Male.ToArray();
        values[Waist] += 10;
        var saved = Book.With(BodyShape.Normal, values);
        var opened = Faces.His;
        var game = new Game { Character = saved, NewFace = Faces.Ours, Draft = opened with { Shape = saved }, WearsNewFace = true };
        var tab = game.Open(Where.OwnWorld);
        game.Answer();

        game.Draft = Faces.Hers with { Shape = saved };
        tab.Follow();
        tab.Pick(2);
        tab.Switch(null, false);

        var drafts = game.Drafts.Count;
        game.Reset(tab, opened with { Shape = saved });
        Assert.Equal(drafts, game.Drafts.Count);
        Assert.Equal((BodyType.Male, saved, true, false), (game.Shown.Body, game.Draft.Shape, game.Shown.NewFace, game.Shown.Unsaved));
        Assert.Equal(values, game.Shown.Values);
        tab.Back([Waist]);
        Assert.Equal(Book.Picks[1].Male[Waist], game.Shown.Values[Waist]);

        // Manually picking the opening face keeps Kiln's staged shape, so edits stay until Reset drops it.
        game = new Game { NewFace = Faces.Ours, Draft = opened, WearsNewFace = true };
        tab = game.Open(Where.OwnWorld);
        game.Answer();
        game.Draft = Faces.His09;
        tab.Follow();
        tab.Slide(Waist, 40);
        tab.Switch(null, false);

        game.Draft = opened with { Shape = game.Draft!.Shape };
        tab.Follow();
        Assert.Equal((40, false, true), (game.Shown.Values[Waist], game.Shown.NewFace, game.Shown.Unsaved));
        Assert.Equal(40, Book.Values(game.Draft.Shape)[Waist]);
        Assert.Empty(game.Draft.Parts);

        drafts = game.Drafts.Count;
        game.Reset(tab, opened);
        Assert.Equal(drafts, game.Drafts.Count);
        Assert.Equal((0, true, false), (game.Shown.Values[Waist], game.Shown.NewFace, game.Shown.Unsaved));
    }

    [Fact]
    public void Slow_replies_still_complete_join_welcome_and_barber_reads()
    {
        var dir = Path.Combine(Path.GetTempPath(), "rb-slow-" + Guid.NewGuid().ToString("N"));
        try
        {
            var chest = new LookItemRef(77);
            var player = new EntityId(1);
            var settings = new ServerSettings();
            var world = new JoinedWorld { Key = new(1, Guid.NewGuid()), Current = new() };
            var server = new ServerPart(Book, new NewBody(() => [(BodyPartSlot.Chest, chest, SkinLight.On)]), Faces.None, () => settings, world);
            var link = new SlowClient(server, player, latencyMs: 1200) { IsRemote = true, World = 1, LocalPlayer = player, ReachesServer = true };
            using var editor = new LiveEditorGame(Book, server, link, dir);

            // New player with no creator choice: replies take 1.2 s while ticks run every 100 ms.
            link.Run(editor, 5000);
            Assert.Equal(Book.Picks[1].Female, Book.Values(world.Current!.Shape));
            Assert.Equal(chest, world.Current.Part(BodyPartSlot.Chest));

            // Opening the barber after joining with the same 1.2 s latency receives the reply once.
            world.Current = world.Current with { Shape = Book.With(BodyShape.Normal, With((Waist, -35))) };
            var got = new List<Known>();
            editor.Begin(CharacterEditorMode.Barber, Guid.Empty);
            Assert.True(editor.Ask(Where.Server, got.Add));
            link.Run(editor, 3000);
            var known = Assert.Single(got);
            Assert.Equal(-35, known.Values[Waist]);
            Assert.True(known.NewBody);
            editor.Closed();

            // A remembered creator choice also completes under slow replies and is cleared once taken.
            var chosenId = Guid.NewGuid();
            editor.Remember(chosenId, new Choice(true, false, null));
            world.Key = new(1, chosenId);
            world.Current = new();
            link.World = 2;
            link.Run(editor, 5000);
            Assert.True(world.Current!.Shape.IsNormal);
            Assert.Null(world.Current.Part(BodyPartSlot.Chest));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Replies_from_another_visit_player_world_or_earlier_write_never_complete_a_read()
    {
        var dir = Path.Combine(Path.GetTempPath(), "rb-stale-" + Guid.NewGuid().ToString("N"));
        try
        {
            var player = new EntityId(1);
            var settings = new ServerSettings();
            var world = new JoinedWorld { Key = new(1, Guid.NewGuid()), Current = new() };
            var server = new ServerPart(Book, new NewBody(() => []), Faces.None, () => settings, world);
            var link = new SlowClient(server, player, latencyMs: 1200) { IsRemote = true, World = 1, LocalPlayer = player, ReachesServer = true };
            using var editor = new LiveEditorGame(Book, server, link, dir);

            link.Run(editor, 5000);

            // Different visit: Visit 1 closes before its reply arrives; Visit 2 ignores Visit 1's reply and takes its own.
            world.Current = new() { Shape = Book.With(BodyShape.Normal, With((Waist, -40))) };
            var visit1 = new List<Known>();
            editor.Begin(CharacterEditorMode.Barber, Guid.Empty);
            Assert.True(editor.Ask(Where.Server, visit1.Add));
            var staleVisit = link.TakeLast();
            editor.Closed();

            world.Current = new() { Shape = Book.With(BodyShape.Normal, With((Waist, 25))) };
            var visit2 = new List<Known>();
            editor.Begin(CharacterEditorMode.Barber, Guid.Empty);
            Assert.True(editor.Ask(Where.Server, visit2.Add));
            editor.OnHas(staleVisit);
            Assert.Empty(visit1);
            Assert.Empty(visit2);
            link.Run(editor, 2500);
            Assert.Equal(25, Assert.Single(visit2).Values[Waist]);

            // Earlier write: Close(applied) sends Wear, then a new visit starts Ask before Wear's reply arrives.
            Assert.True(editor.Wear(Where.Server, With((Waist, -20)), null, null, new Choice(true, null, null), _ => { }));
            var staleWrite = link.TakeLast();
            editor.Closed();
            world.Current = new() { Shape = Book.With(BodyShape.Normal, With((Waist, 15))) };
            var afterWrite = new List<Known>();
            editor.Begin(CharacterEditorMode.Barber, Guid.Empty);
            Assert.True(editor.Ask(Where.Server, afterWrite.Add));
            editor.OnHas(staleWrite);
            Assert.Empty(afterWrite);
            link.Run(editor, 2500);
            Assert.Equal(15, Assert.Single(afterWrite).Values[Waist]);

            // Timed-out Keep write: late reply after the 5 s timeout never completes a later read.
            var keepReplies = new List<Known>();
            Assert.True(editor.Wear(Where.Server, With((Waist, -10)), null, null, new Choice(true, null, null), keepReplies.Add));
            var timedOutWrite = link.TakeLast();
            link.Now += 5000;
            editor.Step();
            Assert.NotEmpty(Assert.Single(keepReplies).Refused);
            editor.OnHas(timedOutWrite);
            Assert.Single(keepReplies);
            var afterTimeout = new List<Known>();
            Assert.True(editor.Ask(Where.Server, afterTimeout.Add));
            editor.OnHas(timedOutWrite);
            Assert.Empty(afterTimeout);
            link.Run(editor, 2500);
            Assert.Single(afterTimeout);

            // Different character id is ignored without dropping the real reply; different local player drops the reply.
            var wrongChar = new List<Known>();
            Assert.True(editor.Ask(Where.Server, wrongChar.Add));
            var reply = link.TakeLast();
            editor.OnHas(reply with { Character = Guid.NewGuid() });
            Assert.Empty(wrongChar);
            editor.OnHas(reply);
            Assert.Single(wrongChar);

            var wrongPlayer = new List<Known>();
            Assert.True(editor.Ask(Where.Server, wrongPlayer.Add));
            reply = link.TakeLast();
            link.LocalPlayer = new EntityId(2);
            editor.OnHas(reply);
            Assert.Empty(wrongPlayer);
            editor.Closed();

            // Different world: World 1's reply is dropped both before and after World 2's tick, even before the channel is ready.
            link.LocalPlayer = player;
            var world1Reply = new List<Known>();
            editor.Begin(CharacterEditorMode.Barber, Guid.Empty);
            Assert.True(editor.Ask(Where.Server, world1Reply.Add));
            var fromWorld1 = link.TakeLast();
            link.World = 2;
            link.ReachesServer = false;
            editor.OnHas(fromWorld1);
            Assert.Empty(world1Reply);
            editor.Step();
            editor.OnHas(fromWorld1);
            Assert.Empty(world1Reply);

            var world2Char = Guid.NewGuid();
            world.Key = new(1, world2Char);
            world.Current = new();
            link.ReachesServer = true;
            link.Run(editor, 5000);
            Assert.Equal(Book.Picks[1].Female, Book.Values(world.Current!.Shape));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void A_new_barber_preset_on_a_host_previews_the_saved_skin_light()
    {
        LookItemRef chest = new(70), feet = new(71);
        static LookItemRef At(LookItemRef part, SkinLight light) => new(part.Value + 100 * (uint)light);
        var lights = Enum.GetValues<SkinLight>();
        var body = new NewBody(() => [.. from l in lights from p in new[] { (Slot: BodyPartSlot.Chest, Part: chest), (Slot: BodyPartSlot.Feet, Part: feet) } select (p.Slot, At(p.Part, l), l)]);
        var face = new NewFace(() => [.. from l in lights from f in new[]
        {
            (Faces.Hers.Preset, BodyType.Female, Faces.Her),
            (Faces.His.Preset, BodyType.Male, Faces.Him),
            (Faces.His09.Preset, BodyType.Male, Faces.Him09),
        } select (f.Preset, f.Item2, At(f.Item3, l), l)]);

        var dir = Path.Combine(Path.GetTempPath(), "rb-light-" + Guid.NewGuid().ToString("N"));
        try
        {
            var player = new EntityId(1);
            var settings = new ServerSettings();
            var world = new JoinedWorld { Key = new(1, Guid.NewGuid()), Current = Faces.His };
            var server = new ServerPart(Book, body, face, () => settings, world);
            var client = new HostClient(player);
            using var live = new LiveEditorGame(Book, server, client, dir);
            var rig = new HostRig(live, body, face);

            server.Welcome(player, true);
            Assert.Equal((At(chest, SkinLight.On), At(Faces.Him, SkinLight.On)),
                (world.Current!.Part(BodyPartSlot.Chest), world.Current.Part(BodyPartSlot.Head)));

            foreach (var (word, light) in new[] { ("strong", SkinLight.Strong), ("off", SkinLight.Off), ("on", SkinLight.On) })
            {
                var (values, choice) = FigureCommand.Read(Book, BodyType.Male, server.Read(player)!.Values, "skinlight", word);
                Assert.True(server.Put(player, values, choice));
                Assert.Equal((At(chest, light), At(Faces.Him, light)),
                    (world.Current!.Part(BodyPartSlot.Chest), world.Current.Part(BodyPartSlot.Head)));

                // Open the barber on the host and pick a different game face of the same sex.
                rig.Draft = Faces.His;
                live.Begin(CharacterEditorMode.Barber, Guid.Empty);
                var tab = new EditorSession(Book, rig);
                tab.Open(Where.OwnWorld, settings);
                client.Drain();
                Assert.True(rig.Shown.Ready);

                rig.Draft = Faces.His09;
                tab.Follow();
                Assert.Equal((At(chest, light), At(feet, light), At(Faces.Him09, light)),
                    (rig.Draft!.Part(BodyPartSlot.Chest), rig.Draft.Part(BodyPartSlot.Feet), rig.Draft.Part(BodyPartSlot.Head)));

                // Toggling detail on that preset and switching sex keep the saved light.
                tab.Switch(null, false);
                Assert.Equal((At(chest, light), (LookItemRef?)null), (rig.Draft.Part(BodyPartSlot.Chest), rig.Draft.Part(BodyPartSlot.Head)));
                tab.Switch(null, true);
                Assert.Equal((At(chest, light), At(Faces.Him09, light)), (rig.Draft.Part(BodyPartSlot.Chest), rig.Draft.Part(BodyPartSlot.Head)));

                rig.Draft = Faces.Hers;
                tab.Follow();
                Assert.Equal((At(chest, light), At(Faces.Her, light)), (rig.Draft.Part(BodyPartSlot.Chest), rig.Draft.Part(BodyPartSlot.Head)));

                // Resetting the barber keeps the saved light for the next picked preset.
                rig.Draft = Faces.His with { Shape = world.Current.Shape };
                tab.Reset(rig.Draft);
                rig.Draft = Faces.His09;
                tab.Follow();
                Assert.Equal((At(chest, light), At(Faces.Him09, light)), (rig.Draft.Part(BodyPartSlot.Chest), rig.Draft.Part(BodyPartSlot.Head)));

                tab.Close(applied: false, Guid.Empty);
                live.Closed();
            }

            // Picking a new preset before the host read finishes still dresses it with the saved light once read.
            Assert.True(server.Put(player, null, Choice.None with { Light = SkinLight.Strong }));
            rig.Draft = Faces.His;
            live.Begin(CharacterEditorMode.Barber, Guid.Empty);
            var earlyTab = new EditorSession(Book, rig);
            earlyTab.Open(Where.OwnWorld, settings);
            rig.Draft = Faces.His09;
            earlyTab.Follow();
            client.Drain();
            Assert.Equal((At(chest, SkinLight.Strong), At(Faces.Him09, SkinLight.Strong)),
                (rig.Draft!.Part(BodyPartSlot.Chest), rig.Draft.Part(BodyPartSlot.Head)));
            earlyTab.Close(applied: false, Guid.Empty);
            live.Closed();

            // Even when both detailed models are off, switching them on for a new preset previews the saved light.
            Assert.True(server.Put(player, null, new Choice(false, false, false, SkinLight.Strong)));
            Assert.Empty(world.Current!.Parts);
            rig.Draft = Faces.His;
            live.Begin(CharacterEditorMode.Barber, Guid.Empty);
            var offTab = new EditorSession(Book, rig);
            offTab.Open(Where.OwnWorld, settings);
            client.Drain();
            rig.Draft = Faces.His09;
            offTab.Follow();
            Assert.Empty(rig.Draft!.Parts);
            offTab.Switch(true, true);
            Assert.Equal((At(chest, SkinLight.Strong), At(Faces.Him09, SkinLight.Strong)),
                (rig.Draft.Part(BodyPartSlot.Chest), rig.Draft.Part(BodyPartSlot.Head)));
            offTab.Close(applied: false, Guid.Empty);
            live.Closed();

            // Creator resets to the ordinary light instead of leaking a prior barber visit's light.
            rig.Draft = Faces.Hers;
            offTab.Open(Where.Creator, settings);
            Assert.Equal((At(chest, SkinLight.On), At(Faces.Her, SkinLight.On)),
                (rig.Draft.Part(BodyPartSlot.Chest), rig.Draft.Part(BodyPartSlot.Head)));
            offTab.Close(applied: false, Guid.Empty);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    private sealed class HostClient(EntityId player) : IClientLink
    {
        private readonly Queue<Action> _posted = [];
        public bool IsRemote => false;
        public bool IsHosting => true;
        public bool InGame => true;
        public uint World => 1;
        public EntityId LocalPlayer => player;
        public bool ReachesServer => false;
        public long Now => 10_000;
        public bool Send(Ask ask) => false;
        public bool Send(Wear wear) => false;
        public void Post(Action work) => _posted.Enqueue(work);
        public void Drain() { while (_posted.Count > 0) _posted.Dequeue()(); }
        public void Warn(string message) { }
        public void Error(Exception error, string message) => throw new InvalidOperationException(message, error);
    }

    private sealed class HostRig(LiveEditorGame live, NewBody newBody, NewFace newFace) : IEditorGame
    {
        public TabState Shown { get; private set; } = null!;
        public CharacterLook? Draft { get; set; }
        public bool SetDraft(CharacterLook look) { Draft = look; return true; }
        public bool KilnKeepsDraft(Where where) => where != Where.Closed;
        public bool Ask(Where where, Action<Known> answer) => live.Ask(where, answer);
        public bool Wear(Where where, int[]? values, int[]? contours, int[]? face, Choice choice, Action<Known> answer) => live.Wear(where, values, contours, face, choice, answer);
        public void Remember(Guid character, Choice choice) => live.Remember(character, choice);
        public NewBody NewBody => newBody;
        public NewFace NewFace => newFace;
        public bool FigureShows => true;
        public void Show(TabState state) => Shown = state;
    }

    private sealed class SlowClient(ServerPart server, EntityId player, long latencyMs) : IClientLink
    {
        private readonly List<(long At, Has Reply)> _inFlight = [];
        public bool IsRemote { get; set; }
        public bool IsHosting { get; set; }
        public bool InGame => IsRemote || IsHosting;
        public uint World { get; set; }
        public EntityId LocalPlayer { get; set; }
        public bool ReachesServer { get; set; }
        public long Now { get; set; }

        public bool Send(Ask ask)
        {
            _inFlight.Add((Now + latencyMs, server.Answer(ask, player)));
            return true;
        }

        public bool Send(Wear wear)
        {
            _inFlight.Add((Now + latencyMs, server.Answer(wear, player)));
            return true;
        }

        public void Post(Action work) => work();
        public void Warn(string message) { }
        public void Error(Exception error, string message) => throw new InvalidOperationException(message, error);

        public Has TakeLast()
        {
            var reply = _inFlight[^1].Reply;
            _inFlight.RemoveAt(_inFlight.Count - 1);
            return reply;
        }

        public void Run(LiveEditorGame editor, long durationMs, long stepMs = 100)
        {
            var end = Now + durationMs;
            while (Now <= end)
            {
                for (var i = 0; i < _inFlight.Count; )
                {
                    if (_inFlight[i].At > Now) { i++; continue; }
                    var reply = _inFlight[i].Reply;
                    _inFlight.RemoveAt(i);
                    editor.OnHas(reply);
                }
                editor.Step();
                if (Now == end) break;
                Now = Math.Min(end, Now + stepMs);
            }
        }
    }

    [Theory]
    [InlineData((int)Where.OwnWorld, false)]
    [InlineData((int)Where.OwnWorld, true)]
    [InlineData((int)Where.Server, true)]
    public void Changing_sex_after_keep_updates_the_draft_shape_and_cancel_keeps_the_earlier_save(int where, bool dressed)
    {
        var chest = new LookItemRef(900);
        var game = new Game
        {
            Draft = Faces.Hers,
            NewBody = dressed ? new NewBody(() => [(BodyPartSlot.Chest, chest, SkinLight.On)]) : new(() => []),
            NewFace = dressed ? Faces.Ours : Faces.None,
            WearsNewBody = dressed,
            WearsNewFace = dressed,
            KilnKeepsServerDrafts = true,
        };
        var tab = game.Open((Where)where);
        game.Answer();

        tab.Pick(1);
        tab.Keep();
        game.Answer();
        Assert.Equal(Book.Picks[1].Female, Book.Values(game.Character));
        Assert.Equal(Book.Picks[1].Female, Book.Values(game.Draft!.Shape));
        Assert.False(game.Shown.Unsaved);

        // Kiln keeps the staged shape across a preset change.
        game.Draft = Faces.His with { Shape = game.Draft.Shape };
        tab.Follow();
        tab.Refresh();
        Assert.Equal(Book.Picks[1].Male, game.Shown.Values);
        Assert.Equal(Book.Picks[1].Male, Book.Values(game.Draft.Shape));
        Assert.False(game.Shown.Unsaved);
        if (dressed)
            Assert.Equal((Faces.Him, chest), (game.Draft.Part(BodyPartSlot.Head), game.Draft.Part(BodyPartSlot.Chest)));

        // Keeping a face switch while on the male preset leaves both sliders and draft on the male figure.
        if (dressed)
        {
            tab.Switch(null, false);
            tab.Keep();
            game.Answer();
            Assert.Equal(Book.Picks[1].Male, game.Shown.Values);
            Assert.Equal(Book.Picks[1].Male, Book.Values(game.Draft.Shape));
            Assert.False(game.Shown.Unsaved);
            Assert.Null(game.Draft.Part(BodyPartSlot.Head));
            Assert.Equal(chest, game.Draft.Part(BodyPartSlot.Chest));
        }

        // Switching back to the opening female preset manually updates the draft back too, without dressing it.
        game.Draft = Faces.Hers with { Shape = game.Draft.Shape };
        tab.Follow();
        Assert.Equal(Book.Picks[1].Female, game.Shown.Values);
        Assert.Equal(Book.Picks[1].Female, Book.Values(game.Draft.Shape));
        Assert.Empty(game.Draft.Parts);

        // Switching to male again and cancelling keeps the earlier female save untouched.
        game.Draft = Faces.His with { Shape = game.Draft.Shape };
        tab.Follow();
        Assert.Equal(Book.Picks[1].Male, Book.Values(game.Draft.Shape));
        tab.Close(applied: false, Guid.Empty);
        Assert.Single(game.Worn);
        Assert.Equal(Book.Picks[1].Female, Book.Values(game.Character));
    }

    [Fact]
    public void Changing_sex_while_keep_is_waiting_or_resetting_after_it_stays_in_sync()
    {
        var game = new Game { Draft = Faces.Hers, NewFace = Faces.Ours, WearsNewFace = true };
        var tab = game.Open(Where.OwnWorld);
        game.Answer();

        // Preset change while Keep is in flight still updates both sliders and draft when Keep answers.
        tab.Pick(1);
        tab.Keep();
        game.Draft = Faces.His with { Shape = game.Draft!.Shape };
        tab.Follow();
        game.Answer();
        Assert.Equal(Book.Picks[1].Male, game.Shown.Values);
        Assert.Equal(Book.Picks[1].Male, Book.Values(game.Draft.Shape));
        Assert.False(game.Shown.Unsaved);

        // Reset drops the staged draft and returns the opening look with the kept female shape: no rewrite needed.
        var writes = game.Drafts.Count;
        game.Reset(tab, Faces.Hers with { Shape = game.Character });
        Assert.Equal(Book.Picks[1].Female, game.Shown.Values);
        Assert.Equal(writes, game.Drafts.Count);
        Assert.False(game.Shown.Unsaved);

        // A later hair change on the opening preset leaves a new edit alone.
        tab.Switch(null, false);
        game.Draft = game.Draft with { Hair = new(55) };
        tab.Follow();
        Assert.Equal((false, true), (game.Shown.NewFace, game.Shown.Unsaved));
        tab.Switch(null, true);
        tab.Keep();
        game.Answer();

        // Picking male again and applying leaves the draft carrying the male shape with no extra Wear.
        game.Draft = Faces.His with { Shape = game.Draft.Shape };
        tab.Follow();
        Assert.Equal(Book.Picks[1].Male, Book.Values(game.Draft.Shape));
        tab.Close(applied: true, Guid.Empty);
        Assert.Single(game.Worn);
        Assert.Equal(2, game.Marks.Count);
    }

    [Theory]
    [InlineData((int)Where.OwnWorld, true)]
    [InlineData((int)Where.Server, true)]
    [InlineData((int)Where.Server, false)]
    public void Saved_exact_figure_follows_sex_change_on_a_later_barber_visit(int where, bool keeps)
    {
        var chest = new LookItemRef(900);
        var femaleRefined = Book.With(BodyShape.Normal, Book.Picks[1].Female);
        var maleRefined = Book.With(BodyShape.Normal, Book.Picks[1].Male);
        var game = new Game
        {
            Character = femaleRefined,
            Draft = Faces.Hers with { Shape = keeps ? femaleRefined : BodyShape.Normal },
            NewBody = new NewBody(() => [(BodyPartSlot.Chest, chest, SkinLight.On)]),
            NewFace = Faces.Ours,
            WearsNewBody = true,
            WearsNewFace = true,
            KilnKeepsServerDrafts = keeps,
        };
        var tab = game.Open((Where)where);
        game.Answer();
        Assert.Equal(Book.Picks[1].Female, game.Shown.Values);
        Assert.False(game.Shown.Unsaved);
        Assert.Empty(game.Drafts);
        if (!keeps) Assert.False(LiveEditorGame.ShouldPreviewShape(game.Shown, false, Book.Picks[1].Female));

        // A same-sex preset dresses the body without rewriting the shape.
        game.Draft = Faces.Other with { Shape = keeps ? femaleRefined : BodyShape.Normal };
        tab.Follow();
        Assert.Equal(Book.Picks[1].Female, game.Shown.Values);
        if (keeps)
        {
            Assert.Equal(femaleRefined, game.Draft.Shape);
            Assert.Equal(chest, game.Draft.Part(BodyPartSlot.Chest));
        }

        // Switching to a male preset updates both sliders and preview shape to match Apply.
        game.Draft = Faces.His with { Shape = keeps ? femaleRefined : BodyShape.Normal };
        tab.Follow();
        tab.Refresh();
        Assert.Equal(Book.Picks[1].Male, game.Shown.Values);
        Assert.Equal(maleRefined, game.Shown.Shape);
        Assert.False(game.Shown.Unsaved);
        if (keeps)
        {
            Assert.Equal(maleRefined, game.Draft.Shape);
            Assert.Equal((Faces.Him, chest), (game.Draft.Part(BodyPartSlot.Head), game.Draft.Part(BodyPartSlot.Chest)));
        }
        else Assert.True(LiveEditorGame.ShouldPreviewShape(game.Shown, false, Book.Picks[1].Female));

        // Keeping a face switch on the converted male preset keeps the male preview without writing male shape to the female character.
        tab.Switch(null, false);
        tab.Keep();
        game.Answer();
        Assert.Equal(Book.Picks[1].Male, game.Shown.Values);
        Assert.Equal(maleRefined, game.Shown.Shape);
        Assert.False(game.Shown.Unsaved);
        Assert.Equal(femaleRefined, game.Character);
        if (keeps)
        {
            Assert.Equal(maleRefined, game.Draft.Shape);
            Assert.Null(game.Draft.Part(BodyPartSlot.Head));
            Assert.Equal(chest, game.Draft.Part(BodyPartSlot.Chest));
        }

        // Manually returning to the opening female preset returns to female Refined without dressing it.
        game.Draft = Faces.Hers with { Shape = keeps ? game.Draft.Shape : BodyShape.Normal };
        tab.Follow();
        Assert.Equal(Book.Picks[1].Female, game.Shown.Values);
        Assert.Equal(femaleRefined, game.Shown.Shape);
        if (keeps)
        {
            Assert.Equal(femaleRefined, game.Draft.Shape);
            Assert.Empty(game.Draft.Parts);
        }
        else Assert.True(LiveEditorGame.ShouldPreviewShape(game.Shown, true, Book.Picks[1].Female));

        // Reset after switching to male restores female Refined cleanly, and switching again still follows.
        game.Draft = Faces.His with { Shape = keeps ? femaleRefined : BodyShape.Normal };
        tab.Follow();
        Assert.Equal(Book.Picks[1].Male, game.Shown.Values);
        var drafts = game.Drafts.Count;
        game.Reset(tab, Faces.Hers with { Shape = keeps ? femaleRefined : BodyShape.Normal });
        Assert.Equal(Book.Picks[1].Female, game.Shown.Values);
        if (keeps) Assert.Equal(drafts, game.Drafts.Count);
        game.Draft = Faces.His with { Shape = keeps ? femaleRefined : BodyShape.Normal };
        tab.Follow();
        Assert.Equal(Book.Picks[1].Male, game.Shown.Values);
        if (keeps) Assert.Equal(maleRefined, game.Draft.Shape);

        // Cancel leaves the saved female figure untouched.
        tab.Close(applied: false, Guid.Empty);
        Assert.Empty(game.Worn);
        Assert.Equal(femaleRefined, game.Character);

        // A later visit after Keep on an earlier visit, including picking male before Ask answers, also matches Apply.
        var kept = new Game { Draft = Faces.Hers, KilnKeepsServerDrafts = keeps };
        var first = kept.Open((Where)where);
        kept.Answer();
        first.Pick(1);
        first.Keep();
        kept.Answer();
        first.Close(applied: false, Guid.Empty);
        kept.Drafts.Clear();
        kept.Worn.Clear();
        kept.Marks.Clear();

        kept.Draft = Faces.Hers with { Shape = keeps ? femaleRefined : BodyShape.Normal };
        var later = kept.Open((Where)where);
        kept.Draft = Faces.His with { Shape = keeps ? femaleRefined : BodyShape.Normal };
        later.Refresh();
        kept.Answer();
        Assert.Equal(Book.Picks[1].Male, kept.Shown.Values);
        Assert.Equal(maleRefined, kept.Shown.Shape);
        Assert.False(kept.Shown.Unsaved);
        if (keeps) Assert.Equal(maleRefined, kept.Draft.Shape);
        later.Close(applied: true, Guid.Empty);
        Assert.Empty(kept.Worn);
        Assert.Empty(kept.Marks);

        // Matches what ServerPart.AfterBarber applies when the barber finishes.
        var world = new JoinedWorld { Key = new(1, Guid.NewGuid()), Current = Faces.His with { Shape = keeps ? kept.Draft.Shape : kept.Character } };
        new ServerPart(Book, new(() => []), Faces.None, () => new(), world).AfterBarber(new EntityId(1), BodyType.Female);
        Assert.Equal(kept.Shown.Shape, world.Current!.Shape);
    }

    [Fact]
    public void Saved_exact_figures_follow_both_sexes_while_manual_and_hand_edited_bones_stay()
    {
        var other = new BodyShape
        {
            Height = 1.1f, Width = 1.21f,
            Proportions = new() { Torso = new(1.05f, 1.2f), Bones = new Dictionary<string, BoneSize> { ["j50"] = new(1f, 1.2f) } },
        };
        foreach (var pick in Book.Picks.Skip(1))
            foreach (var (before, after) in new[] { (Faces.Hers, Faces.His), (Faces.His, Faces.Hers) })
            {
                var saved = Book.With(other, pick.For(before.Body));
                var expected = Book.With(other, pick.For(after.Body));
                var game = new Game { Character = saved, Draft = before with { Shape = saved } };
                var tab = game.Open(Where.OwnWorld);
                game.Answer();
                game.Draft = after with { Shape = saved };
                tab.Follow();
                Assert.Equal(pick.For(after.Body), game.Shown.Values);
                Assert.Equal(expected, game.Shown.Shape);
                Assert.Equal(expected, game.Draft.Shape);
            }

        // Manual slider values stay as the player set them.
        var manualValues = Book.Picks[1].Female.ToArray();
        manualValues[Waist] = -40;
        var manual = Book.With(BodyShape.Normal, manualValues);
        var manualGame = new Game { Character = manual, Draft = Faces.Hers with { Shape = manual } };
        var manualTab = manualGame.Open(Where.OwnWorld);
        manualGame.Answer();
        manualGame.Draft = Faces.His with { Shape = manual };
        manualTab.Follow();
        Assert.Equal(manualValues, manualGame.Shown.Values);
        Assert.Equal(manual, manualGame.Draft.Shape);
        Assert.Empty(manualGame.Drafts);

        // A hand-edited bone that still reads like female Refined stays untouched, matching ServerPart.AfterBarber.
        var female = Book.With(BodyShape.Normal, Book.Picks[1].Female);
        var bones = new Dictionary<string, BoneSize>(female.Proportions!.Bones, StringComparer.Ordinal);
        bones["j7"] = bones["j7"] with { Thickness = 1.30f };
        var rightCalf = female with { Proportions = female.Proportions with { Bones = bones } };
        foreach (var where in new[] { Where.OwnWorld, Where.Server })
        {
            var edited = new Game { Character = rightCalf, Draft = Faces.Hers with { Shape = rightCalf }, KilnKeepsServerDrafts = true };
            var tab = edited.Open(where);
            edited.Answer();
            edited.Draft = Faces.His with { Shape = rightCalf };
            tab.Follow();
            Assert.Equal(Book.Picks[1].Female, edited.Shown.Values);
            Assert.Equal(rightCalf, edited.Draft.Shape);
            Assert.Empty(edited.Drafts);
        }

        // Normal (Game) body writes no shape draft on sex change.
        var normal = new Game { Character = BodyShape.Normal, Draft = Faces.Hers };
        var normalTab = normal.Open(Where.OwnWorld);
        normalGameCheck(normal, normalTab);

        static void normalGameCheck(Game game, EditorSession tab)
        {
            game.Answer();
            game.Draft = Faces.His;
            tab.Follow();
            Assert.Equal(new int[Book.Parts.Count], game.Shown.Values);
            Assert.True(game.Draft.Shape.IsNormal);
            Assert.Empty(game.Drafts);
        }
    }

    private sealed class JoinedWorld : IFigureWorld
    {
        public CharacterKey Key;
        public CharacterLook? Current = new();
        private readonly Dictionary<CharacterKey, int> _figures = [];
        private readonly Dictionary<CharacterKey, bool> _bodies = [];
        private readonly Dictionary<CharacterKey, bool> _faces = [];
        private readonly Dictionary<CharacterKey, bool> _bandages = [];
        private readonly Dictionary<CharacterKey, SkinLight> _lights = [];

        public CharacterKey Who(EntityId player) => Key;
        public CharacterLook? Look(EntityId player) => Current;
        public bool Set(EntityId player, CharacterLook look) { Current = look; return true; }
        public int? Figure(CharacterKey key) => _figures.TryGetValue(key, out var k) ? k : null;
        public bool? Body(CharacterKey key) => _bodies.TryGetValue(key, out var on) ? on : null;
        public bool? Face(CharacterKey key) => _faces.TryGetValue(key, out var on) ? on : null;
        public SkinLight? Light(CharacterKey key) => _lights.TryGetValue(key, out var l) ? l : null;
        public bool? Bandages(CharacterKey key) => _bandages.TryGetValue(key, out var on) ? on : null;
        public void Record(CharacterKey key, Choice choice)
        {
            if (choice.Figure) _figures[key] = OldFigures.Embedded.Count;
            if (choice.NewBody is { } body) _bodies[key] = body;
            if (choice.NewFace is { } face) _faces[key] = face;
            if (choice.Light is { } light) _lights[key] = light;
            if (choice.Bandages is { } bandages) _bandages[key] = bandages;
        }
    }

    private static int[] With(params (int Part, int Value)[] set)
    {
        var values = new int[Book.Parts.Count];
        foreach (var (part, value) in set) values[part] = value;
        return values;
    }

    internal sealed class Game : IEditorGame
    {
        private readonly Queue<Action> _answers = [];

        public BodyShape Character = BodyShape.Normal;
        public bool KilnKeepsServerDrafts, Answers = true, KnowsLower = true, KnowsFace = true;
        public string Refuses = "";
        public List<CharacterLook> Drafts = [];
        public List<(int[] Values, bool? NewBody)> Worn = [];
        public List<int[]> WornContours = [];
        public List<int[]> WornFaces = [];
        public List<(Guid, Choice)> Remembered = [];
        public List<Choice> Marks = [];

        public TabState Shown { get; private set; } = null!;
        public CharacterLook? Draft { get; set; } = new();
        public NewBody NewBody { get; init; } = new(() => []);
        public NewFace NewFace { get; init; } = Faces.None;
        public ServerSettings Defaults = new();
        public bool WearsNewFace, WearsNewBody;
        public bool? WearsBandages = true;
        public bool FigureShows { get; init; } = true;
        public int Bounce { get; set; } = 100;
        public void SetBounce(int percent) => Bounce = percent;
        public Dictionary<BodyPartSlot, LookItemRef> OnTheCharacter = [];
        public CharacterLook? Previewed { get; private set; }
        public int Previews { get; private set; }

        LookItemRef? IEditorGame.Worn(BodyPartSlot slot) => OnTheCharacter.TryGetValue(slot, out var part) ? part : null;

        public LookItemRef? GamePart(CharacterLook look, BodyPartSlot slot) =>
            NewFace.GamePart(look, slot) is { } name ? CharacterCatalog.FindPart(slot, name)?.Id : null;

        public void Preview(CharacterLook? look)
        {
            Previewed = look;
            Previews++;
        }

        public EditorSession Open(Where where)
        {
            var session = new EditorSession(Book, this);
            session.Open(where, Defaults);
            return session;
        }

        public void Answer() => TakeAnswer()();

        public Action TakeAnswer() => _answers.Dequeue();

        public bool SetDraft(CharacterLook look)
        {
            Draft = look;
            Drafts.Add(look);
            return true;
        }

        public bool KilnKeepsDraft(Where where) => where != Where.Server || KilnKeepsServerDrafts;

        public bool Ask(Where where, Action<Known> answer)
        {
            if (Answers) _answers.Enqueue(() => answer(new Known(Book.Values(Character), WearsNewBody, WearsNewFace, where == Where.Server ? null : Character, Refuses,
                Contours: KnowsLower ? ContourBook.Values(Character) : ContourBook.Filled(ContourBook.Values(Character), ContourBook.Zero()), Bandages: WearsBandages, LowerKept: KnowsLower,
                Face: KnowsFace ? FaceBook.Values(Character) : null)));
            return Answers;
        }

        public bool Wear(Where where, int[]? values, int[]? contours, int[]? face, Choice choice, Action<Known> answer)
        {
            Marks.Add(choice);
            WearsNewFace = choice.NewFace ?? WearsNewFace;
            WearsBandages = choice.Bandages ?? WearsBandages;
            if (values is not null)
            {
                Worn.Add(([.. values], choice.NewBody));
                if (Refuses.Length == 0) Character = Book.With(Character, values);
            }
            if (contours is not null)
            {
                WornContours.Add([.. contours]);
                if (Refuses.Length == 0) Character = ContourBook.With(Character, contours, _ => []);
            }
            if (face is not null)
            {
                WornFaces.Add([.. face]);
                if (Refuses.Length == 0 && KnowsFace) Character = FaceBook.With(Character, face);
            }
            return Ask(where, answer);
        }

        public void Remember(Guid character, Choice choice) => Remembered.Add((character, choice));

        public void Show(TabState state) => Shown = state;

        /// <summary>The barber's Reset as Kiln does it: the draft is put back, then its event comes, then the next picture.</summary>
        public void Reset(EditorSession tab, CharacterLook opened)
        {
            Draft = opened;
            tab.Reset(opened);
            tab.Follow();
        }
    }
}

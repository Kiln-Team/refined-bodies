// SPDX-License-Identifier: MIT
using Kiln;
using RefinedBodies.Editor;
using RefinedBodies.Figure;
using RefinedBodies.Net;

namespace RefinedBodies.Offline;

/// <summary>The tab's rules against a simulated game: one character, a draft, and answers that come when the test lets them.</summary>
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
        tab.Turn(2);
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
        tab.Reset();
        tab.Close(applied: true, Guid.Empty);
        Assert.True(game.Drafts[^1].Shape.IsNormal);
        Assert.Empty(game.Worn);
        Assert.True(Assert.Single(game.Marks).Figure);
    }

    [Fact]
    public void A_server_without_the_mod_is_named()
    {
        var game = new Game { Answers = false };
        var tab = game.Open(Where.Server);
        Assert.Equal(EditorSession.NoMod, game.Shown.Note);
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
        tab.SwitchBody(false);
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
        tab.SwitchFace(false);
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
        tab.SwitchFace(false);
        Assert.True(game.Shown.Unsaved);
        tab.Close(applied: false, Guid.Empty);
        Assert.Empty(game.Marks);

        tab.Open((Where)where, new());
        game.Answer();
        Assert.True(game.Shown.NewFace);
        tab.SwitchFace(false);
        tab.Keep();
        game.Answer();
        Assert.Equal((false, false), (game.Shown.NewFace, game.Shown.Unsaved));
        tab.SwitchFace(true);
        tab.Close(applied: true, Guid.Empty);
        Assert.Equal([Choice.None with { NewFace = false }, Choice.None with { NewFace = true }], game.Marks);
        Assert.Empty(game.Worn);
        Assert.Empty(game.Drafts);
    }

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

        tab.SwitchFace(false);                          // there the switch shows too
        Assert.Null(game.Draft.Part(BodyPartSlot.Head));
        tab.SwitchFace(true);
        Assert.Equal(Faces.Him, game.Draft.Part(BodyPartSlot.Head));

        game.Draft = Faces.Hers;
        tab.Follow();
        Assert.Equal(Faces.Her, game.Draft.Part(BodyPartSlot.Head));
        game.Draft = Faces.Other with { Skin = Faces.His.Skin };        // the face the screen opened with: the figure wears the character's own parts again
        tab.Follow();
        Assert.Null(game.Draft.Part(BodyPartSlot.Chest));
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
        if (!on) tab.SwitchBody(false);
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
        tab.Reset();
        tab.Close(true, Guid.Empty);
        Assert.True(game.Draft!.Shape.IsNormal);
        Assert.True(Assert.Single(game.Marks).Figure);
        Assert.Empty(game.Worn);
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
        public bool KilnKeepsServerDrafts, Answers = true;
        public string Refuses = "";
        public List<CharacterLook> Drafts = [];
        public List<(int[] Values, bool? NewBody)> Worn = [];
        public List<(Guid, Choice)> Remembered = [];
        public List<Choice> Marks = [];

        public TabState Shown { get; private set; } = null!;
        public CharacterLook? Draft { get; set; } = new();
        public NewBody NewBody { get; init; } = new(() => []);
        public NewFace NewFace { get; init; } = Faces.None;
        public ServerSettings Defaults = new();
        public bool WearsNewFace, WearsNewBody;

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
            if (Answers) _answers.Enqueue(() => answer(new Known(Book.Values(Character), WearsNewBody, WearsNewFace, where == Where.Server ? null : Character, Refuses)));
            return Answers;
        }

        public bool Wear(Where where, int[]? values, Choice choice, Action<Known> answer)
        {
            Marks.Add(choice);
            WearsNewFace = choice.NewFace ?? WearsNewFace;
            if (values is not null)
            {
                Worn.Add(([.. values], choice.NewBody));
                if (Refuses.Length == 0) Character = Book.With(Character, values);
            }
            return Ask(where, answer);
        }

        public void Remember(Guid character, Choice choice) => Remembered.Add((character, choice));

        public void Show(TabState state) => Shown = state;
    }
}

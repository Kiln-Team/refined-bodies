// SPDX-License-Identifier: MIT
using Kiln;
using Kiln.TestKit;
using RefinedBodies.Editor;
using RefinedBodies.Figure;
using RefinedBodies.Net;
using Limits = RefinedBodies.Net.Limits;

namespace RefinedBodies.Offline;

/// <summary>The bandages of the detailed body: on as it comes, off with the same pieces once more ("body-hands-bare").</summary>
[Collection("words")]
public sealed class BandageTests : IDisposable
{
    private static readonly FigureBook Book = FigureBook.Embedded;
    private static readonly EntityId Player = new(1);
    private static readonly SkinLight[] Lights = Enum.GetValues<SkinLight>();
    private static readonly BodyPartSlot[] Limbs = [BodyPartSlot.UpperArms, BodyPartSlot.LowerArms, BodyPartSlot.Hands, BodyPartSlot.LowerLegs, BodyPartSlot.Feet];
    private static readonly BodyPartSlot[] Slots = [BodyPartSlot.Neck, BodyPartSlot.Waist, BodyPartSlot.UpperLegs, .. Limbs];
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "rb-bandages-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private static LookItemRef Id(BodyPartSlot slot, SkinLight light, bool bare) => new(1000 + (uint)slot + 100 * (uint)light + (bare ? 1000u : 0));

    private static NewBody Body(IReadOnlyList<SkinLight>? bareLights = null) => new(
        () => [.. from l in Lights from s in Slots select (s, Id(s, l, false), l)],
        () => [.. from l in bareLights ?? Lights from s in Limbs select (s, Id(s, l, true), l)]);

    private static CharacterLook Dressed(CharacterLook look, SkinLight light, bool bandages) =>
        Slots.Aggregate(look, (l, s) => l.WithPart(s, Id(s, light, !bandages && Limbs.Contains(s))));

    // ---- the models

    [Fact]
    public void Each_light_has_the_body_with_and_without_and_only_arms_hands_and_lower_legs_differ()
    {
        var body = Body();
        Assert.True(body.HasBare);
        foreach (var light in Lights)
            foreach (var bandages in new[] { true, false })
            {
                var look = body.Put(Faces.Hers, true, light, bandages);
                Assert.Equal(Dressed(Faces.Hers, light, bandages), look);
                Assert.Equal((true, WornModel.Detailed, (bool?)bandages), (body.IsOn(look), body.Worn(look), body.Bandages(look)));
                Assert.Equal([light], body.Lights(look).Distinct());
                Assert.Equal(light, body.LightOf(look.Part));
                // as it is, in every other way it can be worn, and off
                foreach (var next in Lights)
                    foreach (var with in new[] { true, false })
                        Assert.Equal(Dressed(Faces.Hers, next, with), body.Put(look, null, next, with));
                Assert.Equal(Faces.Hers, body.Put(look, false, light, bandages));
                Assert.Equal(Faces.Hers, body.Put(Faces.Hers, null, light, bandages));
            }
        Assert.Null(body.Bandages(Faces.Hers));
        Assert.Null(body.Bandages(Faces.Hers.WithPart(BodyPartSlot.Neck, Id(BodyPartSlot.Neck, SkinLight.On, false))));      // that one never has any
        Assert.Equal(Dressed(Faces.Hers, SkinLight.On, true), body.Put(Faces.Hers, true));                                 // on, unless somebody says else
    }

    [Fact]
    public void What_another_mod_put_into_a_slot_stays_whatever_the_bandages_do()
    {
        var body = Body();
        var theirs = Faces.Hers.WithPart(BodyPartSlot.Hands, new(900));
        foreach (var light in Lights)
        {
            var off = body.Put(theirs, true, light, false);
            Assert.Equal((new LookItemRef(900), Id(BodyPartSlot.LowerArms, light, true), (bool?)false),
                (off.Part(BodyPartSlot.Hands)!.Value, off.Part(BodyPartSlot.LowerArms)!.Value, body.Bandages(off)));
            Assert.Equal(new LookItemRef(900), body.Put(off, null, light, true).Part(BodyPartSlot.Hands));
            Assert.Equal(theirs, body.Put(off, false, light, false));
        }
    }

    [Fact]
    public void A_package_without_them_keeps_its_bandages_and_a_light_without_them_takes_the_usual_one()
    {
        var old = new NewBody(() => [(BodyPartSlot.Hands, new LookItemRef(5), SkinLight.On)]);
        Assert.False(old.HasBare);
        var look = old.Put(Faces.Hers, true, SkinLight.On, false);
        Assert.Equal((new LookItemRef(5), (bool?)null), (look.Part(BodyPartSlot.Hands)!.Value, old.Bandages(look)));

        var part = Body([SkinLight.On]);
        Assert.Equal(Id(BodyPartSlot.Hands, SkinLight.On, true), part.Put(Faces.Hers, true, SkinLight.Strong, false).Part(BodyPartSlot.Hands));
        Assert.Equal(Id(BodyPartSlot.Hands, SkinLight.Strong, false), part.Put(Faces.Hers, true, SkinLight.Strong, true).Part(BodyPartSlot.Hands));
    }

    /// <summary>How the shipped Refined Bodies Nude 1.1.0 tells our parts and their light (its NudeBody.cs): by how the names begin. With another beginning a
    /// piece without bandages would be a stranger to it.</summary>
    [Fact]
    public void The_shipped_add_on_knows_every_piece_without_bandages_and_its_light()
    {
        (SkinLight Light, string Prefix)[] theirs =
            [(SkinLight.On, "refined-bodies:body-"), (SkinLight.Off, "refined-bodies:unlit-body-"), (SkinLight.Strong, "refined-bodies:strong-body-")];
        foreach (var piece in new[] { "upper-arms", "lower-arms", "hands", "lower-legs", "feet" })
            foreach (var (light, prefix) in theirs)
            {
                var block = prefix + piece + NewBody.BareName;
                Assert.Equal(light, Assert.Single(theirs, t => block.StartsWith(t.Prefix, StringComparison.Ordinal)).Light);
                Assert.Equal(("body-" + piece + "-bare", light), SkinLights.Of(block));
            }
    }

    // ---- the server and the chat

    private static (ServerPart Server, World World, ServerSettings Settings) Server(CharacterLook look)
    {
        var world = new World { Current = look };
        var settings = new ServerSettings();
        return (new ServerPart(Book, Body(), Faces.None, () => settings, world), world, settings);
    }

    [Fact]
    public void A_character_of_1_1_0_is_not_touched_and_a_new_one_gets_bandages()
    {
        var (server, world, settings) = Server(Dressed(Faces.Hers, SkinLight.Strong, true) with { Shape = Book.With(BodyShape.Normal, Book.Picks[2].Female) });
        Assert.True(settings.BandagesForEverybody);
        world.Skin = SkinLight.Strong;
        world.Marked = OldFigures.Embedded.Count;
        server.Welcome(Player, true);
        server.AfterBarber(Player, BodyType.Female);
        Assert.Equal((0, (bool?)null), (world.Writes, world.Wraps));

        world.Current = Faces.Hers;
        server.Welcome(Player, true);
        Assert.Equal((true, (bool?)null), (server.Read(Player)!.Bandages, world.Wraps));
        Assert.Equal(Id(BodyPartSlot.Hands, SkinLight.Strong, false), world.Current!.Part(BodyPartSlot.Hands));
    }

    [Theory]
    [InlineData("bandages")]
    [InlineData("wraps")]
    [InlineData("BANDAGES")]
    public void The_chat_takes_them_off_and_they_stay_off_through_everything_else(string word)
    {
        var (server, world, _) = Server(Faces.Hers);
        server.Welcome(Player, true);
        var shape = world.Current!.Shape;
        void Wears(SkinLight light, bool bandages) => Assert.Equal(Dressed(Faces.Hers with { Shape = shape }, light, bandages), world.Current);

        Assert.Equal("You wear no bandages.", server.Command(Player, word, "off").Reply);
        Wears(SkinLight.On, false);
        Assert.Equal(false, world.Wraps);
        foreach (var light in new[] { SkinLight.Strong, SkinLight.Off, SkinLight.On, SkinLight.Strong })
        {
            server.Command(Player, "skinlight", light.ToString().ToLowerInvariant());
            Wears(light, false);
        }

        // Detail off and on, a slider, a preset at the barber, the next visit
        server.Command(Player, "body", "off");
        Assert.Equal(Faces.Hers with { Shape = shape }, world.Current);
        Assert.False(server.Read(Player)!.Bandages);                        // what the tab shows once the body is back on
        server.Command(Player, "body", "on");
        Wears(SkinLight.Strong, false);
        world.Current = Faces.Hers with { Shape = shape };
        server.AfterBarber(Player, BodyType.Female);
        Wears(SkinLight.Strong, false);
        server.Welcome(Player, true);
        Wears(SkinLight.Strong, false);
        server.Command(Player, "waist", "-40");
        Assert.Equal(Id(BodyPartSlot.Hands, SkinLight.Strong, true), world.Current!.Part(BodyPartSlot.Hands));
        world.Current = world.Current with { Shape = shape };

        // off is the game's own body, and nothing of ours is left
        server.Command(Player, "off");
        Assert.Equal(Faces.Hers, world.Current);
        shape = BodyShape.Normal;
        server.Command(Player, "body", "on");
        Wears(SkinLight.Strong, false);

        Assert.Equal("You wear the bandages.", server.Command(Player, word, "ON").Reply);
        Wears(SkinLight.Strong, true);
        Assert.Equal(true, world.Wraps);
    }

    [Fact]
    public void The_chat_says_what_is_worn_and_the_help_names_the_command()
    {
        var (server, world, _) = Server(Faces.Hers);
        Assert.Equal("Saved. The game's own body always has its bandages: this is for the detailed one.", server.Command(Player, "bandages", "off").Reply);
        Assert.Equal((Faces.Hers, (bool?)false), (world.Current, world.Wraps));
        world.Current = Slots.Aggregate(Faces.Hers, (l, s) => l.WithPart(s, new(900 + (uint)s)));
        var theirs = world.Current;
        Assert.Equal("Saved. You wear another mod's parts there.", server.Command(Player, "bandages", "on").Reply);
        Assert.Equal(theirs, world.Current);

        // somebody else puts them back on
        world.Current = Dressed(Faces.Hers, SkinLight.On, true);
        world.Edit = look => Dressed(look, SkinLight.On, true);
        Assert.Equal("Saved. You wear the bandages.", server.Command(Player, "bandages", "off").Reply);

        world.Edit = null;
        world.Refuse = true;
        world.Wraps = null;
        Assert.Throws<CommandException>(() => server.Command(Player, "bandages", "off"));
        Assert.Null(world.Wraps);                                          // a refused change is not remembered

        foreach (var (what, number) in new[] { ("help", null), ("bandages", null), ("bandages", "strong"), ("wraps", "5") })
            Assert.Contains("/figure bandages on or off", Assert.Throws<CommandException>(() => server.Command(Player, what, number)).Message);

        var none = new ServerPart(Book, new NewBody(() => [(BodyPartSlot.Hands, new LookItemRef(5), SkinLight.On)]), Faces.None, () => new(), new World { Current = Faces.Hers });
        Assert.Contains("doesn't have", Assert.Throws<CommandException>(() => none.Command(Player, "bandages", "off")).Message);
    }

    [Fact]
    public void A_server_can_start_everybody_without_them_and_a_players_choice_counts_more()
    {
        var (server, world, settings) = Server(Faces.Hers);
        settings.BandagesForEverybody = false;
        server.Welcome(Player, true);
        Assert.False(server.Read(Player)!.Bandages);
        Assert.Null(world.Wraps);
        server.Command(Player, "bandages", "on");
        server.Welcome(Player, true);
        Assert.True(server.Read(Player)!.Bandages);
    }

    [Fact]
    public void The_choice_is_saved_with_the_character_and_a_damaged_one_counts_as_none()
    {
        using var kiln = new KilnHarness();
        var mod = kiln.Load<RefinedBodiesMod>();
        kiln.Step(3);
        Assert.True(mod.IsLoaded, mod.Error ?? kiln.DumpLogs());
        kiln.As(mod, () =>
        {
            var key = new CharacterKey(1, Guid.NewGuid());
            var world = new FigureWorld(_ => false, mod.Context.Log);
            Assert.Null(world.Bandages(key));
            world.Record(key, Choice.None with { Bandages = false });
            Assert.Equal((false, null, null, null), (world.Bandages(key), world.Body(key), world.Face(key), world.Light(key)));
            Assert.True(CharacterData.Carried.TryGet<BodyChoice>(key, "bandages", out var saved) && !saved.On);
            world.Record(key, Choice.None with { Light = SkinLight.Strong });
            Assert.Equal((false, SkinLight.Strong), (world.Bandages(key), world.Light(key)));
            world.Record(key, Choice.None with { Bandages = true });
            Assert.True(world.Bandages(key));
            CharacterData.Carried.Set(key, "bandages", new Dictionary<string, string> { ["On"] = "yes" });
            Assert.Null(world.Bandages(key));
        });
    }

    [Fact]
    public void The_main_menu_shows_the_saved_bandages_then_the_creators_then_the_settings()
    {
        bool Of(bool? saved, Choice? pending, bool everybody) =>
            RefinedBodiesMod.Displayed(null, null, null, saved, pending, new ServerSettings { BandagesForEverybody = everybody }).Bandages;
        var creator = Choice.None with { Bandages = false };
        Assert.Equal([true, false, false, true, false], new[] { Of(true, creator, false), Of(false, null, true), Of(null, creator, true), Of(null, Choice.None, true), Of(null, null, false) });
        // the look in the list is made from that, over what the save has
        Assert.Equal(Dressed(Faces.Hers, SkinLight.Off, false), Body().Put(Dressed(Faces.Hers, SkinLight.On, true), true, SkinLight.Off, Of(false, null, true)));
    }

    // ---- the tab

    private static EditorChoiceRow Row(EditorTests.Game game, EditorSession tab) =>
        FigureTab.Build(Book, game.Shown, null, tab).Rows.OfType<EditorChoiceRow>().Single(r => r.Id == "bandages");

    [Theory]
    [InlineData("en", "Bandages", "On", "Off")]
    [InlineData("de", "Bandagen", "An", "Aus")]
    public void The_row_stands_below_the_detail_and_is_dim_without_the_detailed_body(string language, string name, string on, string off)
    {
        var words = Words.Read(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "locales", language + ".json")));
        Words.Player = key => words[key];
        try
        {
            var game = new EditorTests.Game { NewBody = Body(), NewFace = Faces.Ours, Draft = Faces.Hers };
            var tab = game.Open(Where.Creator);
            Assert.Equal(["head", "picks", "detail", "bandages", "reset-all"], FigureTab.Build(Book, game.Shown, null, tab).Rows.Select(r => r.Id));
            string Now() => Row(game, tab) is { Small: true } r ? $"{r.Label}: {r.Choices[r.SelectedIndex]}{(r.Disabled ? ", dim" : "")}" : "";
            Assert.Equal($"{name}: {on}", Now());
            Row(game, tab).OnSelect!(1);
            Assert.Equal($"{name}: {off}", Now());
            tab.Switch(false, null);
            Assert.Equal($"{name}: {on}, dim", Now());                      // the game's body has them for good
            tab.Switch(true, null);
            Assert.Equal($"{name}: {off}", Now());
            Row(game, tab).OnSelect!(0);
            Assert.Equal($"{name}: {on}", Now());
        }
        finally { Words.Player = null; }
    }

    [Fact]
    public void In_the_creator_they_come_off_at_once_and_the_character_takes_the_choice_along()
    {
        var game = new EditorTests.Game { NewBody = Body(), Draft = Faces.Hers };
        var tab = game.Open(Where.Creator);
        Assert.Equal(Dressed(Faces.Hers, SkinLight.On, true), game.Draft);
        tab.Bandage(false);
        Assert.Equal(Dressed(Faces.Hers, SkinLight.On, false), game.Draft);
        tab.Switch(false, null);
        Assert.Equal(Faces.Hers, game.Draft);
        tab.Switch(true, null);
        Assert.Equal(Dressed(Faces.Hers, SkinLight.On, false), game.Draft);
        // another face on another tab takes the parts off: they come back as they were
        game.Draft = Faces.His;
        tab.Follow();
        Assert.Equal(Dressed(Faces.His, SkinLight.On, false), game.Draft);
        var me = Guid.NewGuid();
        tab.Close(true, me);
        Assert.Equal((me, false), (game.Remembered.Single().Item1, game.Remembered.Single().Item2.Bandages));

        // untouched: whoever keeps the character decides, by its own settings
        tab = game.Open(Where.Creator);
        tab.Switch(false, null);
        tab.Close(true, me);
        Assert.Null(game.Remembered[^1].Item2.Bandages);
        game.Defaults.BandagesForEverybody = false;
        game.Draft = Faces.Hers;
        game.Open(Where.Creator);
        Assert.Equal((Dressed(Faces.Hers, SkinLight.On, false), (bool?)false), (game.Draft, game.Shown.Bandages));
    }

    [Theory]
    [InlineData((int)Where.OwnWorld, false)]
    [InlineData((int)Where.Server, false)]
    [InlineData((int)Where.Server, true)]
    public void At_the_barber_they_come_off_at_once_and_keep_apply_reset_and_cancel_do_what_they_say(int where, bool keeps)
    {
        var game = new EditorTests.Game { NewBody = Body(), Draft = Faces.Hers, WearsNewBody = true, KilnKeepsServerDrafts = keeps };
        foreach (var slot in Slots) game.OnTheCharacter[slot] = Id(slot, SkinLight.On, false);
        var tab = game.Open((Where)where);
        Assert.True(Row(game, tab).Disabled);                               // still loading
        game.Answer();
        Assert.Equal((false, 0, false), (Row(game, tab).Disabled, Row(game, tab).SelectedIndex, game.Shown.Unsaved));

        CharacterLook Limb(bool bare) => Limbs.Aggregate(Faces.Hers, (l, s) => l.WithPart(s, Id(s, SkinLight.On, bare)));
        Row(game, tab).OnSelect!(1);
        Assert.Equal((Limb(true), true), (game.Previewed, game.Shown.Unsaved));
        Assert.Equal(Faces.Hers, game.Draft);                               // the character's own parts are not the draft's business

        // Reset takes it back
        game.Reset(tab, Faces.Hers);
        Assert.Equal((null, false, 0), (game.Previewed, game.Shown.Unsaved, Row(game, tab).SelectedIndex));

        // Keep saves it alone, and what comes after it is new
        Row(game, tab).OnSelect!(1);
        tab.Keep();
        Assert.Equal(Choice.None with { Bandages = false }, game.Marks.Single());
        Assert.Empty(game.Worn);
        game.Answer();
        foreach (var slot in Limbs) game.OnTheCharacter[slot] = Id(slot, SkinLight.On, true);
        Assert.Equal((false, 1), (game.Shown.Unsaved, Row(game, tab).SelectedIndex));
        tab.Bandage(true);
        Assert.Equal(Limb(false), game.Previewed);
        game.Reset(tab, Faces.Hers);
        Assert.Equal((false, 1), (game.Shown.Unsaved, Row(game, tab).SelectedIndex));

        // Cancel sends nothing, Apply does
        tab.Bandage(true);
        tab.Close(false, Guid.Empty);
        Assert.Single(game.Marks);
        tab = game.Open((Where)where);
        game.Answer();
        Assert.Equal(1, Row(game, tab).SelectedIndex);
        tab.Bandage(true);
        tab.Close(true, Guid.Empty);
        Assert.Equal(Choice.None with { Bandages = true }, game.Marks[^1]);
    }

    [Fact]
    public void Another_face_at_the_barber_gets_the_body_the_way_it_was_chosen()
    {
        var game = new EditorTests.Game { NewBody = Body(), Draft = Faces.His, WearsNewBody = true, WearsBandages = false };
        var tab = game.Open(Where.OwnWorld);
        game.Draft = Faces.His09;                                           // before the answer
        tab.Follow();
        game.Answer();
        Assert.Equal(Dressed(Faces.His09, SkinLight.On, false), game.Draft);
        tab.Bandage(true);
        Assert.Equal(Dressed(Faces.His09, SkinLight.On, true), game.Draft);
    }

    // ---- between two computers, with every message written and read as it travels

    [Fact]
    public void A_guests_choice_reaches_the_server_and_everybody_sees_the_same_parts()
    {
        var rig = new Rig(_dir);
        rig.Join();
        var tab = rig.OpenBarber();
        Assert.Equal((true, true, true), (rig.Shown.Ready, rig.Shown.BandagesKept, rig.Shown.Bandages));
        tab.Bandage(false);
        tab.Keep();
        rig.Deliver();
        Assert.Equal((false, false, false), (rig.Shown.Unsaved, rig.Shown.Bandages, rig.World.Wraps));
        // the look is what Kiln saves and sends to every player
        Assert.Equal(Dressed(Faces.Hers with { Shape = rig.World.Current!.Shape }, SkinLight.On, false), rig.World.Current);
        tab.Close(false, Guid.Empty);
        rig.Live.Closed();

        rig.Server.Command(Player, "skinlight", "strong");
        rig.Server.Command(Player, "body", "off");
        tab = rig.OpenBarber();
        Assert.Equal((false, false), (rig.Shown.NewBody, rig.Shown.Bandages));
        tab.Switch(true, null);
        tab.Keep();
        rig.Deliver();
        Assert.Equal(Id(BodyPartSlot.Hands, SkinLight.Strong, true), rig.World.Current!.Part(BodyPartSlot.Hands));
        rig.Live.Dispose();
    }

    [Fact]
    public void The_creators_choice_is_handed_over_once_and_never_undoes_a_later_one()
    {
        var rig = new Rig(_dir);
        var me = rig.World.Key.Id;
        rig.Live.Remember(me, Choice.None with { Bandages = false });
        Assert.False(rig.Live.Pending(me)!.Bandages);
        rig.Join();
        Assert.Equal((false, null), (rig.World.Wraps, rig.Live.Pending(me)));
        Assert.Equal(Id(BodyPartSlot.Feet, SkinLight.On, true), rig.World.Current!.Part(BodyPartSlot.Feet));

        // a second offer, after a lost reply
        rig.Server.Command(Player, "bandages", "on");
        Assert.True(rig.Server.Answer(new Ask(9, [(me, Choice.None with { Bandages = false })]), Player).Taken);
        Assert.True(rig.World.Wraps);
        rig.Live.Dispose();
    }

    [Fact]
    public void A_server_with_1_1_0_gets_nothing_it_cannot_read_and_the_choice_waits()
    {
        var rig = new Rig(_dir, old: true);
        var me = rig.World.Key.Id;
        rig.Live.Remember(me, new Choice(false, true, null, SkinLight.Strong, false));
        rig.Join();                                                          // Travel fails on a message 1.1.0 couldn't read
        Assert.Equal((true, SkinLight.Strong, null), (rig.World.Switch, rig.World.Skin, rig.World.Wraps));
        Assert.Equal(Choice.None with { Bandages = false }, rig.Live.Pending(me));

        var tab = rig.OpenBarber();
        Assert.Equal((true, false, true), (rig.Shown.Ready, rig.Shown.BandagesKept, rig.Shown.Bandages));
        Assert.True(FigureTab.Build(Book, rig.Shown, null, tab).Rows.Single(r => r.Id == "bandages").Disabled);
        tab.Bandage(false);
        Assert.False(rig.Shown.Unsaved);
        tab.Slide(Book.Find("waist"), 25);
        tab.Keep();
        rig.Deliver();
        Assert.Equal((false, 25), (rig.Shown.Unsaved, rig.Shown.Values[Book.Find("waist")]));
        rig.Live.Dispose();

        // the next server knows them
        var next = new Rig(_dir, world: 2, character: me);
        next.Join();
        Assert.Equal((false, null), (next.World.Wraps, next.Live.Pending(me)));
        next.Live.Dispose();
    }

    [Fact]
    public void What_1_1_0_sends_and_reads_is_the_same_to_the_last_byte()
    {
        (string, long)[] values = [("feet", 5)];
        var me = Guid.NewGuid();
        // as 1.1.0 wrote it
        var choice = new NetWriter().Byte(1 | 4 | 2 << 3 | 3 << 5).ToArray();
        var has = new NetWriter().UInt32(7).Guid(me).Bool(true).VarUInt(1).String("feet").VarInt(5).Bool(true).Bool(false).String("no").ToArray();
        Assert.Equal(choice, Bytes(new Choice(true, true, false, SkinLight.Strong).Encode));
        Assert.Equal(has, Bytes(new Has(7, me, true, values, true, false, "no").Encode));
        var r = new NetReader([.. has, 0, 0, 0]);
        Assert.Null(Has.Decode(ref r).Bandages);

        // the server says how they are only to somebody who asked as one that knows them
        var (server, world, _) = Server(Faces.Hers);
        Assert.Null(server.Answer(new Ask(7, []), Player).Bandages);
        Assert.True(server.Answer(new Ask(7 | Limits.KnowsBandages, []), Player).Bandages);
        Assert.Null(server.Answer(new Wear(8, world.Key.Id, Choice.None, null), Player).Bandages);
        Assert.Equal(8 | Limits.KnowsBandages, server.Answer(new Wear(8 | Limits.KnowsBandages, world.Key.Id, Choice.None, null), Player).Request);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(true)]
    [InlineData(false)]
    public void Bandages_arrive_as_they_were_sent(bool? bandages)
    {
        foreach (var light in new SkinLight?[] { null, SkinLight.On, SkinLight.Off, SkinLight.Strong })
            foreach (var body in new bool?[] { null, true, false })
            {
                var choice = new Choice(true, body, false, light, bandages);
                var ask = Travel(new Ask(1, [(Guid.NewGuid(), choice), (Guid.NewGuid(), Choice.None), (Guid.NewGuid(), choice)]));
                Assert.Equal([choice, Choice.None, choice], ask.Chosen.Select(c => c.Choice));
                Assert.Equal(choice, Travel(new Wear(1, Guid.NewGuid(), choice, [("feet", -5)])).Choice);
                Assert.Equal(bandages, Travel(new Has(1, Guid.NewGuid(), false, [("feet", -5)], true, true, "", bandages)).Bandages);
            }
        foreach (byte wrong in new byte[] { 0, 3, 255 })
            Assert.Throws<NetFormatException>(() => { var r = new NetReader([128, wrong]); Choice.Decode(ref r); });
        Assert.Throws<NetFormatException>(() =>
        {
            var r = new NetReader([.. Bytes(new Has(1, Guid.NewGuid(), false, [], true, true, "").Encode), 3]);
            Has.Decode(ref r);
        });
    }

    private static byte[] Bytes(Action<NetWriter> encode)
    {
        var w = new NetWriter();
        encode(w);
        return w.ToArray();
    }

    // The game transports whole words, so there can be zeros behind a message.
    private static T Travel<T>(T message) where T : INetMessage<T>
    {
        var bytes = Bytes(message.Encode);
        var r = new NetReader([.. bytes, .. new byte[(4 - bytes.Length % 4) % 4]]);
        return T.Decode(ref r);
    }

    private sealed class Rig : IEditorGame, IClientLink
    {
        private readonly Queue<Has> _inbox = [];
        private readonly bool _old;
        public readonly World World;
        public readonly ServerPart Server;
        public readonly LiveEditorGame Live;
        public TabState Shown { get; private set; } = null!;

        public Rig(string dir, uint world = 1, Guid? character = null, bool old = false)
        {
            _old = old;
            World = new World { Current = Faces.Hers, Key = new CharacterKey(1, character ?? Guid.NewGuid()) };
            Server = new ServerPart(Book, Body(), Faces.None, () => new(), World);
            ClientWorld = world;
            Live = new LiveEditorGame(Book, Server, this, dir);
        }

        public void Join()
        {
            Live.Step();
            Deliver();
        }

        public EditorSession OpenBarber()
        {
            Live.Begin(CharacterEditorMode.Barber, Guid.Empty);
            var session = new EditorSession(Book, this);
            session.Open(Where.Server, new());
            Deliver();
            return session;
        }

        public void Deliver()
        {
            for (var n = 0; n < 32 && _inbox.Count > 0; n++) Live.OnHas(Travel(_inbox.Dequeue()));
            Assert.Empty(_inbox);
        }

        // 1.1.0 throws at a choice above 127 and knows no answer about bandages
        private void Reply(IEnumerable<Choice> choices, Has has)
        {
            if (_old) Assert.All(choices, c => Assert.Single(Bytes(c.Encode)));
            _inbox.Enqueue(_old ? has with { Bandages = null } : has);
        }

        public bool Send(Ask ask) { ask = Travel(ask); Reply(ask.Chosen.Select(c => c.Choice), Server.Answer(ask, Player)); return true; }
        public bool Send(Wear wear) { wear = Travel(wear); Reply([wear.Choice], Server.Answer(wear, Player)); return true; }

        private uint ClientWorld { get; }
        public bool IsRemote => true;
        public bool IsHosting => false;
        public bool InGame => true;
        uint IClientLink.World => ClientWorld;
        public EntityId LocalPlayer => Player;
        public bool ReachesServer => true;
        public long Now => 10_000;
        public void Post(Action work) => work();
        public void Warn(string message) => Assert.Fail(message);
        public void Error(Exception error, string message) => throw new InvalidOperationException(message, error);
        public LookItemRef? WornPart(EntityId player, BodyPartSlot slot) => World.Current?.Part(slot);

        public CharacterLook? Draft { get; private set; } = Faces.Hers;
        public bool SetDraft(CharacterLook look) { Draft = look; return true; }
        public bool KilnKeepsDraft(Where where) => false;
        public bool Ask(Where where, Action<Known> answer) => Live.Ask(where, answer);
        public bool Wear(Where where, int[]? values, int[]? contours, int[]? face, Choice choice, Action<Known> answer) => Live.Wear(where, values, contours, face, choice, answer);
        public void Remember(Guid character, Choice choice) => Live.Remember(character, choice);
        public NewBody NewBody => Server.NewBody;
        public NewFace NewFace => Server.NewFace;
        public bool FigureShows => true;
        public void Show(TabState state) => Shown = state;
    }

    private sealed class World : IFigureWorld
    {
        public CharacterKey Key = new(1, Guid.NewGuid());
        public CharacterLook? Current;
        public int? Marked;
        public bool? Switch, FaceSwitch, Wraps;
        public SkinLight? Skin;
        public Func<CharacterLook, CharacterLook>? Edit;
        public bool Refuse;
        public int Writes;

        public CharacterKey Who(EntityId player) => Key;
        public CharacterLook? Look(EntityId player) => Current;
        public int? Figure(CharacterKey key) => Marked;
        public bool? Body(CharacterKey key) => Switch;
        public bool? Face(CharacterKey key) => FaceSwitch;
        public SkinLight? Light(CharacterKey key) => Skin;
        public bool? Bandages(CharacterKey key) => Wraps;

        public void Record(CharacterKey key, Choice choice)
        {
            if (choice.Figure) Marked = OldFigures.Embedded.Count;
            Switch = choice.NewBody ?? Switch;
            FaceSwitch = choice.NewFace ?? FaceSwitch;
            Skin = choice.Light ?? Skin;
            Wraps = choice.Bandages ?? Wraps;
        }

        public bool Set(EntityId player, CharacterLook look)
        {
            if (Refuse) return false;
            Current = Edit?.Invoke(look) ?? look;
            Writes++;
            return true;
        }
    }
}

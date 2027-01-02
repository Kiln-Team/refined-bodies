// SPDX-License-Identifier: MIT
using Kiln;
using RefinedBodies.Editor;
using RefinedBodies.Figure;
using RefinedBodies.Net;
using Limits = RefinedBodies.Net.Limits;

namespace RefinedBodies.Offline;

/// <summary>A guest's LiveEditorGame talking to a ServerPart over an in-memory link.</summary>
[Collection("words")]
public sealed class GuestTests : IDisposable
{
    private static readonly FigureBook Book = FigureBook.Embedded;
    private static readonly int Waist = Book.Find("waist");
    private static readonly LookItemRef Chest = new(77);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "rb-guest-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_refused_creator_choice_tells_the_guest_unlocks_the_barber_and_keeps_the_choice(bool openBeforeRefusal)
    {
        var rig = new Rig(_dir);
        var me = rig.World.Key.Id;
        rig.World.Current = new() { Shape = Book.With(BodyShape.Normal, With((Waist, -40))) };
        rig.World.CancelBody = true;
        rig.Live.Remember(me, Choice.None with { NewBody = true });

        EditorSession tab;
        if (openBeforeRefusal)
        {
            rig.Live.Step();
            tab = rig.OpenBarber();
            Assert.False(rig.Shown.Ready);
            Assert.Equal(Words.Of("note.loading"), rig.Shown.Note);
            rig.Deliver();
        }
        else
        {
            rig.Live.Step();
            rig.Deliver();
            var sentAfterJoin = rig.Client.Asks.Count;
            for (var i = 0; i < 4; i++)
            {
                rig.Client.Now += 1000;
                rig.Live.Step();
                rig.Deliver();
            }
            Assert.Equal(sentAfterJoin, rig.Client.Asks.Count);
            tab = rig.OpenBarber();
            rig.Deliver();
        }

        // The refusal was logged once, no retry loop remains, and the unaccepted choice was neither saved nor lost.
        Assert.Single(rig.Client.Warnings);
        Assert.Contains(Words.English("note.refused"), rig.Client.Warnings[0]);
        Assert.Null(rig.World.Switch);
        Assert.True(rig.Shown.Ready);
        Assert.False(rig.Shown.NewBody);
        Assert.False(rig.Shown.Unsaved);
        Assert.Equal(-40, rig.Shown.Values[Waist]);
        Assert.Contains(Words.Of("note.refused"), rig.Shown.Note);

        var sent = rig.Client.Asks.Count;
        for (var i = 0; i < 3; i++)
        {
            rig.Client.Now += 1000;
            rig.Live.Step();
            rig.Deliver();
        }
        Assert.Equal(sent, rig.Client.Asks.Count);

        // The barber works again for edits the server allows.
        tab.Slide(Waist, 25);
        tab.Keep();
        rig.Deliver();
        Assert.True(rig.Shown.Ready);
        Assert.False(rig.Shown.Unsaved);
        Assert.Equal(25, rig.Shown.Values[Waist]);
        Assert.Empty(rig.Shown.Note);
        tab.Close(false, Guid.Empty);
        rig.Live.Closed();

        // Reopening on the same connection doesn't repeat the join refusal.
        tab = rig.OpenBarber();
        rig.Deliver();
        Assert.True(rig.Shown.Ready);
        Assert.Empty(rig.Shown.Note);
        tab.Close(false, Guid.Empty);
        rig.Live.Closed();

        // The unaccepted choice is still persisted on disk and succeeds on a later server that allows it.
        rig.Live.Dispose();
        var next = new Rig(_dir, world: 2, character: me);
        next.Live.Step();
        next.Deliver();
        Assert.True(next.World.Switch);
        Assert.Equal(Chest, next.World.Current!.Part(BodyPartSlot.Chest));
        Assert.Empty(next.Client.Warnings);
        next.Live.Dispose();

        // Once accepted, the choice is no longer re-offered on a third server.
        var third = new Rig(_dir, world: 3, character: me);
        third.Live.Step();
        third.Deliver();
        Assert.Null(third.World.Switch);
        third.Live.Dispose();
    }

    [Fact]
    public void A_join_refusal_does_not_leak_to_the_next_connection()
    {
        var rig = new Rig(_dir);
        var me = rig.World.Key.Id;
        rig.World.CancelBody = true;
        rig.Live.Remember(me, Choice.None with { NewBody = true });

        rig.Live.Step();
        rig.Deliver();
        Assert.Single(rig.Client.Warnings);

        // Leave before ever opening the barber, then join a server that accepts the choice.
        rig.World.CancelBody = false;
        rig.Client.World = 2;
        rig.Live.Step();
        rig.Deliver();
        Assert.True(rig.World.Switch);
        var tab = rig.OpenBarber();
        rig.Deliver();
        Assert.True(rig.Shown.Ready);
        Assert.True(rig.Shown.NewBody);
        Assert.Empty(rig.Shown.Note);
        tab.Close(false, Guid.Empty);
        rig.Live.Dispose();
    }

    [Fact]
    public void A_new_barber_preset_for_a_guest_previews_the_worn_skin_light()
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

        var rig = new Rig(_dir, body: body, face: face) { KeepsDraft = true };
        var player = new EntityId(1);
        rig.World.Current = Faces.His;
        rig.Live.Step();
        rig.Deliver();
        Assert.Equal((At(chest, SkinLight.On), At(Faces.Him, SkinLight.On)),
            (rig.World.Current!.Part(BodyPartSlot.Chest), rig.World.Current.Part(BodyPartSlot.Head)));

        foreach (var (word, light) in new[] { ("strong", SkinLight.Strong), ("off", SkinLight.Off), ("on", SkinLight.On) })
        {
            var (values, choice) = FigureCommand.Read(Book, BodyType.Male, rig.Server.Read(player)!.Values, "skinlight", word);
            Assert.True(rig.Server.Put(player, values, choice));
            rig.Draft = Faces.His;
            var tab = rig.OpenBarber();
            rig.Deliver();

            rig.Draft = Faces.His09;
            tab.Follow();
            Assert.Equal((At(chest, light), At(feet, light), At(Faces.Him09, light)),
                (rig.Draft!.Part(BodyPartSlot.Chest), rig.Draft.Part(BodyPartSlot.Feet), rig.Draft.Part(BodyPartSlot.Head)));

            tab.Close(false, Guid.Empty);
            rig.Live.Closed();
        }

        // Face-only (detailed body off) still reads the worn light from the head, and another mod's chest falls through to feet.
        Assert.True(rig.Server.Put(player, null, new Choice(false, false, true, SkinLight.Strong)));
        Assert.Null(rig.World.Current!.Part(BodyPartSlot.Chest));
        Assert.Equal(At(Faces.Him, SkinLight.Strong), rig.World.Current.Part(BodyPartSlot.Head));
        rig.Draft = Faces.His;
        var headOnly = rig.OpenBarber();
        rig.Deliver();
        rig.Draft = Faces.His09;
        headOnly.Follow();
        Assert.Equal(((LookItemRef?)null, At(Faces.Him09, SkinLight.Strong)),
            (rig.Draft!.Part(BodyPartSlot.Chest), rig.Draft.Part(BodyPartSlot.Head)));
        headOnly.Switch(true, null);
        Assert.Equal(At(chest, SkinLight.Strong), rig.Draft.Part(BodyPartSlot.Chest));

        // Keeping both off mid-visit preserves the visit's light if the player switches detail back on before leaving.
        headOnly.Switch(false, false);
        headOnly.Keep();
        rig.Deliver();
        Assert.Empty(rig.World.Current!.Parts);
        headOnly.Switch(true, true);
        Assert.Equal((At(chest, SkinLight.Strong), At(Faces.Him09, SkinLight.Strong)),
            (rig.Draft.Part(BodyPartSlot.Chest), rig.Draft.Part(BodyPartSlot.Head)));
        headOnly.Close(false, Guid.Empty);
        rig.Live.Closed();

        // Another mod's part in chest does not hide the worn light on feet.
        rig.World.Current = Faces.His.WithPart(BodyPartSlot.Chest, new(900));
        Assert.True(rig.Server.Put(player, null, new Choice(false, true, false, SkinLight.Off)));
        rig.Draft = Faces.His;
        var foreignChest = rig.OpenBarber();
        rig.Deliver();
        rig.Draft = Faces.His09;
        foreignChest.Follow();
        Assert.Equal((At(chest, SkinLight.Off), At(feet, SkinLight.Off), (LookItemRef?)null),
            (rig.Draft!.Part(BodyPartSlot.Chest), rig.Draft.Part(BodyPartSlot.Feet), rig.Draft.Part(BodyPartSlot.Head)));
        foreignChest.Close(false, Guid.Empty);
        rig.Live.Dispose();
    }

    [Fact]
    public void A_guests_keep_carries_the_contours_to_the_server_and_back()
    {
        var rig = new Rig(_dir);
        rig.Live.Step();
        rig.Deliver();
        var tab = rig.OpenBarber();
        rig.Deliver();

        tab.SlideContour(ContourBook.GluteSize, -45);
        tab.Keep();
        rig.Deliver();
        Assert.False(rig.Shown.Unsaved);
        Assert.Equal(-45, rig.Shown.Contours![ContourBook.GluteSize]);
        Assert.Equal(-45, ContourBook.Values(rig.World.Current!.Shape)[ContourBook.GluteSize]);
        tab.Close(false, Guid.Empty);
        rig.Live.Dispose();
    }

    [Fact]
    public void A_guest_and_a_server_that_both_know_the_six_lower_sliders_exchange_all_of_them()
    {
        var rig = new Rig(_dir);
        rig.Live.Step();
        rig.Deliver();
        var tab = rig.OpenBarber();
        rig.Deliver();
        Assert.True(rig.Shown.LowerKept);
        tab.PickSculpt(5);
        tab.SlideContour(ContourBook.GluteSeparation, -35);
        tab.Keep();
        rig.Deliver();
        int[] wanted = [.. SculptBook.Embedded.For(BodyType.Female)[5].Values];
        wanted[ContourBook.GluteSeparation] = -35;
        Assert.Equal((false, ""), (rig.Shown.Unsaved, rig.Shown.Note));
        Assert.Equal(wanted, rig.Shown.Contours);
        Assert.Equal(wanted, ContourBook.Values(rig.World.Current!.Shape));
        Assert.Equal(62, rig.Client.Wears.Single().Values!.Count);          // and the face with them
        rig.Live.Dispose();
    }

    /// <summary>1.1.0 and the first 1.1.1 refuse a request with a name they don't know, whole.</summary>
    [Fact]
    public void A_server_from_before_the_six_lower_sliders_is_sent_only_what_it_knows()
    {
        var rig = new Rig(_dir, old: true);
        var saved = ContourBook.Zero();
        (saved[ContourBook.GluteSize], saved[ContourBook.HipWidth]) = (20, 45);
        rig.World.Current = new() { Shape = ContourBook.With(BodyShape.Normal, saved, _ => []) };
        rig.Draft = rig.World.Current;
        rig.KeepsDraft = true;
        rig.Live.Step();
        rig.Deliver();
        var tab = rig.OpenBarber();
        rig.Deliver();
        Assert.Equal((true, false, 45), (rig.Shown.Ready, rig.Shown.LowerKept, rig.Shown.Contours[ContourBook.HipWidth]));
        tab.SlideContour(ContourBook.GluteLift, 50);
        Assert.False(rig.Shown.Unsaved);
        tab.SlideContour(ContourBook.GluteSize, 60);
        tab.SlideContour(ContourBook.BreastSize, 30);
        tab.Keep();
        rig.Deliver();
        Assert.Equal((false, "", 60, 30), (rig.Shown.Unsaved, rig.Shown.Note, rig.Shown.Contours[ContourBook.GluteSize], rig.Shown.Contours[ContourBook.BreastSize]));
        Assert.Equal(23, rig.Client.Wears.Single().Values!.Count);
        Assert.Empty(rig.Client.Warnings);
        tab.Close(false, Guid.Empty);
        rig.Live.Closed();

        // the next server is a new one
        rig.Client.World = 2;
        rig.Old = false;
        rig.Live.Step();
        rig.Deliver();
        rig.OpenBarber();
        rig.Deliver();
        Assert.True(rig.Shown.LowerKept);
        rig.Live.Dispose();
    }

    [Fact]
    public void A_guest_from_before_the_six_lower_sliders_gets_what_it_can_read_and_leaves_the_others_alone()
    {
        var rig = new Rig(_dir);
        var me = rig.World.Key.Id;
        var saved = ContourBook.Zero();
        foreach (var part in ContourBook.LowerParts) saved[part] = 5 * part;
        rig.World.Current = new() { Shape = ContourBook.With(BodyShape.Normal, saved, _ => []) };
        foreach (var request in new[] { 7u, 7 | Limits.KnowsBandages })
            Assert.Equal(["scrotum", "glutes"], rig.Server.Answer(new Ask(request, []), new(1)).Values.Select(v => v.Part).TakeLast(2));
        Assert.Equal("hipWidth", rig.Server.Answer(new Ask(7 | Limits.KnowsLower, []), new(1)).Values[^1].Part);

        saved[ContourBook.GluteSize] = -50;
        var answer = rig.Server.Answer(new Wear(8, me, Choice.None with { Figure = true }, ServerPart.PackValues(Book, new int[Book.Parts.Count], saved, lower: false)), new(1));
        Assert.Equal(("", ("glutes", -50L)), (answer.Refused, answer.Values[^1]));
        Assert.Equal(saved, ContourBook.Values(rig.World.Current!.Shape));
        rig.Live.Dispose();
    }

    private static int[] Face(params (string Slider, int Value)[] set)
    {
        var values = FaceBook.Zero();
        foreach (var (slider, value) in set) values[FaceBook.FindWire(slider)] = value;
        return values;
    }

    [Fact]
    public void A_guest_s_face_goes_to_a_server_that_knows_it_and_comes_back_at_the_next_visit()
    {
        var rig = new Rig(_dir, face: Faces.Ours);
        rig.World.Current = Faces.Ours.Put(Faces.Hers, true, SkinLight.On);
        rig.Draft = rig.World.Current;
        rig.KeepsDraft = true;
        rig.Live.Step();
        rig.Deliver();
        var tab = rig.OpenBarber();
        rig.Deliver();
        Assert.Equal((true, true, false), (rig.Shown.Ready, rig.Shown.FaceKept, rig.Shown.Unsaved));
        tab.PickFace(3);
        tab.SlideFace(FaceBook.Find("earPoint"), 65);
        Assert.True(rig.Shown.Unsaved);
        tab.Keep();
        rig.Deliver();
        int[] wanted = [.. FacePicks.Embedded.For(BodyType.Female)[3].Values];
        wanted[FaceBook.Find("earPoint")] = 65;
        Assert.Equal((false, ""), (rig.Shown.Unsaved, rig.Shown.Note));
        Assert.Equal(wanted, rig.Shown.Face);
        Assert.Equal(wanted, FaceBook.Values(rig.World.Current!.Shape));
        tab.Close(false, Guid.Empty);
        rig.Live.Closed();
        rig.OpenBarber();
        rig.Deliver();
        Assert.Equal(wanted, rig.Shown.Face);
        rig.Live.Dispose();
    }

    /// <summary>1.1.0 and 1.1.1 without the face refuse a request with a name they don't know, whole.</summary>
    [Fact]
    public void A_server_from_before_the_face_is_sent_nothing_of_it_and_keeps_all_else()
    {
        var rig = new Rig(_dir, face: Faces.Ours) { NoFace = true };
        var mine = Face(("noseLength", 30), ("jawWidth", -20));
        rig.World.Current = Faces.Ours.Put(Faces.Hers, true, SkinLight.On) with { Shape = FaceBook.With(BodyShape.Normal, mine) };
        rig.Draft = rig.World.Current;
        rig.KeepsDraft = true;
        rig.Live.Step();
        rig.Deliver();
        var tab = rig.OpenBarber();
        rig.Deliver();
        Assert.Equal((true, true, false), (rig.Shown.Ready, rig.Shown.LowerKept, rig.Shown.FaceKept));
        tab.SlideFace(FaceBook.Find("noseLength"), 90);
        tab.PickFace(3);
        Assert.False(rig.Shown.Unsaved);
        tab.SlideContour(ContourBook.HipWidth, 40);
        tab.Keep();
        rig.Deliver();
        Assert.Equal((false, "", 40), (rig.Shown.Unsaved, rig.Shown.Note, rig.Shown.Contours[ContourBook.HipWidth]));
        Assert.Equal(28, rig.Client.Wears.Single().Values!.Count);
        Assert.Equal(mine, FaceBook.Values(rig.World.Current!.Shape));                 // what the character has of a face stays
        Assert.Equal(mine, FaceBook.Values(rig.Draft!.Shape));
        Assert.Empty(rig.Client.Warnings);
        tab.Close(false, Guid.Empty);
        rig.Live.Closed();

        // the next server is a new one
        rig.Client.World = 2;
        rig.NoFace = false;
        rig.Live.Step();
        rig.Deliver();
        rig.OpenBarber();
        rig.Deliver();
        Assert.True(rig.Shown.FaceKept);
        Assert.Equal(mine, rig.Shown.Face);
        rig.Live.Dispose();
    }

    private static int[] With(params (int Part, int Value)[] set)
    {
        var values = new int[Book.Parts.Count];
        foreach (var (part, value) in set) values[part] = value;
        return values;
    }

    private sealed class Rig : IEditorGame
    {
        private static readonly EntityId Player = new(1);
        private readonly Queue<Has> _inbox = [];
        private readonly ServerSettings _settings = new();
        public readonly FakeWorld World;
        public readonly ServerPart Server;
        public readonly FakeClient Client;
        public readonly LiveEditorGame Live;
        public TabState Shown { get; private set; } = null!;
        /// <summary>The server is one that doesn't know the last two bits, and so neither the five names nor the face's.</summary>
        public bool Old;
        /// <summary>The server knows all but the face.</summary>
        public bool NoFace;
        private uint Seen(uint request) => request & ~((Old ? Limits.KnowsLower : 0) | (Old || NoFace ? Limits.KnowsFace : 0));

        public Rig(string dir, uint world = 1, Guid? character = null, NewBody? body = null, NewFace? face = null, bool old = false)
        {
            Old = old;
            World = new FakeWorld(character ?? Guid.NewGuid());
            NewBody = body ?? new NewBody(() => [(BodyPartSlot.Chest, Chest, SkinLight.On)]);
            NewFace = face ?? Faces.None;
            Server = new ServerPart(Book, NewBody, NewFace, () => _settings, World);
            Client = new FakeClient(world, Player,
                ask => _inbox.Enqueue(Server.Answer(ask with { Request = Seen(ask.Request) }, Player) with { Request = ask.Request }),
                wear =>
                {
                    if (Old && wear.Values is not null) Assert.DoesNotContain(wear.Values, v => ContourBook.FindWire(v.Part) is >= 0 and var i && ContourBook.Parts[i].Since111);
                    if ((Old || NoFace) && wear.Values is not null) Assert.DoesNotContain(wear.Values, v => FaceBook.FindWire(v.Part) >= 0);
                    _inbox.Enqueue(Server.Answer(wear with { Request = Seen(wear.Request) }, Player) with { Request = wear.Request });
                },
                (_, slot) => World.Current?.Part(slot));
            Live = new LiveEditorGame(Book, Server, Client, dir);
        }

        public EditorSession OpenBarber()
        {
            Live.Begin(CharacterEditorMode.Barber, Guid.Empty);
            var session = new EditorSession(Book, this);
            session.Open(Where.Server, _settings);
            return session;
        }

        public void Deliver()
        {
            for (var n = 0; n < 32 && _inbox.Count > 0; n++) Live.OnHas(_inbox.Dequeue());
            Assert.Empty(_inbox);
        }

        public bool KeepsDraft;
        public CharacterLook? Draft { get; set; } = new();
        public bool SetDraft(CharacterLook look) { Draft = look; return true; }
        public bool KilnKeepsDraft(Where where) => KeepsDraft && where != Where.Closed;
        public bool Ask(Where where, Action<Known> answer) => Live.Ask(where, answer);
        public bool Wear(Where where, int[]? values, int[]? contours, int[]? face, Choice choice, Action<Known> answer) => Live.Wear(where, values, contours, face, choice, answer);
        public void Remember(Guid character, Choice choice) => Live.Remember(character, choice);
        public NewBody NewBody { get; }
        public NewFace NewFace { get; }
        public bool FigureShows => true;
        public void Show(TabState state) => Shown = state;
    }

    private sealed class FakeClient(uint world, EntityId player, Action<Ask> onAsk, Action<Wear> onWear,
        Func<EntityId, BodyPartSlot, LookItemRef?>? worn = null) : IClientLink
    {
        public bool IsRemote => true;
        public bool IsHosting => false;
        public bool InGame => true;
        public uint World { get; set; } = world;
        public EntityId LocalPlayer => player;
        public bool ReachesServer => true;
        public long Now { get; set; } = 10_000;
        public List<Ask> Asks { get; } = [];
        public List<Wear> Wears { get; } = [];
        public List<string> Warnings { get; } = [];

        public bool Send(Ask ask)
        {
            Asks.Add(ask);
            onAsk(ask);
            return true;
        }

        public bool Send(Wear wear)
        {
            Wears.Add(wear);
            onWear(wear);
            return true;
        }

        public void Post(Action work) => work();
        public void Warn(string message) => Warnings.Add(message);
        public void Error(Exception error, string message) => throw new InvalidOperationException(message, error);
        public LookItemRef? WornPart(EntityId who, BodyPartSlot slot) => worn?.Invoke(who, slot);
    }

    private sealed class FakeWorld(Guid id) : IFigureWorld
    {
        public CharacterKey Key = new(1, id);
        public CharacterLook? Current = new();
        public readonly Dictionary<CharacterKey, int> Marked = [];
        public bool? Switch, FaceSwitch;
        public SkinLight? Skin;
        public bool CancelBody;

        public CharacterKey Who(EntityId player) => Key;
        public CharacterLook? Look(EntityId player) => Current;
        public int? Figure(CharacterKey key) => Marked.TryGetValue(key, out var known) ? known : null;
        public bool? Body(CharacterKey key) => Switch;
        public bool? Face(CharacterKey key) => FaceSwitch;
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
            if (CancelBody && look.Part(BodyPartSlot.Chest) == Chest) return false;
            Current = look;
            return true;
        }
    }
}

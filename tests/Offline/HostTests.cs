// SPDX-License-Identifier: MIT
using Kiln;
using RefinedBodies.Editor;
using RefinedBodies.Figure;
using RefinedBodies.Net;

namespace RefinedBodies.Offline;

/// <summary>A host's LiveEditorGame talking to its local ServerPart through queued tick work.</summary>
[Collection("words")]
public sealed class HostTests : IDisposable
{
    private static readonly FigureBook Book = FigureBook.Embedded;
    private static readonly int Waist = Book.Find("waist");
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "rb-host-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_unreadable_tick_during_host_keep_reports_failure_does_not_replay_and_recovers_on_refresh(bool kilnKeepsDraft)
    {
        var rig = new Rig(_dir) { KeepsDraft = kilnKeepsDraft };
        rig.Live.Step();
        var tab = rig.OpenBarber();
        rig.RunPosted();
        Assert.True(rig.Shown.Ready);
        Assert.Equal(0, rig.Shown.Values[Waist]);

        tab.Slide(Waist, -40);
        tab.Keep();
        Assert.False(rig.Shown.Ready);

        // CharacterSetup is temporarily absent when the posted Keep runs, then readable again next tick.
        var saved = rig.World.Current;
        rig.World.Current = null;
        rig.RunPosted();
        rig.World.Current = saved;

        Assert.False(rig.Shown.Ready);
        Assert.Contains(Words.Of("note.noReply"), rig.Shown.Note);
        Assert.Single(rig.Client.Warnings);
        Assert.Equal(0, rig.World.Writes);

        // Time passes with the character readable again: a missed Keep must never replay automatically.
        for (var i = 0; i < 6; i++)
        {
            rig.Client.Now += 2000;
            rig.Live.Step();
            rig.RunPosted();
        }
        Assert.Equal(0, rig.World.Writes);
        Assert.Equal(0, Book.Values(rig.World.Current!.Shape)[Waist]);

        // Leaving Figure and returning to it reloads the character and unlocks sliders and Keep on the same screen.
        tab.Refresh();
        rig.RunPosted();
        Assert.True(rig.Shown.Ready);
        Assert.Empty(rig.Shown.Note);
        Assert.Equal(0, rig.Shown.Values[Waist]);

        // Trying Keep again on the same barber screen now succeeds.
        tab.Slide(Waist, -40);
        tab.Keep();
        rig.RunPosted();
        Assert.True(rig.Shown.Ready);
        Assert.False(rig.Shown.Unsaved);
        Assert.Empty(rig.Shown.Note);
        Assert.Equal(-40, rig.Shown.Values[Waist]);
        Assert.Equal(-40, Book.Values(rig.World.Current!.Shape)[Waist]);
        Assert.Equal(1, rig.World.Writes);
        tab.Close(false, Guid.Empty);
        rig.Live.Closed();
        rig.Live.Dispose();
    }

    [Fact]
    public void An_unreadable_read_after_a_written_host_keep_does_not_replay_the_write()
    {
        var rig = new Rig(_dir);
        rig.Live.Step();
        var tab = rig.OpenBarber();
        rig.RunPosted();

        tab.Slide(Waist, -40);
        tab.Keep();
        rig.World.HideAfterSet = true;
        rig.RunPosted();
        rig.World.Hidden = false;

        Assert.False(rig.Shown.Ready);
        Assert.Contains(Words.Of("note.noReply"), rig.Shown.Note);
        Assert.Single(rig.Client.Warnings);
        Assert.Equal(1, rig.World.Writes);

        for (var i = 0; i < 6; i++)
        {
            rig.Client.Now += 2000;
            rig.Live.Step();
            rig.RunPosted();
        }
        Assert.Equal(1, rig.World.Writes);

        tab.Refresh();
        rig.RunPosted();
        Assert.True(rig.Shown.Ready);
        Assert.False(rig.Shown.Unsaved);
        Assert.Empty(rig.Shown.Note);
        Assert.Equal(-40, rig.Shown.Values[Waist]);
        Assert.Equal(1, rig.World.Writes);
        tab.Close(false, Guid.Empty);
        rig.Live.Closed();
        rig.Live.Dispose();
    }

    [Fact]
    public void A_stalled_host_keep_times_out_recovers_on_refresh_and_ignores_a_late_callback()
    {
        var rig = new Rig(_dir);
        rig.Live.Step();
        var tab = rig.OpenBarber();
        rig.RunPosted();

        tab.Slide(Waist, -40);
        tab.Keep();
        Assert.False(rig.Shown.Ready);
        Assert.Empty(rig.Shown.Note);

        // Before the 5s deadline it is still waiting.
        rig.Client.Now += 4999;
        rig.Live.Step();
        Assert.False(rig.Shown.Ready);
        Assert.Empty(rig.Shown.Note);

        // At 5s it reports no reply and never replays the write.
        rig.Client.Now += 1;
        rig.Live.Step();
        Assert.False(rig.Shown.Ready);
        Assert.Contains(Words.Of("note.noReply"), rig.Shown.Note);

        var stalled = rig.Client.Posted.Dequeue();
        rig.Client.Now += 10_000;
        rig.Live.Step();
        Assert.Empty(rig.Client.Posted);
        Assert.Equal(0, rig.World.Writes);

        // Refresh unlocks the tab without waiting for the stalled work.
        tab.Refresh();
        rig.RunPosted();
        Assert.True(rig.Shown.Ready);
        Assert.Empty(rig.Shown.Note);

        // A late callback from the timed-out Keep cannot lock or overwrite the tab.
        tab.Slide(Waist, 25);
        stalled();
        Assert.True(rig.Shown.Ready);
        Assert.True(rig.Shown.Unsaved);
        Assert.Equal(25, rig.Shown.Values[Waist]);
        tab.Close(false, Guid.Empty);
        rig.Live.Closed();
        rig.Live.Dispose();
    }

    [Fact]
    public void A_refused_host_keep_with_a_readable_look_warns_and_keeps_edits_ready()
    {
        var rig = new Rig(_dir);
        rig.Live.Step();
        var tab = rig.OpenBarber();
        rig.RunPosted();

        rig.World.Refuse = true;
        tab.Slide(Waist, -40);
        tab.Keep();
        rig.RunPosted();

        Assert.True(rig.Shown.Ready);
        Assert.True(rig.Shown.Unsaved);
        Assert.Equal(-40, rig.Shown.Values[Waist]);
        Assert.Contains(Words.Of("note.otherMod"), rig.Shown.Note);
        Assert.Single(rig.Client.Warnings);
        Assert.Contains("refused", rig.Client.Warnings[0]);

        rig.World.Refuse = false;
        tab.Keep();
        rig.RunPosted();
        Assert.True(rig.Shown.Ready);
        Assert.False(rig.Shown.Unsaved);
        Assert.Empty(rig.Shown.Note);
        Assert.Equal(-40, Book.Values(rig.World.Current!.Shape)[Waist]);
        tab.Close(false, Guid.Empty);
        rig.Live.Closed();
        rig.Live.Dispose();
    }

    [Fact]
    public void Apply_on_close_still_saves_after_closed_clears_tab_state()
    {
        var rig = new Rig(_dir);
        rig.Live.Step();
        var tab = rig.OpenBarber();
        rig.RunPosted();

        tab.Slide(Waist, -40);
        tab.Close(true, Guid.Empty);
        rig.Live.Closed();
        rig.RunPosted();

        Assert.Equal(-40, Book.Values(rig.World.Current!.Shape)[Waist]);
        Assert.Equal(1, rig.World.Writes);
        rig.Live.Dispose();
    }

    [Fact]
    public void A_host_keep_writes_the_contours()
    {
        var rig = new Rig(_dir);
        rig.Live.Step();
        var tab = rig.OpenBarber();
        rig.RunPosted();

        tab.SlideContour(ContourBook.GluteSize, 35);
        tab.Keep();
        rig.RunPosted();
        Assert.False(rig.Shown.Unsaved);
        Assert.Equal(35, rig.Shown.Contours![ContourBook.GluteSize]);
        Assert.Equal(35, ContourBook.Values(rig.World.Current!.Shape)[ContourBook.GluteSize]);
        tab.Close(false, Guid.Empty);
        rig.Live.Closed();
        rig.Live.Dispose();
    }

    private sealed class Rig : IEditorGame
    {
        private static readonly EntityId Player = new(1);
        private readonly ServerSettings _settings = new();
        public readonly FakeWorld World;
        public readonly ServerPart Server;
        public readonly FakeClient Client;
        public readonly LiveEditorGame Live;
        public TabState Shown { get; private set; } = null!;

        public Rig(string dir, uint world = 1, Guid? character = null)
        {
            World = new FakeWorld(character ?? Guid.NewGuid());
            NewBody = new NewBody(() => []);
            Server = new ServerPart(Book, NewBody, Faces.None, () => _settings, World);
            Client = new FakeClient(world, Player);
            Live = new LiveEditorGame(Book, Server, Client, dir);
        }

        public EditorSession OpenBarber()
        {
            Live.Begin(CharacterEditorMode.Barber, Guid.Empty);
            var session = new EditorSession(Book, this);
            session.Open(Where.OwnWorld, _settings);
            return session;
        }

        public void RunPosted()
        {
            for (var n = 0; n < 32 && Client.Posted.Count > 0; n++) Client.Posted.Dequeue()();
            Assert.Empty(Client.Posted);
        }

        public bool KeepsDraft;
        public CharacterLook? Draft { get; set; } = new();
        public bool SetDraft(CharacterLook look) { Draft = look; return true; }
        public bool KilnKeepsDraft(Where where) => KeepsDraft;
        public bool Ask(Where where, Action<Known> answer) => Live.Ask(where, answer);
        public bool Wear(Where where, int[]? values, int[]? contours, int[]? face, Choice choice, Action<Known> answer) => Live.Wear(where, values, contours, face, choice, answer);
        public void Remember(Guid character, Choice choice) => Live.Remember(character, choice);
        public NewBody NewBody { get; }
        public NewFace NewFace => Faces.None;
        public bool FigureShows => true;
        public void Show(TabState state) => Shown = state;
    }

    private sealed class FakeClient(uint world, EntityId player) : IClientLink
    {
        public bool IsRemote => false;
        public bool IsHosting => true;
        public bool InGame => true;
        public uint World { get; set; } = world;
        public EntityId LocalPlayer => player;
        public bool ReachesServer => false;
        public long Now { get; set; } = 10_000;
        public Queue<Action> Posted { get; } = [];
        public List<string> Warnings { get; } = [];

        public bool Send(Ask ask) => false;
        public bool Send(Wear wear) => false;
        public void Post(Action work) => Posted.Enqueue(work);
        public void Warn(string message) => Warnings.Add(message);
        public void Error(Exception error, string message) => throw new InvalidOperationException(message, error);
    }

    private sealed class FakeWorld(Guid id) : IFigureWorld
    {
        public CharacterKey Key = new(1, id);
        public CharacterLook? Current = new();
        public readonly Dictionary<CharacterKey, int> Marked = [];
        public bool? Switch, FaceSwitch;
        public SkinLight? Skin;
        public bool Refuse, HideAfterSet, Hidden;
        public int Writes;

        public CharacterKey Who(EntityId player) => Key;
        public CharacterLook? Look(EntityId player) => Hidden ? null : Current;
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
            if (Refuse) return false;
            Current = look;
            Writes++;
            if (HideAfterSet) Hidden = true;
            return true;
        }
    }
}

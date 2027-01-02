// SPDX-License-Identifier: MIT
using Kiln;
using Kiln.TestKit;
using RefinedBodies.Editor;
using RefinedBodies.Figure;
using RefinedBodies.Net;

namespace RefinedBodies.Offline;

/// <summary>Pending creator choices in chosen-bodies.json: damaged entries and unreadable files.</summary>
public sealed class PendingChoicesTests
{
    private static readonly FigureBook Book = FigureBook.Embedded;
    private static readonly EntityId Player = new(1);
    private static readonly LookItemRef Chest = new(77);

    [Fact]
    public void A_bad_entry_does_not_lose_other_characters_pending_choices()
    {
        Guid first = Guid.NewGuid(), second = Guid.NewGuid(), third = Guid.NewGuid();
        using var kiln = new KilnHarness();
        var (mod, file, server, world) = Setup(kiln, $$$"""{"{{{first}}}":false,"{{{second}}}":{"NewFace":"bad"}}""");

        using (var game = new LiveEditorGame(Book, mod.Context, server, null!))
        {
            game.Remember(third, Choice.None with { NewFace = false });
            world.Reset(first, new CharacterLook());
            Assert.True(game.TransferLocal(Player, first));
            Assert.False(world.BodySwitch);
            Assert.Null(world.Current!.Part(BodyPartSlot.Chest));
        }

        // The third choice stayed in the file too, and works after a restart.
        using (var again = new LiveEditorGame(Book, mod.Context, server, null!))
        {
            world.Reset(third, Faces.Hers);
            Assert.True(again.TransferLocal(Player, third));
            Assert.False(world.FaceSwitch);
            Assert.Null(world.Current!.Part(BodyPartSlot.Head));
        }

        Assert.Single(kiln.FindLogs("chosen-bodies.json", mod.Id));
        Assert.Equal("{}", File.ReadAllText(file));
    }

    [Fact]
    public void Bad_keys_and_values_are_skipped_while_valid_entries_stay()
    {
        Guid goodOld = Guid.NewGuid(), goodNew = Guid.NewGuid();
        using var kiln = new KilnHarness();
        var (mod, _, server, world) = Setup(kiln, $$"""
            {
              "not-a-guid": false,
              "{{Guid.Empty}}": true,
              "{{Guid.NewGuid()}}": null,
              "{{Guid.NewGuid()}}": 123,
              "{{Guid.NewGuid()}}": {"Figure":false,"NewBody":false,"NewFace":null,"Light":99},
              "{{goodOld}}": true,
              "{{goodNew}}": {"Figure":true,"NewBody":false,"NewFace":true,"Light":2}
            }
            """);

        using var game = new LiveEditorGame(Book, mod.Context, server, null!);
        world.Reset(goodOld, new CharacterLook());
        Assert.True(game.TransferLocal(Player, goodOld));
        Assert.True(world.BodySwitch);
        Assert.Equal(Chest, world.Current!.Part(BodyPartSlot.Chest));

        world.Reset(goodNew, Faces.Hers);
        Assert.True(game.TransferLocal(Player, goodNew));
        Assert.Equal((true, false, true, SkinLight.Strong), (world.Marked.ContainsKey(world.Key), world.BodySwitch, world.FaceSwitch, world.Skin));
        Assert.Single(kiln.FindLogs("chosen-bodies.json", mod.Id));
    }

    [Theory]
    [InlineData("""{"broken":""")]
    [InlineData("[]")]
    [InlineData("null")]
    public void An_unreadable_file_stays_as_it_is_and_the_choices_of_the_session_still_work(string broken)
    {
        var third = Guid.NewGuid();
        using var kiln = new KilnHarness();
        var (mod, file, server, world) = Setup(kiln, broken);

        using (var game = new LiveEditorGame(Book, mod.Context, server, null!))
        {
            game.Remember(third, Choice.None with { NewFace = false });
            Assert.Equal(broken, File.ReadAllText(file));

            world.Reset(third, Faces.Hers);
            Assert.True(game.TransferLocal(Player, third));
            Assert.False(world.FaceSwitch);
            Assert.Equal(broken, File.ReadAllText(file));
        }

        Assert.Single(kiln.FindLogs("chosen-bodies.json", mod.Id));
    }

    [Fact]
    public void A_joined_server_gets_the_good_entry_and_the_others_stay_in_the_file()
    {
        var dir = Path.Combine(Path.GetTempPath(), "rb-pending-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var file = Path.Combine(dir, "chosen-bodies.json");
            Guid first = Guid.NewGuid(), second = Guid.NewGuid(), third = Guid.NewGuid();
            File.WriteAllText(file, $$$"""{"{{{first}}}":false,"{{{second}}}":{"NewFace":"bad"}}""");

            var world = new World();
            var server = new ServerPart(Book, new NewBody(() => [(BodyPartSlot.Chest, Chest, SkinLight.On)]), Faces.Ours, () => new ServerSettings(), world);
            var client = new RemoteLink();
            using (var game = new LiveEditorGame(Book, server, client, dir))
            {
                game.Remember(third, Choice.None with { NewFace = false });
                Assert.Equal((false, false, null), (game.Pending(first)?.NewBody, game.Pending(third)?.NewFace, game.Pending(Guid.NewGuid())));
                world.Reset(first, new CharacterLook());
                game.Step();
                while (client.Asks.TryDequeue(out var ask)) game.OnHas(server.Answer(ask, Player));
                Assert.False(world.BodySwitch);
                Assert.Null(world.Current!.Part(BodyPartSlot.Chest));
                Assert.Null(game.Pending(first));       // that world has taken it
            }
            Assert.Contains(third.ToString(), File.ReadAllText(file));
            Assert.DoesNotContain(first.ToString(), File.ReadAllText(file));
            Assert.Single(client.Warnings);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    private sealed class RemoteLink : IClientLink
    {
        public Queue<Ask> Asks { get; } = [];
        public List<string> Warnings { get; } = [];
        public bool IsRemote => true;
        public bool IsHosting => false;
        public bool InGame => true;
        public uint World => 1;
        public EntityId LocalPlayer => Player;
        public bool ReachesServer => true;
        public long Now => 1000;
        public bool Send(Ask ask) { Asks.Enqueue(ask); return true; }
        public bool Send(Wear wear) => true;
        public void Post(Action work) => work();
        public void Warn(string message) => Warnings.Add(message);
        public void Error(Exception error, string message) => Warnings.Add(message);
    }

    private static (ModHandle Mod, string File, ServerPart Server, World World) Setup(KilnHarness kiln, string content)
    {
        var mod = kiln.Load<RefinedBodiesMod>();
        kiln.Step(3);
        Assert.True(mod.IsLoaded, mod.Error ?? kiln.DumpLogs());
        var file = Path.Combine(mod.Context.DataDirectory, "chosen-bodies.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
        var world = new World();
        var body = new NewBody(() => [(BodyPartSlot.Chest, Chest, SkinLight.On)]);
        return (mod, file, new ServerPart(Book, body, Faces.Ours, () => new ServerSettings(), world), world);
    }

    private sealed class World : IFigureWorld
    {
        public CharacterKey Key;
        public CharacterLook? Current = new();
        public readonly Dictionary<CharacterKey, int> Marked = [];
        public bool? BodySwitch, FaceSwitch;
        public SkinLight? Skin;

        public void Reset(Guid id, CharacterLook look)
        {
            Key = new CharacterKey(1, id);
            Current = look;
            BodySwitch = FaceSwitch = Wraps = null;
            Skin = null;
        }

        public CharacterKey Who(EntityId player) => Key;
        public CharacterLook? Look(EntityId player) => Current;
        public int? Figure(CharacterKey key) => Marked.TryGetValue(key, out var known) ? known : null;
        public bool? Body(CharacterKey key) => BodySwitch;
        public bool? Face(CharacterKey key) => FaceSwitch;
        public SkinLight? Light(CharacterKey key) => Skin;
        public bool? Wraps;
        public bool? Bandages(CharacterKey key) => Wraps;
        public void Record(CharacterKey key, Choice choice)
        {
            if (choice.Figure) Marked[key] = OldFigures.Embedded.Count;
            BodySwitch = choice.NewBody ?? BodySwitch;
            FaceSwitch = choice.NewFace ?? FaceSwitch;
            Skin = choice.Light ?? Skin;
            Wraps = choice.Bandages ?? Wraps;
        }
        public bool Set(EntityId player, CharacterLook look)
        {
            Current = look;
            return true;
        }
    }
}

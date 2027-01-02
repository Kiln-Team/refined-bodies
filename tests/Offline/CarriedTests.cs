// SPDX-License-Identifier: MIT
using Kiln;
using Kiln.TestKit;
using RefinedBodies.Figure;
using RefinedBodies.Net;

namespace RefinedBodies.Offline;

public sealed class CarriedTests
{
    private static readonly FigureBook Book = FigureBook.Embedded;
    private static readonly EntityId Player = new(1);
    private static readonly LookItemRef Chest = new(70);

    private static LookItemRef Lit(LookItemRef part, SkinLight light) => new(part.Value + 100 * (uint)light);

    private static (ServerPart Server, CarriedWorld World) MakeServer(FigureWorld real, CharacterLook look, ServerSettings? settings = null)
    {
        var lights = Enum.GetValues<SkinLight>();
        var body = new NewBody(() => [.. lights.Select(l => (BodyPartSlot.Chest, Lit(Chest, l), l))]);
        var face = new NewFace(() => [.. lights.Select(l => (Faces.Hers.Preset, BodyType.Female, Lit(Faces.Her, l), l))]);
        var world = new CarriedWorld(real, look);
        var cfg = settings ?? new ServerSettings();
        return (new ServerPart(Book, body, face, () => cfg, world), world);
    }

    [Fact]
    public void A_damaged_new_body_setting_is_reported_and_does_not_stop_the_visit()
    {
        using var kiln = new KilnHarness();
        var mod = kiln.Load<RefinedBodiesMod>();
        kiln.Step(3);
        Assert.True(mod.IsLoaded, mod.Error ?? kiln.DumpLogs());

        kiln.As(mod, () =>
        {
            var key = new CharacterKey(1, Guid.NewGuid());
            CharacterData.Carried.Set(key, BodyChoice.Key, new Dictionary<string, string> { ["On"] = "yes" });
            CharacterData.Carried.Set(key, BodyChoice.FaceKey, new BodyChoice { On = false });
            CharacterData.Carried.Set(key, LightChoice.Key, new LightChoice { Light = "Strong" });
            CharacterData.Carried.Set(key, FigureChoice.Key, new FigureChoice { On = true, Known = OldFigures.Embedded.Count });

            var real = new FigureWorld(_ => false, mod.Context.Log);
            var (server, world) = MakeServer(real, Faces.Hers);
            world.Key = key;

            var has = server.Answer(new Ask(2, [(key.Id, Choice.None)]), Player);
            Assert.True(has.Taken);
            Assert.Equal(key.Id, has.Character);
            Assert.Equal("", has.Refused);
            Assert.True(has.NewBody);
            Assert.False(has.NewFace);
            Assert.Equal(Lit(Chest, SkinLight.Strong), world.Current.Part(BodyPartSlot.Chest));
            Assert.Null(world.Current.Part(BodyPartSlot.Head));
            Assert.Equal(BodyShape.Normal, world.Current.Shape);

            server.Welcome(Player, true);
            Assert.Equal(Lit(Chest, SkinLight.Strong), world.Current.Part(BodyPartSlot.Chest));
            Assert.Null(world.Current.Part(BodyPartSlot.Head));

            Assert.True(server.Put(Player, null, Choice.None with { NewBody = false }));
            Assert.False(real.Body(key));
            Assert.Null(world.Current.Part(BodyPartSlot.Chest));
        });

        Assert.Single(kiln.LogsOf(mod), l => l.Level == LogLevel.Warn && l.Text.Contains(BodyChoice.Key));
    }

    [Fact]
    public void Other_damaged_carried_settings_do_not_break_the_remaining_choices()
    {
        using var kiln = new KilnHarness();
        var mod = kiln.Load<RefinedBodiesMod>();
        kiln.Step(3);
        Assert.True(mod.IsLoaded, mod.Error ?? kiln.DumpLogs());

        kiln.As(mod, () =>
        {
            var real = new FigureWorld(_ => false, mod.Context.Log);

            var faceKey = new CharacterKey(1, Guid.NewGuid());
            CharacterData.Carried.Set(faceKey, BodyChoice.Key, new BodyChoice { On = false });
            CharacterData.Carried.Set(faceKey, BodyChoice.FaceKey, "damaged");
            CharacterData.Carried.Set(faceKey, LightChoice.Key, new LightChoice { Light = "Off" });
            CharacterData.Carried.Set(faceKey, FigureChoice.Key, new FigureChoice { On = true, Known = OldFigures.Embedded.Count });
            var (faceServer, faceWorld) = MakeServer(real, Faces.Other);
            faceWorld.Key = faceKey;
            Assert.True(faceServer.Read(Player)!.NewFace);
            faceWorld.Current = Faces.Hers;
            var faceHas = faceServer.Answer(new Ask(2, [(faceKey.Id, Choice.None)]), Player);
            Assert.True(faceHas.Taken);
            Assert.False(faceHas.NewBody);
            Assert.True(faceHas.NewFace);
            Assert.Null(faceWorld.Current.Part(BodyPartSlot.Chest));
            Assert.Equal(Lit(Faces.Her, SkinLight.Off), faceWorld.Current.Part(BodyPartSlot.Head));
            Assert.True(faceServer.Put(Player, null, Choice.None with { NewFace = false }));
            Assert.False(real.Face(faceKey));

            var lightKey = new CharacterKey(1, Guid.NewGuid());
            CharacterData.Carried.Set(lightKey, BodyChoice.Key, new BodyChoice { On = true });
            CharacterData.Carried.Set(lightKey, BodyChoice.FaceKey, new BodyChoice { On = false });
            CharacterData.Carried.Set(lightKey, LightChoice.Key, new[] { 1 });
            CharacterData.Carried.Set(lightKey, FigureChoice.Key, new FigureChoice { On = true, Known = OldFigures.Embedded.Count });
            var (lightServer, lightWorld) = MakeServer(real, Faces.Hers);
            lightWorld.Key = lightKey;
            lightServer.Welcome(Player, true);
            Assert.Equal(Lit(Chest, SkinLight.On), lightWorld.Current.Part(BodyPartSlot.Chest));
            Assert.Null(lightWorld.Current.Part(BodyPartSlot.Head));
            Assert.True(lightServer.Put(Player, null, Choice.None with { Light = SkinLight.Off }));
            Assert.Equal(SkinLight.Off, real.Light(lightKey));

            var figureKey = new CharacterKey(1, Guid.NewGuid());
            CharacterData.Carried.Set(figureKey, BodyChoice.Key, new BodyChoice { On = false });
            CharacterData.Carried.Set(figureKey, BodyChoice.FaceKey, new BodyChoice { On = true });
            CharacterData.Carried.Set(figureKey, LightChoice.Key, new LightChoice { Light = "Strong" });
            CharacterData.Carried.Set(figureKey, FigureChoice.Key, "damaged");
            var (figureServer, figureWorld) = MakeServer(real, Faces.Hers);
            figureWorld.Key = figureKey;
            figureServer.Welcome(Player, true);
            Assert.Equal(BodyShape.Normal, figureWorld.Current.Shape);
            Assert.Null(figureWorld.Current.Part(BodyPartSlot.Chest));
            Assert.Equal(Lit(Faces.Her, SkinLight.Strong), figureWorld.Current.Part(BodyPartSlot.Head));
            Assert.True(figureServer.Put(Player, Book.Picks[1].Female, Choice.None with { Figure = true }));
            Assert.Equal(OldFigures.Embedded.Count, real.Figure(figureKey));
        });

        foreach (var keyName in new[] { BodyChoice.FaceKey, LightChoice.Key, FigureChoice.Key })
            Assert.Single(kiln.LogsOf(mod), l => l.Level == LogLevel.Warn && l.Text.Contains(keyName));
    }

    private sealed class CarriedWorld(FigureWorld real, CharacterLook look) : IFigureWorld
    {
        public CharacterKey Key;
        public CharacterLook Current = look;
        public CharacterKey Who(EntityId player) => Key;
        public CharacterLook? Look(EntityId player) => Current;
        public bool Set(EntityId player, CharacterLook look)
        {
            Current = look;
            return true;
        }
        public int? Figure(CharacterKey key) => real.Figure(key);
        public bool? Body(CharacterKey key) => real.Body(key);
        public bool? Face(CharacterKey key) => real.Face(key);
        public SkinLight? Light(CharacterKey key) => real.Light(key);
        public bool? Bandages(CharacterKey key) => real.Bandages(key);
        public void Record(CharacterKey key, Choice choice) => real.Record(key, choice);
    }
}

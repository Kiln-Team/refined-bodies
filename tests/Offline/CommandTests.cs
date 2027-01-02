// SPDX-License-Identifier: MIT
using Kiln;
using RefinedBodies.Figure;
using RefinedBodies.Net;

namespace RefinedBodies.Offline;

public sealed class CommandTests
{
    private static readonly FigureBook Book = FigureBook.Embedded;
    private static readonly EntityId Player = new(1);
    private static readonly LookItemRef Chest = new(70), Feet = new(71);

    private static LookItemRef Lit(LookItemRef part, SkinLight light) => new(part.Value + 100 * (uint)light);

    private static (ServerPart Server, World World) MakeServer(CharacterLook look, bool hasBody = true, bool hasFace = true, bool allLights = true, Func<CharacterPresetRef, bool>? another = null)
    {
        SkinLight[] lights = allLights ? Enum.GetValues<SkinLight>() : [SkinLight.On];
        var body = new NewBody(() => hasBody ? [.. from l in lights from p in new[] { (Slot: BodyPartSlot.Chest, Part: Chest), (Slot: BodyPartSlot.Feet, Part: Feet) } select (p.Slot, Lit(p.Part, l), l)] : []);
        var face = new NewFace(() => hasFace ? [.. from l in lights select (Faces.Hers.Preset, BodyType.Female, Lit(Faces.Her, l), l)] : [], another);
        var world = new World { Current = look };
        var settings = new ServerSettings();
        return (new ServerPart(Book, body, face, () => settings, world), world);
    }

    [Fact]
    public void Face_command_with_another_mods_head_reports_saved_and_leaves_head_intact()
    {
        var theirs = Faces.Hers.WithPart(BodyPartSlot.Head, new(900));
        var (server, world) = MakeServer(theirs);

        Assert.Equal("Saved. You wear another mod's head.", server.Command(Player, "face", "on").Reply);
        Assert.Equal(theirs, world.Current);
        Assert.True(world.FaceSwitch);

        // Switching later to the game's head applies the saved preference.
        world.Current = Faces.Hers;
        server.AfterBarber(Player, BodyType.Female);
        Assert.Equal(Faces.Her, world.Current.Part(BodyPartSlot.Head));

        world.Current = theirs;
        Assert.Equal("Saved. You wear another mod's head.", server.Command(Player, "face", "off").Reply);
        Assert.Equal(theirs, world.Current);
        Assert.False(world.FaceSwitch);

        Assert.EndsWith("neither.", server.Command(Player, "skinlight", "strong").Reply);
        Assert.Equal(theirs, world.Current);

        world.Current = theirs.WithPart(BodyPartSlot.Chest, Chest).WithPart(BodyPartSlot.Feet, Feet);
        Assert.Equal("The game's own body. You wear another mod's head.", server.Command(Player, "off").Reply);
        Assert.Equal(theirs, world.Current);
    }

    [Fact]
    public void Face_command_on_normal_and_unsupported_presets_reports_what_is_worn()
    {
        var (server, world) = MakeServer(Faces.Hers);
        Assert.Equal("You wear the detailed version of your face.", server.Command(Player, "face", "on").Reply);
        Assert.Equal(Faces.Her, world.Current!.Part(BodyPartSlot.Head));
        Assert.Equal("You wear the game's face.", server.Command(Player, "face", "off").Reply);
        Assert.Null(world.Current.Part(BodyPartSlot.Head));

        world.Current = Faces.Other;
        Assert.Equal("Saved. Your face has no detailed version, so it stays as it is.", server.Command(Player, "face", "on").Reply);
        Assert.Equal("Saved. Your face has no detailed version, so it stays as it is.", server.Command(Player, "face", "off").Reply);

        var tile = Faces.Hers.WithPart(BodyPartSlot.Head, new(777));
        var (tileServer, tileWorld) = MakeServer(tile, another: p => p == Faces.Hers.Preset);
        Assert.Equal("Saved. Your face has no detailed version, so it stays as it is.", tileServer.Command(Player, "face", "on").Reply);
        Assert.Equal(tile, tileWorld.Current);
    }

    [Fact]
    public void Body_command_with_other_mods_parts_reports_saved_or_worn_accurately()
    {
        var allOther = Faces.Hers.WithPart(BodyPartSlot.Chest, new(900)).WithPart(BodyPartSlot.Feet, new(901));
        var (server, world) = MakeServer(allOther);

        Assert.Equal("Saved. You wear another mod's body.", server.Command(Player, "body", "on").Reply);
        Assert.Equal(allOther, world.Current);
        Assert.True(world.Switch);

        Assert.Equal("Saved. You wear another mod's body.", server.Command(Player, "body", "off").Reply);
        Assert.Equal(allOther, world.Current);
        Assert.False(world.Switch);

        Assert.Equal("The game's own figure. You wear another mod's body.", server.Command(Player, "off").Reply);
        Assert.Equal(allOther, world.Current);

        // One slot occupied by another mod: the free slot still takes the detailed body and switches back cleanly.
        world.Current = Faces.Hers.WithPart(BodyPartSlot.Chest, new(900));
        Assert.Equal("You wear the detailed body.", server.Command(Player, "body", "on").Reply);
        Assert.Equal((new LookItemRef(900), Feet), (world.Current.Part(BodyPartSlot.Chest), world.Current.Part(BodyPartSlot.Feet)));
        Assert.Equal("You wear the game's own body. Your figure stays.", server.Command(Player, "body", "off").Reply);
        Assert.Equal((new LookItemRef(900), (LookItemRef?)null), (world.Current.Part(BodyPartSlot.Chest), world.Current.Part(BodyPartSlot.Feet)));
    }

    [Fact]
    public void Figure_command_reports_measurements_after_a_handler_edits_them()
    {
        var (server, world) = MakeServer(Faces.Hers);
        var waist = Book.Find("waist");
        world.Edit = look =>
        {
            var v = Book.Values(look.Shape);
            if (v[waist] > 30) v[waist] = 30;
            return look with { Shape = Book.With(look.Shape, v) };
        };

        Assert.Equal("Your figure: waist 30.", server.Command(Player, "waist", "80").Reply);
        Assert.Equal(30, Book.Values(world.Current!.Shape)[waist]);

        // Handler resets the shape to normal and accepts.
        world.Edit = look => look with { Shape = BodyShape.Normal };
        Assert.Equal("The game's own figure.", server.Command(Player, "waist", "80").Reply);

        // Handler keeps Waist 30 during /figure off.
        var kept = new int[Book.Parts.Count];
        kept[waist] = 30;
        world.Current = Faces.Hers with { Shape = Book.With(BodyShape.Normal, kept) };
        world.Edit = look => look with { Shape = Book.With(look.Shape, kept) };
        Assert.Equal("Your figure: waist 30.", server.Command(Player, "off").Reply);
    }

    [Fact]
    public void Model_and_light_commands_report_what_a_handler_actually_leaves_on()
    {
        var (server, world) = MakeServer(Faces.Hers);

        // Handler strips our detailed face back to the game's face.
        world.Edit = look => look.WithoutPart(BodyPartSlot.Head);
        Assert.Equal("Saved. You wear the game's face.", server.Command(Player, "face", "on").Reply);
        Assert.True(world.FaceSwitch);

        // Handler replaces our face request with another mod's head.
        world.Edit = look => look.WithPart(BodyPartSlot.Head, new(900));
        Assert.Equal("Saved. You wear another mod's head.", server.Command(Player, "face", "on").Reply);

        // Handler keeps our detailed face on during /figure face off.
        world.Current = Faces.Hers.WithPart(BodyPartSlot.Head, Faces.Her);
        world.Edit = look => look.WithPart(BodyPartSlot.Head, Faces.Her);
        Assert.Equal("Saved. You wear the detailed version of your face.", server.Command(Player, "face", "off").Reply);
        Assert.False(world.FaceSwitch);

        // Handler strips our detailed body back to the game's body.
        world.Current = Faces.Hers;
        world.Edit = look => look.WithoutPart(BodyPartSlot.Chest).WithoutPart(BodyPartSlot.Feet);
        Assert.Equal("Saved. You wear the game's own body.", server.Command(Player, "body", "on").Reply);
        Assert.True(world.Switch);

        // Handler keeps our detailed body on during /figure body off and /figure off.
        world.Current = Faces.Hers.WithPart(BodyPartSlot.Chest, Chest).WithPart(BodyPartSlot.Feet, Feet);
        world.Edit = look => look.WithPart(BodyPartSlot.Chest, Chest).WithPart(BodyPartSlot.Feet, Feet);
        Assert.Equal("Saved. You wear the detailed body.", server.Command(Player, "body", "off").Reply);
        Assert.Equal("The game's own figure. You wear the detailed body.", server.Command(Player, "off").Reply);

        // Normal skinlight changes on worn models report the light without "Saved." or "neither.".
        world.Current = Faces.Hers.WithPart(BodyPartSlot.Chest, Chest).WithPart(BodyPartSlot.Feet, Feet);
        world.Edit = null;
        Assert.Equal("Strong light under your skin: softer edges between light and shade.", server.Command(Player, "skinlight", "strong").Reply);
        Assert.Equal("No light under your skin.", server.Command(Player, "skinlight", "off").Reply);
        Assert.Equal("Light under your skin, as usual.", server.Command(Player, "skinlight", "on").Reply);

        // Handler keeps SkinLight.On when Strong was requested.
        world.Edit = look => look.WithPart(BodyPartSlot.Chest, Chest).WithPart(BodyPartSlot.Feet, Feet);
        Assert.Equal("Saved. Light under your skin, as usual.", server.Command(Player, "skinlight", "strong").Reply);
        Assert.Equal(SkinLight.Strong, world.Skin);

        // Handler leaves mixed lights across parts.
        world.Edit = look => look.WithPart(BodyPartSlot.Chest, Lit(Chest, SkinLight.Strong)).WithPart(BodyPartSlot.Feet, Feet);
        Assert.Equal("Saved. Your models use different lights under your skin.", server.Command(Player, "skinlight", "strong").Reply);

        // Handler strips our models completely during skinlight.
        world.Edit = look => look.WithoutPart(BodyPartSlot.Chest).WithoutPart(BodyPartSlot.Feet).WithoutPart(BodyPartSlot.Head);
        Assert.EndsWith("neither.", server.Command(Player, "skinlight", "off").Reply);

        // Refusal throws and leaves no saved choice.
        world.Edit = null;
        world.Refuse = true;
        world.Current = Faces.Hers;
        world.FaceSwitch = null;
        Assert.Throws<CommandException>(() => server.Command(Player, "face", "on"));
        Assert.Null(world.FaceSwitch);
    }

    [Fact]
    public void Missing_models_are_rejected_and_off_still_resets_the_figure()
    {
        var (server, world) = MakeServer(Faces.Hers with { Shape = Book.With(BodyShape.Normal, Book.Picks[1].Female) }, hasBody: false, hasFace: false);
        Assert.Throws<CommandException>(() => server.Command(Player, "body", "on"));
        Assert.Throws<CommandException>(() => server.Command(Player, "face", "on"));
        Assert.Throws<CommandException>(() => server.Command(Player, "skinlight", "strong"));
        Assert.Equal("The game's own figure.", server.Command(Player, "off").Reply);
        Assert.Equal(BodyShape.Normal, world.Current!.Shape);
    }

    private sealed class World : IFigureWorld
    {
        public CharacterKey Key = new(1, Guid.NewGuid());
        public CharacterLook? Current = new();
        public readonly Dictionary<CharacterKey, int> Marked = [];
        public Func<CharacterLook, CharacterLook>? Edit;
        public bool Refuse;
        public bool? Switch;
        public bool? FaceSwitch;
        public SkinLight? Skin;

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
            if (Refuse) return false;
            Current = Edit?.Invoke(look) ?? look;
            return true;
        }
    }
}

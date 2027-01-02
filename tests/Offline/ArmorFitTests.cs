// SPDX-License-Identifier: MIT
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Kiln;
using Kiln.TestKit;
using RefinedBodies.Figure;
using RefinedBodies.Fit;
using RefinedBodies.Net;

namespace RefinedBodies.Offline;

/// <summary>"Armor fit": the body is tucked in under armor it would poke through, on this PC only, and the saved contours never know.</summary>
[Collection("words")]
public sealed class ArmorFitTests
{
    private const string Ours = "refined-bodies:body-bones", Nude = "refined-bodies-nude:body-bones", Seductress = "refined-bodies-seductress:body-bones";
    private const uint SwansongChest = 1, SwansongLegs = 2, SeductressChest = 3, SeductressLegs = 4, RagsChest = 5, RagsLegs = 6, FullPlate = 7;

    /// <summary>A world with players to dress. It keeps the turns as Kiln does: for each body, until it goes.</summary>
    private sealed class Wardrobe : IFitWorld
    {
        public readonly Dictionary<EntityId, (uint Body, uint? Top, uint? Legs)> Wear = [];
        public readonly Dictionary<(EntityId Who, string Bone), BoneTurn> Turns = [];
        public readonly List<BodyShape?> Pictures = [];
        public readonly HashSet<string> Missing = [];
        public List<string> Loaded = [Ours, Nude, Seductress];
        public int Calls, Asked;
        public Tuck Covered;

        public uint World { get; set; } = 1;
        public EntityId Me { get; set; } = new(1);
        public BodyShape? Shape { get; set; }
        public IReadOnlyCollection<string> Sets => Loaded;
        public IEnumerable<Dressed> Players() => Wear.Select(w => new Dressed(w.Key, w.Value.Body, w.Value.Top, w.Value.Legs, Covered));

        // as the blocks of those mods say it: armory-collection 0.2.6, refined-bodies-seductress 1.0.0; the game's own has no block
        public Piece PieceOf(uint item)
        {
            Asked++;
            return item switch
            {
                SwansongChest => new("armory-collection:Armory_Swansong_Back", []),
                SwansongLegs => new("armory-collection:Armory_Swansong_Skirt", ["BodyPart_Crotch", "BodyPart_UpperLegs"]),
                SeductressChest => new(Seductress, []),
                SeductressLegs => new(Seductress, []),
                FullPlate => new(null, ["BodyPart_Chest"]),
                _ => Piece.Game,
            };
        }

        public bool Turn(EntityId who, string bone, BoneTurn turn)
        {
            Calls++;
            if (Missing.Contains(bone)) return false;
            Turns[(who, bone)] = turn;
            return true;
        }

        public void Free(EntityId who, string bone)
        {
            Calls++;
            Turns.Remove((who, bone));
        }

        public bool Holds(EntityId who, string bone) => Turns.ContainsKey((who, bone));
        public BodyShape? MyShape() => Shape;
        public void Picture(BodyShape? shape) => Pictures.Add(shape);

        public string[] Turned(EntityId who) => [.. Turns.Keys.Where(t => t.Who == who).Select(t => t.Bone).Order(StringComparer.Ordinal)];
    }

    private static readonly EntityId Me = new(1), Friend = new(2);
    private static readonly string[] Breasts = [$"{Nude}/breast_L", $"{Nude}/breast_R", $"{Ours}/breast_L", $"{Ours}/breast_R"];

    private static (ArmorFit Fit, Wardrobe World) Dress(uint top, uint legs, bool on = true)
    {
        var world = new Wardrobe { Wear = { [Me] = (10, top, legs) } };
        var fit = new ArmorFit(world, () => on);
        Steps(fit);
        return (fit, world);
    }

    private static void Steps(ArmorFit fit, int count = ArmorFit.LookEvery)
    {
        for (var i = 0; i < count; i++) fit.Step();
    }

    private static BodyShape Contours(int size, int lift = 0, int glutes = 0)
    {
        var values = ContourBook.Zero();
        (values[ContourBook.BreastSize], values[ContourBook.BreastLift], values[ContourBook.GluteSize]) = (size, lift, glutes);
        return ContourBook.With(BodyShape.Normal, values, _ => [Nude, Seductress]);
    }

    // ---- what is tucked in ----

    [Theory]
    [InlineData(0u, 0u)]                                    // nothing on
    [InlineData(SeductressChest, SeductressLegs)]           // moves with the body's bones
    [InlineData(FullPlate, SwansongLegs)]                   // hides the part that would poke through
    public void Full_contours_stay_without_armor_and_under_armor_that_fits_or_hides(uint top, uint legs)
    {
        var (fit, world) = Dress(top, legs);
        Assert.Equal(Tuck.None, fit.On(Me));
        Assert.Equal(0, world.Calls);
    }

    public static TheoryData<string> VanitySets => [.. ContourTests.Vanity];

    [Theory]
    [MemberData(nameof(VanitySets))]
    public void Every_rig_of_the_vanity_collection_keeps_the_full_contours_and_stiff_pieces_beside_it_still_tuck(string set)
    {
        const uint top = 20, legs = 21, stiff = 22;
        Piece PieceOf(uint item) => item switch { top or legs => new(set, []), stiff => new("refined-bodies-vanity:cape-bones", []), _ => Piece.Game };
        Assert.Equal(Tuck.None, ArmorFit.Needed(top, legs, PieceOf));
        Assert.Equal(Tuck.None, ArmorFit.Needed(top, 0, PieceOf));
        Assert.Equal(Tuck.Hips, ArmorFit.Needed(top, RagsLegs, PieceOf));
        Assert.Equal(Tuck.Chest, ArmorFit.Needed(RagsChest, legs, PieceOf));
        Assert.Equal(Tuck.Chest | Tuck.Hips, ArmorFit.Needed(stiff, stiff, PieceOf));
    }

    [Theory]
    [InlineData(SwansongChest)]
    [InlineData(RagsChest)]
    public void Under_stiff_armor_that_shows_the_chest_only_the_bodies_own_breast_bones_go_in(uint top)
    {
        var (fit, world) = Dress(top, SwansongLegs);
        Assert.Equal(Tuck.Chest, fit.On(Me));
        Assert.Equal(Breasts, world.Turned(Me));            // never the bones of an armor, never a shoulder
        Assert.All(world.Turns.Values, t => Assert.True(t.Replaces && t.Weight == 1 && t is { Scale: not null, Offset: not null, Rotation: not null }));
    }

    [Fact]
    public void Legs_that_show_the_hips_tuck_those_in_and_leave_the_chest()
    {
        var (fit, world) = Dress(SeductressChest, RagsLegs);
        Assert.Equal(Tuck.Hips, fit.On(Me));
        Assert.Equal(12, world.Turned(Me).Length);
        Assert.DoesNotContain(world.Turned(Me), b => b.Contains("breast"));
    }

    [Fact]
    public void Armor_goes_on_and_off_and_the_contours_come_back()
    {
        var (fit, world) = Dress(SwansongChest, RagsLegs);
        Assert.Equal(16, world.Turns.Count);
        world.Wear[Me] = (10, 0, RagsLegs);
        Steps(fit);
        Assert.Equal((Tuck.Hips, 12), (fit.On(Me), world.Turns.Count));
        world.Wear[Me] = (10, 0, 0);
        Steps(fit);
        Assert.Empty(world.Turns);
        var calls = world.Calls;
        Steps(fit, 600);
        Assert.Equal(calls, world.Calls);                   // nothing to do, nothing done
    }

    [Theory]
    // vanity goes before armor; 0 in the vanity place is none
    [InlineData(SwansongChest, SeductressChest, false, SeductressChest, Tuck.None)]
    [InlineData(SeductressChest, SwansongChest, false, SwansongChest, Tuck.Chest)]
    [InlineData(0u, SwansongChest, false, SwansongChest, Tuck.Chest)]
    [InlineData(SwansongChest, 0u, false, SwansongChest, Tuck.Chest)]
    [InlineData(SwansongChest, 0u, true, 0u, Tuck.None)]    // the player hides that place
    internal void What_one_sees_counts_not_what_protects(uint armour, uint vanity, bool hidden, uint seen, Tuck tuck)
    {
        Assert.Equal(seen, KilnFitWorld.Visible(hidden, vanity, armour, 99, null));
        Assert.Equal(tuck, Dress(seen, 0).Fit.On(Me));
    }

    [Fact]
    public void Another_players_closed_bags_leave_what_the_server_shows_and_mods_can_dress_over_it()
    {
        Assert.Equal(RagsChest, KilnFitWorld.Visible(false, 0, null, RagsChest, null));
        Assert.Equal(0u, KilnFitWorld.Visible(false, 0, 0, RagsChest, null));                                   // known to be empty
        Assert.Equal(0u, KilnFitWorld.Visible(false, 0, RagsChest, 0, VisualOverride.Hide(VisualSlot.UpperBody)));
        var over = VisualOverride.Show(VisualSlot.UpperBody, new ItemId(SwansongChest));
        Assert.Equal(SwansongChest, KilnFitWorld.Visible(false, 0, RagsChest, 0, over));
        Assert.Equal(0u, KilnFitWorld.Visible(false, 0, 0, 0, over));
    }

    [Fact]
    public void A_block_says_what_its_piece_does()
    {
        var chest = KilnFitWorld.Read("""{ "worn": { "model": "a.glb", "hides": ["BodyPart_Chest"], "bones": "refined-bodies-seductress:body-bones" } }""");
        Assert.Equal(Seductress, chest.Bones);
        Assert.True(chest.HidesPart("Chest"));
        Assert.False(chest.HidesPart("Crotch"));
        foreach (var other in new[] { null, "{}", "[]", """{ "worn": 3 }""", """{ "worn": { "hides": "x", "bones": 1 } }""" })
            Assert.Equal((null, 0), (KilnFitWorld.Read(other).Bones, KilnFitWorld.Read(other).Hides.Count));
    }

    /// <summary>What Kiln's own compiler reports of a piece. The test kit makes no items, so this asks the compiler as MovingHairTests does.</summary>
    private static Piece Compiled(Kiln.WornLook look)
    {
        const BindingFlags any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var kiln = typeof(Blocks).Assembly;
        var type = kiln.GetType("Kiln.ModBlocks", true)!;
        var mod = type.GetConstructors(any)[0].Invoke(["some-armor", 1UL]);
        type.GetField("ManifestClients", any)!.SetValue(mod, "mod");
        var lower = kiln.GetType("Kiln.Compiler", true)!.GetMethods(any).Single(m => m is { Name: "Lower", IsGenericMethodDefinition: true } && m.GetParameters()[0].ParameterType == type);
        var made = (ITuple)lower.MakeGenericMethod(typeof(CosmeticBlock)).Invoke(null,
            [mod, "Piece", new CosmeticBlock { Name = "Piece", Slot = CosmeticSlot.UpperBody, Look = look }, .. lower.GetParameters().Skip(3).Select(p => p.DefaultValue)])!;
        var low = made[1]!;                                 // (Handle, Low, Label)
        var json = (JsonNode)(low.GetType().GetProperty("Json", any)?.GetValue(low) ?? low.GetType().GetField("Json", any)!.GetValue(low)!);
        return KilnFitWorld.Read(json.ToJsonString());
    }

    [Fact]
    public void Kilns_own_report_tells_the_pieces_of_mods_apart()
    {
        using var kiln = new KilnHarness();
        var rigged = Compiled(new() { Model = "models/a.glb", Bones = "body-bones" });
        var several = Compiled(new() { Model = "models/d.glb", Bones = "seductress-body-bones" });
        var stiff = Compiled(new() { Model = "models/b.glb", Bones = "Back" });
        var closed = Compiled(new() { Model = "models/c.glb", Hides = [BodyPart.Chest, BodyPart.Waist] });
        Assert.Equal(("some-armor:body-bones", "some-armor:Back", (string?)null), (rigged.Bones, stiff.Bones, closed.Bones));
        Assert.Equal((false, true), (stiff.HidesPart("Chest"), closed.HidesPart("Chest")));
        Assert.Equal("some-armor:seductress-body-bones", several.Bones);
        Assert.Equal([Tuck.None, Tuck.None, Tuck.Chest, Tuck.None], new[] { rigged, several, stiff, closed }.Select(piece => ArmorFit.Needed(1, 0, _ => piece)));
    }

    [Fact]
    public void What_the_game_doesnt_draw_needs_no_tuck_whoever_hides_it()
    {
        // ItemInfo.equipment.hideMask, one bit for each place: chest 6, waist 7, crotch 8, upper legs 12
        Assert.Equal(Tuck.None, KilnFitWorld.Covered(1u << 7 | 1u << 12 | 1u << 16));
        Assert.Equal(Tuck.Chest, KilnFitWorld.Covered(1u << 6));
        Assert.Equal(Tuck.Chest, KilnFitWorld.Covered(1u << 6 | 1u << 8));                          // the glutes move the top of the legs too
        Assert.Equal(Tuck.Chest | Tuck.Hips, KilnFitWorld.Covered(1u << 6 | 1u << 8 | 1u << 12));
        var world = new Wardrobe { Wear = { [Me] = (10, RagsChest, RagsLegs) }, Covered = Tuck.Hips };
        var fit = new ArmorFit(world, () => true);
        Steps(fit);
        Assert.Equal((Tuck.Chest, 4), (fit.On(Me), world.Turns.Count));
        world.Covered = Tuck.Chest | Tuck.Hips;
        Steps(fit);
        Assert.Empty(world.Turns);
    }

    [Theory]
    [InlineData(true, "BodyPart_Crotch")]
    [InlineData(true, "BodyPart_UpperLegs")]
    [InlineData(true)]
    [InlineData(false, "BodyPart_Crotch", "BodyPart_UpperLegs")]
    public void Legs_of_armor_hide_the_hips_only_with_both_parts_the_glutes_move(bool tuck, params string[] hides) =>
        Assert.Equal(tuck ? Tuck.Hips : Tuck.None, ArmorFit.Needed(0, 1, _ => new Piece(null, hides)));

    // ---- the contours the player made ----

    [Theory]
    [InlineData(-100)]
    [InlineData(0)]
    [InlineData(50)]
    [InlineData(100)]
    public void The_turn_puts_the_bones_in_the_same_place_whatever_the_slider_says(int size)
    {
        var own = Contours(size, lift: 30, glutes: size);
        foreach (var bone in TuckBook.Bones)
        {
            // Kiln's order: the rest, the character's shape on it, then the turn; what replaces sets, at full weight
            var adjusted = own.OwnBones.GetValueOrDefault($"{Ours}/{bone.Name}", new BoneAdjustment());
            var (place, scale) = (bone.Place + adjusted.Offset, adjusted.Scale);
            if (bone.Turn is { Replaces: true, Weight: 1f }) (place, scale) = (bone.Turn.Offset!.Value, bone.Turn.Scale!.Value);
            Assert.Equal((bone.Place + bone.Offset, bone.Scale), (place, scale));
            Assert.Equal(1f, bone.Rest.Length(), 1e-4f);
        }
        // the measured tuck of a breast: three quarters wide, 18 mm straight back
        var breast = TuckBook.Bones[0];
        Assert.Equal((new Vector3(0.75f, 0.70f, 0.75f), (0f, 0f, -0.018f)), (breast.Scale, ContourBook.OffsetToGltfWorld(breast.Offset)));
    }

    [Fact]
    public void Left_and_right_mirror_each_other()
    {
        foreach (var left in TuckBook.Bones.Where(b => b.Name.EndsWith("_L")))
        {
            var right = TuckBook.Bones.Single(b => b.Name == left.Name[..^1] + "R");
            Assert.Equal((left.Scale, left.Region, left.Place with { Y = -left.Place.Y }), (right.Scale, right.Region, right.Place));
            Assert.Equal(left.Offset with { Y = -left.Offset.Y }, right.Offset);
        }
        Assert.Equal(ContourBook.DrivenBones.Order(), TuckBook.Bones.Select(b => b.Name).Order());
    }

    [Theory]
    [InlineData(-100)]
    [InlineData(37)]
    [InlineData(100)]
    public void The_saved_shape_is_never_touched_and_reads_back_as_chosen(int size)
    {
        var (fit, world) = Dress(0, 0);
        var saved = Contours(size, lift: -20, glutes: 60);
        var before = saved with { };
        world.Shape = saved;
        foreach (var top in new uint[] { SwansongChest, 0, RagsChest, SeductressChest, SwansongChest })
        {
            world.Wear[Me] = (10, top, RagsLegs);
            Steps(fit);
            fit.Frame(page: true);
            Assert.Same(saved, world.Shape);
            Assert.Equal(before, saved);
            var values = ContourBook.Values(saved);
            Assert.Equal((size, -20, 60), (values[ContourBook.BreastSize], values[ContourBook.BreastLift], values[ContourBook.GluteSize]));
        }
    }

    // ---- the game's pictures of the player ----

    [Fact]
    public void The_inventory_shows_the_tuck_and_the_own_shape_again_without_the_armor()
    {
        var (fit, world) = Dress(SwansongChest, 0);
        world.Shape = Contours(80, glutes: 40);
        Steps(fit);
        for (var i = 0; i < 10; i++) fit.Frame(page: true);
        var shown = Assert.Single(world.Pictures.Distinct())!;
        Assert.InRange(world.Pictures.Count, 1, 3);         // Kiln can see the page a frame later than we do
        Assert.Equal(TuckBook.Bones[0].Adjustment, shown.OwnBones[$"{Ours}/breast_L"]);
        Assert.Equal(TuckBook.Bones[0].Adjustment, shown.OwnBones[$"{Nude}/breast_L"]);
        foreach (var bone in new[] { $"{Seductress}/breast_L", $"{Ours}/glute_L", $"{Nude}/glute_R" }) Assert.Equal(world.Shape.OwnBones[bone], shown.OwnBones[bone]);
        Assert.Equal(world.Shape with { OwnBones = shown.OwnBones }, shown);                                   // the figure is the character's own

        world.Wear[Me] = (10, 0, 0);                        // taken off on the open page
        Steps(fit);
        fit.Frame(page: true);
        fit.Frame(page: true);
        Assert.Null(world.Pictures[^1]);
        var count = world.Pictures.Count;
        for (var i = 0; i < 10; i++) fit.Frame(page: true);
        Assert.Equal(count, world.Pictures.Count);
    }

    [Fact]
    public void The_barber_and_the_creator_edit_the_real_contours()
    {
        var (fit, world) = Dress(SwansongChest, RagsLegs);
        world.Shape = Contours(100);
        for (var i = 0; i < 100; i++)
        {
            fit.Step();
            fit.Frame(page: false);                         // KilnFitWorld.ShowsMe: no such page while an editor is open
        }
        Assert.Empty(world.Pictures);
        Assert.False(KilnFitWorld.ShowsMe(GameScreen.None));
        // a figure chosen there counts from the character's own values: nothing of the tuck is in them
        Assert.Equal(100, ContourBook.Values(ContourBook.With(world.Shape, ContourBook.Values(world.Shape), _ => [Nude]))[ContourBook.BreastSize]);
    }

    [Fact]
    public void A_guest_whose_shape_is_unknown_gets_no_guess_in_the_picture()
    {
        var (fit, world) = Dress(SwansongChest, 0);
        for (var i = 0; i < 10; i++) fit.Frame(page: true);
        Assert.Empty(world.Pictures);
        Assert.Equal(Breasts, world.Turned(Me));            // in the world it is tucked in all the same
    }

    [Fact]
    public void A_shape_full_of_bones_keeps_them()
    {
        var full = BodyShape.Normal with { OwnBones = Enumerable.Range(0, ContourBook.MostBones).ToDictionary(i => $"other:tail/b{i}", _ => new BoneAdjustment { Scale = new(1.1f) }) };
        Assert.Equal(full, TuckBook.Shown(full, Tuck.Chest | Tuck.Hips, [Ours, Nude]));
    }

    // ---- the setting ----

    [Fact]
    public void Off_gives_the_full_contours_back_at_once_and_auto_tucks_in_again()
    {
        var on = true;
        var world = new Wardrobe { Wear = { [Me] = (10, SwansongChest, RagsLegs), [Friend] = (11, RagsChest, 0) }, Shape = Contours(50) };
        var fit = new ArmorFit(world, () => on);
        fit.Step();
        Assert.Equal(20, world.Turns.Count);
        fit.Frame(page: true);
        Assert.NotNull(world.Pictures[^1]);

        on = false;
        fit.Again();
        fit.Step();
        fit.Frame(page: true);
        Assert.Empty(world.Turns);
        Assert.Null(world.Pictures[^1]);
        Steps(fit, 200);
        Assert.Empty(world.Turns);

        on = true;
        fit.Again();
        fit.Step();
        Assert.Equal(20, world.Turns.Count);
    }

    public sealed class Empty : Mod;

    [Fact]
    public void The_setting_is_kept_on_this_pc_beside_the_bounce()
    {
        using var kiln = new KilnHarness();
        Directory.CreateDirectory(kiln.ConfigDirectory);
        var file = Path.Combine(kiln.ConfigDirectory, "refined-bodies-client.json");
        File.WriteAllText(file, """{ "springStrength": 2.5 }""");            // from before there was an armor fit
        var mod = kiln.Load<Empty>(new ModManifest("refined-bodies"));
        kiln.Step();
        FitSetting fit = null!;
        BounceSetting bounce = null!;
        ModConfig<ClientSettings> settings = null!;
        var changes = 0;
        kiln.As(mod, () =>
        {
            settings = Config.Register<ClientSettings>(ConfigKind.Client);
            (fit, bounce) = (new FitSetting(settings), new BounceSetting(settings, (_, _) => true, () => { }));
            fit.Changed += () => changes++;
        });
        Assert.Equal((true, 250), (fit.On, bounce.Percent));
        kiln.As(mod, () => fit.Choose(false));
        Assert.Equal((false, 1, 250), (fit.On, changes, bounce.Percent));
        Assert.Contains("\"springStrength\": 2.5", File.ReadAllText(file));
        Assert.Matches("(?i)\"armorFit\": \"off\"", File.ReadAllText(file));
        kiln.As(mod, () => { bounce.Choose(300); bounce.Save(0, atOnce: true); });
        Assert.Matches("(?i)\"armorFit\": \"off\"", File.ReadAllText(file));
        File.WriteAllText(file, """{ "springStrength": 3, "armorFit": "auto" }""");
        kiln.Run(settings.Reload);
        Assert.Equal((true, 2, 300), (fit.On, changes, bounce.Percent));
    }

    [Theory]
    [InlineData("auto", true)]
    [InlineData("ON", true)]
    [InlineData("default", true)]
    [InlineData("off", false)]
    [InlineData(null, null)]
    public void Chat_words_become_the_setting(string? number, bool? expected)
    {
        foreach (var word in new[] { "armorfit", "ArmorFit", "armourfit" })
        {
            Assert.True(FigureCommand.ReadArmorFit(word, number, null, out var on));
            Assert.Equal(expected, on);
        }
        foreach (var other in new[] { null, "off", "bounce", "waist", "bandages", "glutes" }) Assert.False(FigureCommand.ReadArmorFit(other, number, null, out _));
    }

    [Fact]
    public void Anything_else_says_what_one_can_type()
    {
        foreach (var (number, last) in new[] { ("12", null), ("maybe", null), ("off", "now") })
            Assert.Contains("/figure armorfit auto", Assert.Throws<CommandException>(() => FigureCommand.ReadArmorFit("armorfit", number, last, out _)).Message);
        Assert.Contains("/figure armorfit", Assert.Throws<CommandException>(() => FigureCommand.Read(FigureBook.Embedded, BodyType.Female, new int[FigureBook.Embedded.Parts.Count], "help", null)).Message);
    }

    [Fact]
    public void A_guests_own_game_is_told()
    {
        var sent = new List<SetArmorFit>();
        Assert.Contains("off on your PC", RefinedBodiesMod.ToGuest(false, () => m => { sent.Add(m); return true; }));
        Assert.Equal([new SetArmorFit(false)], sent);
        Assert.Contains("Your PC keeps that", RefinedBodiesMod.ToGuest((bool?)null, () => null));
        Assert.Contains("1.1.1 or newer", Assert.Throws<CommandException>(() => RefinedBodiesMod.ToGuest(true, () => null)).Message);
        Assert.Throws<CommandException>(() => RefinedBodiesMod.ToGuest(true, () => _ => false));
    }

    // ---- other players, other worlds ----

    [Fact]
    public void Every_player_this_game_draws_is_fitted_each_for_themselves()
    {
        var world = new Wardrobe { Wear = { [Me] = (10, 0, 0), [Friend] = (11, SwansongChest, 0), [new(3)] = (12, SeductressChest, SeductressLegs) } };
        var fit = new ArmorFit(world, () => true);
        Steps(fit);
        Assert.Equal((Tuck.None, Tuck.Chest, Tuck.None), (fit.On(Me), fit.On(Friend), fit.On(new(3))));
        Assert.All(world.Turns.Keys, t => Assert.Equal(Friend, t.Who));
        world.Wear.Remove(Friend);
        world.Turns.Clear();                                // Kiln's, with the body
        Steps(fit);
        Assert.Equal(Tuck.None, fit.On(Friend));
        world.Wear[Friend] = (40, SwansongChest, 0);
        Steps(fit);
        Assert.Equal(Breasts, world.Turned(Friend));
    }

    [Fact]
    public void A_player_who_cannot_be_read_for_a_moment_stays_as_they_are()
    {
        var (fit, world) = Dress(SwansongChest, 0);
        world.Wear[Me] = (10, null, null);
        Steps(fit, 60);
        Assert.Equal((Tuck.Chest, 4), (fit.On(Me), world.Turns.Count));
    }

    [Theory]
    [InlineData(SwansongChest, 4)]
    [InlineData(0u, 0)]
    public void A_new_body_or_a_new_world_starts_from_what_is_worn_there(uint top, int turns)
    {
        var (fit, world) = Dress(SwansongChest, 0);
        world.Wear[Me] = (20, top, 0);                      // the same number, another body: leaving and joining again
        Steps(fit);
        Assert.Equal(turns, world.Turns.Count);

        world.Turns.Clear();
        world.World = 2;
        Steps(fit);
        Assert.Equal(turns, world.Turns.Count);
    }

    [Fact]
    public void Turns_that_got_lost_come_back_within_a_second_and_late_bones_get_theirs()
    {
        var (fit, world) = Dress(SwansongChest, 0);
        world.Turns.Clear();
        Steps(fit, ArmorFit.CheckEvery + ArmorFit.LookEvery);
        Assert.Equal(Breasts, world.Turned(Me));

        var late = new Wardrobe { Wear = { [Me] = (10, SwansongChest, 0) }, Missing = { $"{Nude}/breast_R" } };
        fit = new ArmorFit(late, () => true);
        Steps(fit);
        Assert.Equal(3, late.Turns.Count);
        late.Missing.Clear();
        Steps(fit);
        Assert.Equal(Breasts, late.Turned(Me));
    }

    [Fact]
    public void Without_the_nude_add_on_only_our_own_set_is_turned_and_unloading_frees_everything()
    {
        var world = new Wardrobe { Loaded = [Ours], Wear = { [Me] = (10, SwansongChest, RagsLegs) } };
        var fit = new ArmorFit(world, () => true);
        Steps(fit);
        Assert.Equal(8, world.Turns.Count);
        Assert.All(world.Turns.Keys, t => Assert.StartsWith(Ours + "/", t.Bone));
        fit.Stop();
        Assert.Empty(world.Turns);
    }

    [Fact]
    public void A_piece_is_looked_up_once_for_each_world()
    {
        var (fit, world) = Dress(SwansongChest, RagsLegs);
        Steps(fit, 600);
        Assert.Equal(2, world.Asked);
        world.World = 2;
        Steps(fit, 60);
        Assert.Equal(4, world.Asked);
    }

    [Fact]
    public void A_late_look_at_the_page_still_shows_it()
    {
        var (fit, world) = Dress(SwansongChest, 0);
        fit.Frame(page: true);                              // the page is open before the shape is known
        world.Shape = Contours(20);
        Steps(fit);
        fit.Frame(page: true);
        Assert.NotNull(Assert.Single(world.Pictures.Distinct()));
        fit.Frame(page: false);
        world.Pictures.Clear();
        fit.Frame(page: true);                              // opened again: Kiln forgot it
        Assert.NotNull(world.Pictures[0]);
    }
}

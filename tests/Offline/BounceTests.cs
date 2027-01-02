// SPDX-License-Identifier: MIT
using System.Text.RegularExpressions;
using Kiln;
using Kiln.TestKit;
using RefinedBodies.Editor;
using RefinedBodies.Figure;
using RefinedBodies.Net;

namespace RefinedBodies.Offline;

/// <summary>"Bounce": the slider, what is kept of it on this PC, and the chat command.</summary>
[Collection("words")]
public sealed class BounceTests
{
    private static readonly FigureBook Book = FigureBook.Embedded;

    // ---- the slider ----

    private static EditorSliderRow Slider(EditorTests.Game game, EditorSession session) =>
        SculptTab.Build(Book, game.Shown, session).Rows.OfType<EditorSliderRow>().Single(r => r.Id == "bounce");

    private static EditorTilesRow Chips(EditorTests.Game game, EditorSession session) =>
        SculptTab.Build(Book, game.Shown, session).Rows.OfType<EditorTilesRow>().Single(r => r.Id == "bounces");

    [Theory]
    [InlineData((int)Where.Creator)]
    [InlineData((int)Where.OwnWorld)]
    [InlineData((int)Where.Server)]
    public void The_slider_is_on_the_second_page_of_Sculpt_below_the_button_that_leaves_it_alone(int where)
    {
        foreach (var body in new[] { BodyType.Female, BodyType.Male })
        {
            var game = new EditorTests.Game { Draft = new CharacterLook { Body = body } };
            var session = game.Open((Where)where);
            Assert.DoesNotContain(Tabs.All(Book, game.Shown, null, session).SelectMany(t => t.Rows), r => r.Id == "bounce");
            session.TurnSculpt(SculptTab.Upper);
            Assert.Equal(["back-contours", "bounce", "bounces"], SculptTab.Build(Book, game.Shown, session).Rows.Select(r => r.Id).Where(id => id != "keep").TakeLast(3));
            Assert.Equal((body == BodyType.Male ? 4 : 3) + 1, SculptTab.Build(Book, game.Shown, session).Rows.OfType<EditorSliderRow>().Count());
            var row = Slider(game, session);
            Assert.Equal((0f, 400f, 100f, 10f, "Bounce % (this PC)"), (row.Min, row.Max, row.Value, row.Step, row.Label));
        }
    }

    [Fact]
    public void It_works_without_a_server_that_has_the_mod_and_never_touches_the_character()
    {
        var game = new EditorTests.Game { Answers = false };
        var session = game.Open(Where.Server);
        session.TurnSculpt(SculptTab.Upper);
        var before = game.Shown;
        Assert.False(before.Ready);
        // all of the character's is dim, on every tab. The pages turn, and the two rows of the bounce work
        foreach (var row in Tabs.All(Book, before, null, session).SelectMany(t => t.Rows).Where(r => r is not EditorLabelRow))
            Assert.Equal((row.Id, row.Id is not ("bounce" or "bounces" or "pages")), (row.Id, row.Disabled));

        Slider(game, session).OnChange!(250);
        Assert.Equal((250, 250f, -1), (game.Bounce, Slider(game, session).Value, Chips(game, session).SelectedIndex));
        for (var i = 0; i < SculptTab.Bounces.Length; i++)
        {
            Chips(game, session).OnSelect!(i);
            Assert.Equal((SculptTab.Bounces[i].Percent, i), (game.Bounce, Chips(game, session).SelectedIndex));
        }
        Assert.Equal((before.Shape, before.Note, false), (game.Shown.Shape, game.Shown.Note, game.Shown.Unsaved));
        session.Close(applied: true, Guid.NewGuid());
        Assert.Empty(game.Drafts);
        Assert.Empty(game.Worn);
        Assert.Empty(game.WornContours);
        Assert.Empty(game.Marks);
    }

    [Fact]
    public void Back_to_default_puts_the_contours_back_and_leaves_the_bounce()
    {
        var game = new EditorTests.Game();
        var session = game.Open(Where.Creator);
        session.TurnSculpt(SculptTab.Upper);
        EditorButtonRow Button() => SculptTab.Build(Book, game.Shown, session).Rows.OfType<EditorButtonRow>().Single(r => r.Id == "back-contours");
        Slider(game, session).OnChange!(300);
        Assert.True(Button().Disabled);                     // nothing of the character's to put back
        session.SlideContour(ContourBook.BreastLift, 40);
        Assert.False(Button().Disabled);
        Button().OnClick!();
        Assert.Equal((0, 300), (game.Shown.Contours[ContourBook.BreastLift], game.Bounce));
        Slider(game, session).OnChange!(100);
        Assert.Equal(100, game.Bounce);
    }

    [Theory]
    [InlineData(123, -1, 120)]
    [InlineData(123, 1, 130)]
    [InlineData(100, -1, 90)]
    [InlineData(100, 1, 110)]
    public void A_typed_number_is_shown_exactly_and_the_buttons_go_to_the_next_ten(int now, int direction, int expected)
    {
        var game = new EditorTests.Game { Bounce = now };
        var session = game.Open(Where.Creator);
        session.TurnSculpt(SculptTab.Upper);
        var row = Slider(game, session);
        Assert.Equal(now, row.Value);
        row.OnChange!(row.Value + direction * row.Step);
        Assert.Equal(expected, game.Bounce);
    }

    [Fact]
    public void A_change_from_elsewhere_shows_on_the_open_tab_only()
    {
        var game = new EditorTests.Game();
        var session = game.Open(Where.Creator);
        game.Bounce = 170;
        session.Redraw();
        Assert.Equal(170, game.Shown.Bounce);
        session.Close(false, Guid.Empty);
        game.Bounce = 180;
        session.Redraw();
        Assert.Equal(170, game.Shown.Bounce);
    }

    // ---- what is kept: a real settings file of Kiln, with this mod's name ----

    public sealed class Empty : Mod;

    private sealed class Pc : IDisposable
    {
        public readonly KilnHarness Kiln = new();
        public readonly List<(string Bones, float Strength)> Told = [];
        public bool There = true;
        public int Edits;
        public long Now = 1000;
        private ModHandle _mod = null!;

        public BounceSetting Bounce { get; private set; } = null!;
        public ModConfig<ClientSettings> Settings { get; private set; } = null!;
        public string File => Path.Combine(Kiln.ConfigDirectory, "refined-bodies-client.json");
        public string InFile => Regex.Match(System.IO.File.ReadAllText(File), "\"springStrength\": ([0-9.]+)").Groups[1].Value;

        public Pc(string? file = null)
        {
            try
            {
                Directory.CreateDirectory(Kiln.ConfigDirectory);
                if (file is not null) Write(file);
                Load();
            }
            catch
            {
                Kiln.Dispose();         // the next one waits for it
                throw;
            }
        }

        private void Load()
        {
            _mod = Kiln.Load<Empty>(new ModManifest("refined-bodies"));
            Kiln.Step();
            Assert.True(_mod.IsLoaded, _mod.Error ?? Kiln.DumpLogs());
            Kiln.As(_mod, () =>
            {
                Settings = Config.Register<ClientSettings>(ConfigKind.Client);
                Bounce = new BounceSetting(Settings, (bones, strength) => { Told.Add((bones, strength)); return There; }, () => Events.Enqueue(new BounceSaveEvent()));
                Bounce.Edited += () => Edits++;
                Events.On<BounceSaveEvent>(_ => Bounce.Save(Now));
            });
        }

        public void Stop()
        {
            Kiln.As(_mod, () => Bounce.Save(Now, atOnce: true));
            Kiln.Unload(_mod);
        }

        public void Write(string text) => System.IO.File.WriteAllText(File, text);
        public void Dispose() => Kiln.Dispose();
    }

    [Fact]
    public void The_whole_slider_is_0_to_4_for_Kiln_and_counts_before_anything_is_saved()
    {
        using var pc = new Pc();
        Assert.Equal([("body-bones", 1f)], pc.Told);
        Assert.Equal((100, "1"), (pc.Bounce.Percent, pc.InFile));
        for (var percent = 0; percent <= 400; percent += 10)
        {
            if (percent == 100) pc.Bounce.Choose(5);
            pc.Bounce.Choose(percent);
            Assert.Equal(("body-bones", percent / 100f), pc.Told[^1]);
            Assert.Equal(percent, pc.Bounce.Percent);
        }
        Assert.Equal("1", pc.InFile);                       // no step ran since
        pc.Bounce.Choose(900);
        pc.Bounce.Choose(-5);
        Assert.Equal(0f, pc.Told[^1].Strength);
        Assert.All(pc.Told, t => Assert.InRange(t.Strength, 0f, 4f));
    }

    [Fact]
    public void The_choice_is_there_again_after_a_restart()
    {
        string file;
        using (var pc = new Pc())
        {
            pc.Bounce.Choose(130);
            pc.Kiln.Step();
            Assert.Equal("1.3", pc.InFile);
            Assert.Null(pc.Bounce.NotSaved);
            pc.Bounce.Choose(170);                          // the game closes before the next step
            pc.Stop();
            Assert.Equal("1.7", pc.InFile);
            file = File.ReadAllText(pc.File);
        }
        using var again = new Pc(file);
        Assert.Equal((170, 1.7f), (again.Bounce.Percent, Assert.Single(again.Told).Strength));
    }

    [Fact]
    public void A_moving_slider_is_written_ten_times_a_second_at_most_and_its_last_place_stays()
    {
        using var pc = new Pc();
        var written = new List<string>();
        for (var i = 1; i <= 40; i++)
        {
            pc.Bounce.Choose(100 + i * 5);
            pc.Now += 10;
            pc.Kiln.Step();
            if (written.LastOrDefault() != pc.InFile) written.Add(pc.InFile);
        }
        Assert.InRange(written.Count, 2, 5);
        pc.Now += 100;
        pc.Kiln.Step();
        Assert.Equal((300, "3"), (pc.Bounce.Percent, pc.InFile));
        Assert.Equal(0, pc.Edits);
    }

    [Fact]
    public void A_change_in_the_file_counts_while_the_game_runs()
    {
        using var pc = new Pc();
        pc.Write("""{ "springStrength": 2.5 }""");
        pc.Kiln.StepUntil(() => pc.Bounce.Percent == 250, 1000, TimeSpan.FromMilliseconds(10));
        Assert.Equal((250, 2.5f, 1), (pc.Bounce.Percent, pc.Told[^1].Strength, pc.Edits));

        // the slider has moved on when an older file is read
        pc.Bounce.Choose(300);
        pc.Write("""{ "springStrength": 0.5 }""");
        pc.Kiln.Run(pc.Settings.Reload);
        Assert.Equal((300, 3f), (pc.Bounce.Percent, pc.Told[^1].Strength));
        pc.Now += 100;
        pc.Kiln.Step();
        Assert.Equal("3", pc.InFile);
    }

    [Theory]
    [InlineData("not json", 1f)]
    [InlineData("""{ "springStrength": 3""", 1f)]
    [InlineData("""{ "springStrength": "NaN" }""", 1f)]
    [InlineData("""{ "springStrength": null }""", 1f)]
    [InlineData("{}", 1f)]
    [InlineData("""{ "springStrength": 99 }""", 4f)]
    [InlineData("""{ "springStrength": -1 }""", 0f)]
    public void A_damaged_file_or_a_number_out_of_range_does_no_harm(string text, float strength)
    {
        using var pc = new Pc(text);
        Assert.Equal(strength, Assert.Single(pc.Told).Strength);
        pc.Bounce.Choose(150);
        pc.Kiln.Step();
        Assert.Equal("1.5", pc.InFile);
    }

    [Fact]
    public void A_file_damaged_while_the_game_runs_changes_nothing()
    {
        using var pc = new Pc("""{ "springStrength": 2 }""");
        pc.Write("{ \"spring");
        pc.Kiln.Run(pc.Settings.Reload);
        Assert.Equal((200, 1), (pc.Bounce.Percent, pc.Told.Count));
    }

    [Fact]
    public void Kiln_is_told_again_until_the_bones_are_there_then_never_without_a_change()
    {
        using var pc = new Pc("""{ "springStrength": 2 }""");
        pc.There = false;
        pc.Bounce.Choose(210);
        pc.Told.Clear();
        for (var now = 10_000; now < 13_000; now++) pc.Bounce.TellAgain(now);
        Assert.Equal([2.1f, 2.1f, 2.1f], pc.Told.Select(t => t.Strength));      // once a second, not at every frame
        pc.There = true;
        for (var now = 13_000; now < 20_000; now++) pc.Bounce.TellAgain(now);
        Assert.Equal(4, pc.Told.Count);
        pc.Bounce.Choose(220);
        Assert.Equal(5, pc.Told.Count);
    }

    // ---- the chat command ----

    [Theory]
    [InlineData("bounce", "0", 0)]
    [InlineData("bounce", "150", 150)]
    [InlineData("bounce", "150%", 150)]
    [InlineData("springs", "400", 400)]
    [InlineData("spring", "37", 37)]
    [InlineData("Bounce", "OFF", 0)]
    [InlineData("springs", "default", 100)]
    [InlineData("bounce", "reset", 100)]
    [InlineData("bounce", null, null)]
    public void Chat_words_become_percent(string what, string? number, int? percent)
    {
        Assert.True(FigureCommand.ReadBounce(what, number, null, out var read));
        Assert.Equal(percent, read);
    }

    [Theory]
    [InlineData("401", null)]
    [InlineData("-10", null)]
    [InlineData("1.5", null)]
    [InlineData("99999999999", null)]
    [InlineData("%", null)]
    [InlineData("much", null)]
    [InlineData("150", "200")]
    public void Anything_else_says_what_one_can_type(string number, string? last) =>
        Assert.Contains("/figure bounce and a number from 0 to 400", Assert.Throws<CommandException>(() => FigureCommand.ReadBounce("bounce", number, last, out _)).Message);

    [Fact]
    public void The_other_words_are_as_before_and_help_names_the_bounce()
    {
        foreach (var what in new[] { null, "off", "bandages", "waist", "breastSize", "contours", "strong", "help" })
            Assert.False(FigureCommand.ReadBounce(what, "10", null, out _));
        var help = Assert.Throws<CommandException>(() => FigureCommand.Read(Book, BodyType.Female, new int[Book.Parts.Count], "help", null)).Message;
        Assert.Contains("/figure bounce", help);
        Assert.Contains("/figure bandages", help);
    }

    [Fact]
    public void A_guests_own_game_is_told_and_keeps_it()
    {
        var sent = new List<int>();
        Func<Func<SetBounce, bool>?> to = () => m => { sent.Add(m.Percent); return true; };
        Assert.Equal("Bounce is at 250% on your PC.", RefinedBodiesMod.ToGuest(250, to));
        Assert.Equal("Bounce is off on your PC: nothing springs.", RefinedBodiesMod.ToGuest(0, to));
        Assert.Equal("Bounce is at 100% on your PC, as usual.", RefinedBodiesMod.ToGuest(100, to));
        Assert.Contains("Sculpt tab", RefinedBodiesMod.ToGuest(null, to));
        Assert.Equal([250, 0, 100], sent);
        Assert.Contains("1.1.1", Assert.Throws<CommandException>(() => RefinedBodiesMod.ToGuest(50, () => null)).Message);
        Assert.Contains("Try again", Assert.Throws<CommandException>(() => RefinedBodiesMod.ToGuest(50, () => _ => false)).Message);
    }

    [Fact]
    public void The_message_arrives_as_sent_and_a_wrong_number_is_refused()
    {
        foreach (var percent in new[] { 0, 100, 127, 128, 400 })
        {
            var w = new NetWriter();
            new SetBounce(percent).Encode(w);
            var r = new NetReader([.. w.ToArray(), 0, 0]);
            Assert.Equal(percent, SetBounce.Decode(ref r).Percent);
        }
        Assert.Throws<NetFormatException>(() =>
        {
            var r = new NetReader(new NetWriter().VarUInt(401).ToArray());
            SetBounce.Decode(ref r);
        });
    }

    [Fact]
    public void A_server_neither_has_nor_keeps_the_setting_and_needs_no_ready_character_for_the_command()
    {
        using var kiln = new KilnHarness();
        var mod = kiln.Load<RefinedBodiesMod>();
        kiln.Step();
        Assert.True(mod.IsLoaded, mod.Error ?? kiln.DumpLogs());
        var ada = kiln.Players.Join("Ada");
        kiln.Step(3);
        Assert.Contains("needs Refined Bodies 1.1.1", kiln.RunCommand(ada, "/figure bounce 150").Error);
        Assert.Contains("Your PC keeps that", string.Join(' ', kiln.RunCommand(ada, "/figure springs").Output));
        kiln.Step(3);
        Assert.True(File.Exists(Path.Combine(kiln.ConfigDirectory, "refined-bodies-server.json")));
        Assert.False(File.Exists(Path.Combine(kiln.ConfigDirectory, "refined-bodies-client.json")));
        Assert.Null(Config.Find("refined-bodies-client"));
    }
}

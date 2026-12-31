// SPDX-License-Identifier: MIT
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Kiln;
using RefinedBodies.Editor;
using RefinedBodies.Figure;
using RefinedBodies.Net;

namespace RefinedBodies.Offline;

/// <summary>The tab as Kiln gets it: its height, its pictures, its words, and its rows for tools/draw_tab.py, which draws them the way
/// Kiln's native side does.</summary>
[Collection("words")]       // the player's language is one for the whole program
public sealed class TabTests(ITestOutputHelper output)
{
    private static readonly FigureBook Book = FigureBook.Embedded;
    private static readonly Where[] Screens = [Where.Creator, Where.OwnWorld, Where.Server];

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void Every_page_fits_with_and_without_its_pictures(string language)
    {
        In(language, () =>
        {
            foreach (var where in Screens)
                foreach (var body in new[] { BodyType.Female, BodyType.Male })
                    for (var page = 0; page <= Book.Pages.Count + 1; page++)
                        foreach (var faceFits in new[] { true, false })
                        {
                            var state = State(where, body, page) with { FaceFits = faceFits };
                            var tab = Build(state, page == 0);
                            var height = Height(tab.Rows);
                            if (faceFits && body == BodyType.Male) output.WriteLine($"{where}, page {page}: {height} units high");
                            Assert.InRange(height, page == 0 ? FigureTab.Room - 1 : 300, FigureTab.Room);
                            Assert.InRange(Height(Build(state with { Note = "a note" }, page == 0).Rows), height + 40, 805.01f);       // more than that scrolls
                            Assert.Equal(tab.Rows.Count, tab.Rows.Select(r => r.Id).Distinct().Count());
                            Assert.All(tab.Rows.OfType<EditorTilesRow>().SelectMany(r => r.Tiles), t => Assert.False(string.IsNullOrWhiteSpace(t.Label)));
                            Assert.Equal(where != Where.Creator, tab.Rows.Any(r => r is EditorButtonRow { Id: "keep", Small: true }));
                            Assert.True(tab.Rows[0] is EditorTilesRow { TextTabs: true } names && names.SelectedIndex == page && names.Tiles.Count == Book.Pages.Count + 2);
                            if (page > 0) continue;

                            // a tile is as high without its picture, and a picture has its tile's form: Kiln stretches it
                            var tiles = tab.Rows.OfType<EditorTilesRow>().Single(r => r.Id == "picks");
                            Assert.Equal((3, 6), (tiles.Columns, tiles.Tiles.Count));
                            Assert.InRange(High(tiles), 270, 320);
                            Assert.Equal(height, Height(Build(state, false).Rows));
                            var form = (FigureTab.Width(where) - 16) / 3f / High(tiles);
                            Assert.All(tiles.Tiles, t => Assert.Equal(form, t.Image!.Width / (float)t.Image.Height, 0.01f));
                            // two sets, the one shown and the next, fit what Kiln keeps for a mod
                            Assert.True(2 * tiles.Tiles.Sum(t => t.Image!.Rgba8.Length) < 16 << 20);
                        }
        });
    }

    [Fact]
    public void The_pages_are_written_for_the_drawing()
    {
        Directory.CreateDirectory(Path.Combine(Look.Folder, "tab"));
        var pages = new List<object>();
        void Add(string name, string language, TabState state, bool pictures = true) => In(language, () => pages.Add(new
        {
            name, width = FigureTab.Width(state.Where), title = FigureTab.Title,
            rows = Build(state, pictures).Rows.Select(r => Row(r, $"{state.Where}-{state.Body}")).ToArray(),
        }));
        foreach (var (where, body, language) in new[]
                 {
                     (Where.Creator, BodyType.Female, "en"), (Where.OwnWorld, BodyType.Male, "en"),
                     (Where.OwnWorld, BodyType.Female, "de"), (Where.Creator, BodyType.Male, "de"),
                 })
            for (var page = 0; page <= Book.Pages.Count + 1; page++)
                Add($"{(where == Where.Creator ? "creator" : "barber")}, {language}", language, State(where, body, page));
        Add("no pictures yet", "en", State(Where.Creator, BodyType.Female, 0), pictures: false);
        Add("a face without a version", "de", State(Where.Creator, BodyType.Male, 0) with { FaceFits = false });
        Add("a server without the mod", "en", State(Where.Server, BodyType.Male, 0) with { Ready = false, Unsaved = false, Note = Words.English("note.noMod") });
        Add("the large figure shows nothing", "de", State(Where.Creator, BodyType.Female, 1) with { Note = Words.Read(Text("de"))["note.unseen"] });
        Add("nothing to keep", "de", State(Where.OwnWorld, BodyType.Male, 0) with { Unsaved = false });
        File.WriteAllText(Path.Combine(Look.Folder, "tab", "tab.json"), JsonSerializer.Serialize(pages));
    }

    [Fact]
    public void Every_language_has_every_word()
    {
        var english = Words.Read(Text("en"));
        foreach (var key in Book.Pages.Select(p => "page." + p.Id).Concat(["page." + ContourBook.PageId, "backDefault"]).Concat(Book.Picks.Select(p => "figure." + p.Id)).Concat(Book.Parts.Select(p => "part." + p.Id)).Concat(ContourBook.Parts.Select(p => "contour." + p.Id)))
            Assert.True(english.ContainsKey(key), key);
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "locales")))
        {
            var words = Words.Read(File.ReadAllText(file));
            Assert.Equal(english.Keys.Order(), words.Keys.Order());
            foreach (var (key, text) in words)
            {
                Assert.False(string.IsNullOrWhiteSpace(text), $"{file}: {key}");
                Assert.Equal(Regex.Matches(english[key], @"\{\d\}").Select(m => m.Value), Regex.Matches(text, @"\{\d\}").Select(m => m.Value));
            }
        }
        // a server's own texts come back in the player's language, any other as it is
        In("de", () => Assert.Equal((Words.Read(Text("de"))["note.refused"], "too fast"), (Words.OfServer(english["note.refused"]), Words.OfServer("too fast"))));
    }

    [Fact]
    public void Every_figure_has_its_own_portrait()
    {
        var seen = new HashSet<string>();
        foreach (var body in new[] { BodyType.Female, BodyType.Male })
            foreach (var image in Portraits.Of(Book, body, (100, 100)))
            {
                Assert.Equal((200, 200), (image.Width, image.Height));
                Assert.True(seen.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(image.Rgba8.Span))));
            }
        Assert.Equal(12, seen.Count);
        // a tile of the pictures' own size has them as they are
        var whole = Portraits.Of(Book, BodyType.Female, (256, 384))[0];
        var (width, height, rgba) = Portraits.ReadPng(File.ReadAllBytes(Path.Combine(Look.Folder, "..", "data", "portrait-female-game.png")));
        Assert.Equal((512, 768, 664, 768), (whole.Width, whole.Height, width, height));
        for (var y = 0; y < height; y++) Assert.True(whole.Rgba8.Span.Slice(y * 512 * 4, 512 * 4).SequenceEqual(rgba.AsSpan((y * width + 76) * 4, 512 * 4)));
    }

    [Theory, InlineData((int)Where.Creator), InlineData((int)Where.OwnWorld)]
    public void The_name_covers_nobodys_hips_and_the_edge_cuts_no_head(int where)
    {
        var tile = FigureTab.Portrait(Book, State((Where)where, BodyType.Female, 0));
        var marks = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, int[]>>>(File.ReadAllText(Path.Combine(Look.Folder, "..", "data", "portraits.json")))!;
        foreach (var (sex, six) in marks)
        {
            Assert.Equal(Book.Picks.Select(p => p.Id).Order(), six.Keys.Order());
            var cuts = six.ToDictionary(m => m.Key, m => Portraits.Cut(six, m.Key, 664, 768, tile));
            var (left, _, wide) = Assert.Single(cuts.Values.Select(c => (c.Left, 0, c.Width)).Distinct());       // the same scale for all six
            Assert.Equal(664, 2 * left + wide, 0.01f);
            var name = wide * (tile.Height - Portraits.NameStrip) / tile.Width;
            Assert.All(six, m => Assert.InRange(m.Value[0] - cuts[m.Key].Top, 7.9f, 90));
            Assert.All(six, m => Assert.InRange(m.Value[1] - cuts[m.Key].Top + 9.9f, 0, name));
            Assert.All(cuts.Values, c => Assert.InRange(c.Top + wide * tile.Height / tile.Width, 1, 768.01f));
            // who is shorter still looks shorter
            Assert.Equal(six.OrderBy(m => m.Value[0]).Select(m => m.Value[0]), six.OrderBy(m => m.Value[0] - cuts[m.Key].Top).ThenBy(m => m.Value[0]).Select(m => m.Value[0]));
        }
    }

    [Fact]
    public void A_png_is_read_whichever_way_its_lines_are_packed()
    {
        const int width = 7, height = 10;
        var colours = new byte[width * height * 3];
        new Random(37).NextBytes(colours);
        int At(int x, int y) => x < 0 || y < 0 ? 0 : colours[y * width * 3 + x];
        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
            for (var y = 0; y < height; y++)
            {
                zlib.WriteByte((byte)(y % 5));
                for (var x = 0; x < width * 3; x++)
                {
                    int left = At(x - 3, y), up = At(x, y - 1), corner = At(x - 3, y - 1), guess = left + up - corner;
                    // of the PNG standard: the first of left, above and corner that is nearest to the guess
                    var nearest = new[] { left, up, corner }.MinBy(v => Math.Abs(guess - v));
                    zlib.WriteByte((byte)(At(x, y) - (y % 5) switch { 0 => 0, 1 => left, 2 => up, 3 => (left + up) / 2, _ => nearest }));
                }
            }
        using var file = new MemoryStream();
        Look.Png(file, width, height, colourType: 2, [packed.ToArray()[..20], packed.ToArray()[20..]]);
        var read = Portraits.ReadPng(file.ToArray());
        Assert.Equal((width, height), (read.Width, read.Height));
        Assert.Equal(colours, read.Rgba.Where((_, i) => i % 4 != 3));
        Assert.All(read.Rgba.Where((_, i) => i % 4 == 3), a => Assert.Equal(255, a));
    }

    private static readonly NewBody Bodies = new(() => [(BodyPartSlot.Chest, new LookItemRef(77), SkinLight.On)]);

    [Fact]
    public void Each_click_on_the_detail_goes_one_further_and_touches_only_what_changes()
    {
        var game = new EditorTests.Game { NewBody = Bodies, NewFace = Faces.Ours, Draft = Faces.Hers };
        var session = game.Open(Where.Creator);
        var shown = new List<(string, bool?, bool?)>();
        for (var i = 0; i < 5; i++)
        {
            var row = DetailRow(game, session)!;
            Assert.Equal(("Detail", 4, false), (row.Label, row.Choices.Count, row.Disabled));
            shown.Add((row.Choices[row.SelectedIndex], game.Shown.NewBody, game.Shown.NewFace));
            if (i == 1)
            {
                // the body was never touched: whoever keeps the character decides about it as before
                session.Close(applied: true, Guid.NewGuid());
                Assert.Equal(Choice.None with { NewFace = false }, Assert.Single(game.Remembered).Item2);
                session.Open(Where.Creator, new());
                DetailRow(game, session)!.OnSelect!(1);
            }
            row.OnSelect!((row.SelectedIndex + 1) % 4);     // as Kiln does
        }
        Assert.Equal([("Body and face", true, true), ("Body only", true, false), ("Face only", false, true), ("Off", false, false), ("Body and face", true, true)], shown);
    }

    [Fact]
    public void The_detail_offers_what_the_package_and_the_face_have()
    {
        (string, string)? Of(NewBody bodies, NewFace faces, CharacterLook look)
        {
            var game = new EditorTests.Game { NewBody = bodies, NewFace = faces, Draft = look };
            var row = DetailRow(game, game.Open(Where.Creator));
            return row is null ? null : (row.Label, string.Join(", ", row.Choices));
        }
        NewBody none = new(() => []);
        Assert.Null(Of(none, Faces.None, Faces.Hers));
        Assert.Equal(("Detail", "Body only, Off"), Of(Bodies, Faces.None, Faces.Hers));
        Assert.Equal(("Detail", "Face only, Off"), Of(none, Faces.Ours, Faces.Hers));
        Assert.Equal(("Detail (none for this face)", "Body only, Off"), Of(Bodies, Faces.Ours, Faces.Other));
        Assert.Equal(("Detail (none for this face)", "Off"), Of(none, Faces.Ours, Faces.Other));

        // off is off for the next face too, and on is on
        var game = new EditorTests.Game { NewBody = Bodies, NewFace = Faces.Ours, Draft = Faces.Other };
        var session = game.Open(Where.Creator);
        DetailRow(game, session)!.OnSelect!(1);
        Assert.Equal((false, false), (game.Shown.NewBody, game.Shown.NewFace));
        DetailRow(game, session)!.OnSelect!(0);
        Assert.Equal((true, true), (game.Shown.NewBody, game.Shown.NewFace));
    }

    private static EditorChoiceRow? DetailRow(EditorTests.Game game, EditorSession session) =>
        FigureTab.Build(Book, game.Shown, null, session).Rows.OfType<EditorChoiceRow>().SingleOrDefault();

    [Theory]
    [InlineData(-42, -1, -45)]
    [InlineData(-42, 1, -40)]
    [InlineData(13, -1, 10)]
    [InlineData(13, 1, 15)]
    public void An_off_grid_value_has_an_exact_label_and_steps_to_the_next_mark(int waist, int direction, int expected)
    {
        var values = new int[Book.Parts.Count];
        values[Book.Find("waist")] = waist;
        var game = new EditorTests.Game { Character = Book.With(BodyShape.Normal, values) };
        var session = game.Open(Where.OwnWorld);
        game.Answer();
        session.Turn(1);
        var tab = FigureTab.Build(Book, game.Shown, null, session);
        var slider = tab.Rows.OfType<EditorSliderRow>().Single(s => s.Id == "part-waist");
        Assert.Equal(waist, slider.Value);
        Assert.Equal(0, (slider.Value - slider.Min) % slider.Step);
        slider.OnChange!(slider.Value + direction * slider.Step);
        Assert.Equal(expected, game.Shown.Values[Book.Find("waist")]);
    }

    [Fact]
    public void The_row_below_the_sliders_puts_the_page_back_to_the_figure()
    {
        var game = new EditorTests.Game();
        var session = game.Open(Where.Creator);
        session.Pick(3);
        session.Turn(1);
        EditorButtonRow Row() => FigureTab.Build(Book, game.Shown, null, session).Rows.OfType<EditorButtonRow>().Single();
        Assert.Equal(("back", "Back to Athletic", true), (Row().Id, Row().Label, Row().Disabled));
        session.Slide(Book.Find("calves"), 100);
        Assert.True(Row().Disabled);                                        // that one is on another page
        session.Slide(Book.Find("waist"), 100);
        session.Slide(Book.Find("chest"), 100);
        Assert.False(Row().Disabled);
        Row().OnClick!();
        Assert.True(Row().Disabled);
        var figure = Book.Picks[3].For(game.Shown.Body);
        Assert.Equal((figure[Book.Find("waist")], figure[Book.Find("chest")], 100),
            (game.Shown.Values[Book.Find("waist")], game.Shown.Values[Book.Find("chest")], game.Shown.Values[Book.Find("calves")]));
    }

    private static EditorTab Build(TabState state, bool pictures) =>
        FigureTab.Build(Book, state, pictures ? Portraits.Of(Book, state.Body, FigureTab.Portrait(Book, state)) : null, new EditorSession(Book, new EditorTests.Game()));

    // on the pages with sliders two of them are off the figure
    private static TabState State(Where where, BodyType body, int page)
    {
        var figure = where == Where.Creator ? 1 : 4;
        int[] values = [.. Book.Picks[figure].For(body)];
        var contours = ContourBook.Zero();
        if (page > 0 && page <= Book.Pages.Count) foreach (var part in Book.Pages[page - 1].Parts.TakeLast(2)) values[part] = -65;
        else if (page == Book.Pages.Count + 1) foreach (var part in ContourBook.ForBody(body).TakeLast(2)) contours[part] = 35;
        return new TabState(where, body, ContourBook.With(Book.With(BodyShape.Normal, values), contours, _ => []), values, figure, page, true, true, true, true, true, "", contours);
    }

    private static string Text(string language) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "locales", language + ".json"));

    private static void In(string language, Action what)
    {
        var words = Words.Read(Text(language));
        Words.Player = key => words[key];
        try { what(); }
        finally { Words.Player = null; }
    }

    // As native/services/characters/character_editor_core.cpp of 0.2.0-dev.33.43 lays rows out: 10 between rows. A line of text is 30 high, small or not
    // (measured in a picture of the game, 12-29).
    private static float Height(IReadOnlyList<EditorRow> rows)
    {
        const float text = 30;
        return rows.Sum(row => 10 + row switch
        {
            EditorTilesRow { TextTabs: true } => 40,
            EditorTilesRow t => (t.Label.Length > 0 ? text + 10 : 0) + (t.Tiles.Count + t.Columns - 1) / t.Columns * (High(t) + 8) - 8,
            EditorSliderRow s => s.Small ? 56 : 84,
            EditorChoiceRow c => c.Small ? 56 : 84,
            EditorButtonRow b => b.Small ? 56 : 84,
            EditorLabelRow => text,
            _ => throw new NotSupportedException(row.GetType().Name),
        }) - 10;
    }

    /// <summary>The height a tile really gets: Kiln's set_tab cuts what is asked for, at 432 (at 180 before 0.2.0-dev.33.43), and stretches the picture to it.</summary>
    private static float High(EditorTilesRow row) => 72 * Math.Clamp(row.TileAspect, 0.4f, 6);

    private static object Row(EditorRow row, string pictures) => row switch
    {
        EditorTilesRow { TextTabs: true } t => new { kind = "tabs", names = t.Tiles.Select(tile => tile.Label).ToArray(), t.SelectedIndex },
        EditorTilesRow t => new
        {
            kind = "tiles", t.Label, t.Columns, t.TileAspect, t.SelectedIndex, t.Disabled,
            tiles = t.Tiles.Select((tile, i) =>
            {
                if (tile.Image is { } image) Look.Save($"tab/{pictures}-{i}.png", image.Width, image.Height, image.Rgba8.Span);
                return new { tile.Label, color = Rgb(tile.Color), image = tile.Image is null ? null : $"{pictures}-{i}.png" };
            }).ToArray(),
        },
        EditorSliderRow s => new { kind = "slider", s.Label, s.Min, s.Max, s.Value, s.Disabled },
        EditorChoiceRow c => new { kind = "choice", c.Label, value = c.Choices[c.SelectedIndex], c.Disabled },
        EditorButtonRow b => new { kind = "button", b.Label, b.Small, b.Disabled },
        EditorLabelRow l => new { kind = "label", l.Label, color = Rgb(l.Color) },
        _ => throw new NotSupportedException(row.GetType().Name),
    };

    private static int[]? Rgb(Color? color) => color is { } c ? [c.R, c.G, c.B] : null;
}

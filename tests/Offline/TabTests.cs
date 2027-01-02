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

/// <summary>The four tabs as Kiln gets them: their height, pictures, words and cameras, and their rows for tools/draw_tab.py, which draws them the way
/// Kiln's native side does.</summary>
[Collection("words")]       // the player's language is one for the whole program
public sealed class TabTests(ITestOutputHelper output)
{
    private static readonly FigureBook Book = FigureBook.Embedded;
    private static readonly Where[] Screens = [Where.Creator, Where.OwnWorld, Where.Server];

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void Every_page_of_every_tab_fits_on_every_screen(string language)
    {
        var heights = new SortedDictionary<string, float>(StringComparer.Ordinal);
        In(language, () =>
        {
            foreach (var state in States())
                foreach (var tab in Tabs.All(Book, state, null, Session()))
                {
                    var page = tab.Id == FigureTab.Id ? "" : tab.Id == BuildTab.Id ? " " + Book.Pages[state.Build].Id : tab.Id == FaceTab.Id ? " " + FaceBook.Pages[state.FacePage].Id : state.Sculpt == SculptTab.Lower ? " lower" : " upper";
                    var height = Height(tab.Rows);
                    Assert.InRange(height, tab.Id == FigureTab.Id ? Tabs.Room - 1 : 300, Tabs.Room);
                    heights[$"{tab.Id[(tab.Id.IndexOf('.') + 1)..]}{page}, {state.Where}, {state.Body}"] = height;
                    // no note and no answer moves a row: Kiln would draw them in another place under the pointer
                    Assert.Equal(height, Height(Tabs.All(Book, state with { Note = "a note", Ready = false, LowerKept = false, FaceKept = false }, null, Session()).Single(t => t.Id == tab.Id).Rows));

                    Assert.Equal(tab.Rows.Count, tab.Rows.Select(r => r.Id).Distinct().Count());
                    Assert.All(tab.Rows.OfType<EditorTilesRow>().SelectMany(r => r.Tiles), t => Assert.False(string.IsNullOrWhiteSpace(t.Label)));
                    Assert.All(tab.Rows.OfType<EditorSliderRow>(), r => Assert.True(r.Small));
                    Assert.All(tab.Rows.OfType<EditorButtonRow>(), r => Assert.True(r.Small));
                    Assert.All(tab.Rows.OfType<EditorChoiceRow>(), r => Assert.InRange(r.SelectedIndex, 0, r.Choices.Count - 1));
                    Assert.Equal("head", tab.Rows[0].Id);
                    Assert.Equal(state.Where != Where.Creator, tab.Rows[^1].Id == "keep");
                }
        });
        foreach (var (what, height) in heights) output.WriteLine($"{what}: {height:0.#} of {Tabs.Room}");
    }

    [Theory, InlineData((int)Where.Creator), InlineData((int)Where.OwnWorld)]
    public void A_portrait_has_the_form_of_its_tile_and_the_tile_is_as_high_without_it(int where)
    {
        foreach (var body in new[] { BodyType.Female, BodyType.Male })
        {
            var state = State((Where)where, body);
            EditorTilesRow Tiles(bool pictures) => Build(state, pictures).Rows.OfType<EditorTilesRow>().Single(r => r.Id == "picks");
            var tiles = Tiles(true);
            Assert.Equal((3, 6), (tiles.Columns, tiles.Tiles.Count));
            Assert.InRange(High(tiles), 220, 320);
            Assert.Equal(High(tiles), High(Tiles(false)));
            var form = (Tabs.Width(state.Where) - 16) / 3f / High(tiles);
            Assert.All(tiles.Tiles, t => Assert.Equal(form, t.Image!.Width / (float)t.Image.Height, 0.01f));
            // two sets, the one shown and the next, and the icons fit what Kiln keeps for a mod
            Assert.True(2 * tiles.Tiles.Sum(t => t.Image!.Rgba8.Length) + TabIcons.All.Sum(i => i.Rgba8.Length) < 16 << 20);
        }
    }

    [Fact]
    public void Four_tabs_stand_after_Body_with_an_icon_and_a_name_each_also_between_two_visits()
    {
        foreach (var tabs in new[] { Tabs.All(Book, State(Where.Creator, BodyType.Female), null, Session()), Tabs.Empty() })
        {
            Assert.Equal(["refined-bodies.figure", "refined-bodies.build", "refined-bodies.sculpt", "refined-bodies.face"], tabs.Select(t => t.Id));
            Assert.Equal(Tabs.Ids, tabs.Select(t => t.Id));
            Assert.Equal(["Figure", "Build", "Sculpt", "Face"], tabs.Select(t => t.Title));
            Assert.Equal([20, 21, 22, 23], tabs.Select(t => t.Order));
            Assert.All(tabs, t => Assert.Equal((EditorTabPlace.After(EditorTabRef.Body), CharacterEditorShow.Both), (t.Place, t.Modes)));
            Assert.Equal(TabIcons.All, tabs.Select(t => t.IconImage!));
        }
        foreach (var icon in TabIcons.All)
        {
            var pixels = icon.Rgba8.Span.ToArray().Chunk(4).ToArray();
            Assert.Equal((64, 64), (icon.Width, icon.Height));
            // one colour, as much of it as of the alpha: the game adds it to what is behind, so an empty pixel with a colour would shine
            Assert.All(pixels, p => Assert.All(new[] { (p[0], 0xf2), (p[1], 0xe4), (p[2], 0xc6) }, c => Assert.InRange(c.Item1, Math.Max(0, c.Item2 * p[3] / 255 - 1), Math.Min(p[3], c.Item2 * p[3] / 255 + 1))));
            Assert.True(pixels.Count(p => p is [0, 0, 0, 0]) > 2000);
            Assert.DoesNotContain(pixels, p => p[3] == 0 && (p[0] | p[1] | p[2]) != 0);
            Assert.Single(pixels.Where(p => p[3] == 255).Select(p => (p[0], p[1], p[2])).Distinct());
            Assert.All(pixels, p => Assert.True(p[0] <= p[3] && p[1] <= p[3] && p[2] <= p[3]));      // colour times alpha
            Assert.InRange(pixels.Count(p => p[3] > 127), 500, 2000);
            Assert.All(Enumerable.Range(0, 64), i => Assert.Equal((0, 0, 0, 0), (pixels[i][3], pixels[63 * 64 + i][3], pixels[i * 64][3], pixels[i * 64 + 63][3])));
        }
        Assert.Equal(4, TabIcons.All.Select(i => Convert.ToHexString(i.Rgba8.Span)).Distinct().Count());
    }

    [Fact]
    public void The_camera_goes_to_the_head_for_its_sliders_and_back_for_all_others()
    {
        var game = new EditorTests.Game();
        var session = game.Open(Where.Creator);
        CharacterEditorCamera[] Cameras() => [.. Tabs.All(Book, game.Shown, null, session).Select(t => t.Camera)];
        CharacterEditorCamera[] body = [CharacterEditorCamera.FullBody, CharacterEditorCamera.FullBody, CharacterEditorCamera.FullBody, CharacterEditorCamera.Eyes];
        Assert.Equal(body, Cameras());
        Pages(BuildTab.Build(Book, game.Shown, session)).OnSelect!(2);
        Assert.Equal(["part-head", "part-neck", "part-neckLength"], BuildTab.Build(Book, game.Shown, session).Rows.OfType<EditorSliderRow>().Select(r => r.Id));
        Assert.Equal([CharacterEditorCamera.FullBody, CharacterEditorCamera.Head, CharacterEditorCamera.FullBody, CharacterEditorCamera.Eyes], Cameras());
        Pages(SculptTab.Build(Book, game.Shown, session)).OnSelect!(1);                             // the pages of the two tabs turn apart
        Assert.Equal((2, 1), (game.Shown.Build, game.Shown.Sculpt));
        Pages(BuildTab.Build(Book, game.Shown, session)).OnSelect!(1);
        Assert.Equal(body, Cameras());
        foreach (var (page, camera) in new[] { (1, CharacterEditorCamera.Eyes), (2, CharacterEditorCamera.Head), (5, CharacterEditorCamera.Head), (0, CharacterEditorCamera.Eyes) })
        {
            Pages(FaceTab.Build(Book, game.Shown, session)).OnSelect!(page);
            Assert.Equal((page, 1, 1, camera), (game.Shown.FacePage, game.Shown.Build, game.Shown.Sculpt, Cameras()[3]));
        }
        session.TurnFace(4);
        session.TurnFace(6);
        session.TurnBuild(3);
        session.TurnSculpt(-1);
        Assert.Equal((1, 1), (game.Shown.Build, game.Shown.Sculpt));
        Assert.Equal(4, game.Shown.FacePage);
        session.Open(Where.Creator, new());
        Assert.Equal((0, 0, 0), (game.Shown.Build, game.Shown.Sculpt, game.Shown.FacePage));
    }

    [Fact]
    public void The_first_line_and_the_pages_of_all_tabs_count_what_is_off_the_figure()
    {
        var game = new EditorTests.Game { Draft = Faces.Hers, NewFace = Faces.Ours };
        var session = game.Open(Where.Creator);
        string Line() => Assert.Single(Tabs.All(Book, game.Shown, null, session).Select(t => t.Rows[0].Label).Distinct());
        string[] Names(EditorTab tab) => [.. Pages(tab).Tiles.Select(t => t.Label)];
        EditorButtonRow All() => Build(game.Shown, false, session).Rows.OfType<EditorButtonRow>().Single(r => r.Id == "reset-all");
        int Marked() => Build(game.Shown, false, session).Rows.OfType<EditorTilesRow>().Single().SelectedIndex;

        session.Pick(3);
        Assert.Equal(("Athletic, unchanged", true, 3), (Line(), All().Disabled, Marked()));
        session.Slide(Book.Find("waist"), 95);
        Assert.Equal(("Athletic, 1 slider changed", false, 3), (Line(), All().Disabled, Marked()));  // it still counts from there
        session.Slide(Book.Find("feet"), 95);
        session.SlideContour(ContourBook.HipWidth, 30);
        session.SlideContour(ContourBook.GluteLift, 30);
        session.SlideContour(ContourBook.BreastLift, 30);
        Assert.Equal("Athletic, 5 sliders changed", Line());
        session.SlideFace(FaceBook.Find("noseLength"), 30);
        session.SlideFace(FaceBook.Find("earSize"), 30);
        session.SlideFace(FaceBook.Find("earPoint"), 30);
        Assert.Equal("Athletic, 8 sliders changed", Line());
        Assert.Equal(["EYES", "BROWS", "NOSE 1", "CHEEKS 2", "MOUTH", "JAW"], Names(FaceTab.Build(Book, game.Shown, session)));
        Assert.Equal(["TORSO (1)", "LIMBS (1)", "HEAD & NECK"], Names(BuildTab.Build(Book, game.Shown, session)));
        Assert.Equal(["GLUTES & HIPS (2)", "BUST & MOTION (1)"], Names(SculptTab.Build(Book, game.Shown, session)));

        Assert.Equal("Reset everything to Athletic", All().Label);
        All().OnClick!();
        Assert.Equal(("Athletic, unchanged", true, 3), (Line(), All().Disabled, Marked()));
        Assert.Equal(Book.Picks[3].Female, Book.Values(game.Draft!.Shape));
        Assert.Empty(game.Draft.Shape.OwnBones);                                                    // the contours and the face too
        Assert.Equal(FaceBook.Zero(), game.Shown.Face);
        game.Draft = game.Draft with { Body = BodyType.Male, Preset = Faces.His.Preset };             // the whole figure again: it follows the sex
        session.Follow();
        Assert.Equal(Book.Picks[3].Male, game.Shown.Values);
        Assert.Equal("Athletic, unchanged", Line());
        Assert.Equal(["GLUTES & HIPS", "MALE & MOTION"], Names(SculptTab.Build(Book, game.Shown, session)));
        In("de", () => Assert.Equal(["GESÄSS & HÜFTE", "MANN & BEWEGUNG"], Names(SculptTab.Build(Book, game.Shown, session))));
    }

    [Fact]
    public void The_pages_of_the_face_are_written_for_the_drawing() => Draw("tab-face", add =>
    {
        // what a player could have made: a ready face with some sliders moved on
        static TabState Made(Where where, BodyType body, int page)
        {
            var pick = where == Where.Creator ? 3 : 2;
            int[] face = [.. FacePicks.Embedded.For(body)[pick].Values];
            if (where == Where.Creator) face[FaceBook.Find("eyeDepth")] = -15;
            return Plain(where, body) with { Face = face, FacePage = page, Unsaved = true };
        }
        foreach (var language in new[] { "en", "de" })
            foreach (var where in new[] { Where.Creator, Where.OwnWorld })
                foreach (var body in new[] { BodyType.Female, BodyType.Male })
                    for (var page = 0; page < FaceBook.Pages.Count; page++) add($"{page + 1}-{FaceBook.Pages[page].Id}", language, Made(where, body, page), "face", true);
        foreach (var language in new[] { "en", "de" })
        {
            add("x-1-nothing-changed", language, Plain(Where.Creator, BodyType.Female), "face", true);
            add("x-2-the-games-face", language, Made(Where.Creator, BodyType.Female, 2) with { NewFace = false }, "face", true);
            add("x-3-a-face-without-a-version", language, Plain(Where.OwnWorld, BodyType.Male) with { FacePage = 2, FaceFits = false }, "face", true);
            add("x-4-server-with-an-older-mod", language, Made(Where.Server, BodyType.Female, 3) with { FaceKept = false, Unsaved = false }, "face", true);
            add("x-5-server-without-the-mod", language, Plain(Where.Server, BodyType.Male) with { Ready = false, Note = Words.Read(Text(language))["note.noMod"] }, "face", true);
        }
    });

    [Fact]
    public void The_pages_are_written_for_the_drawing() => Draw("tab-v2", add =>
    {
        void Add(string name, string language, TabState state, string tab, bool pictures = true) => add(name, language, state, tab, pictures);
        foreach (var language in new[] { "en", "de" })
            foreach (var where in new[] { Where.Creator, Where.OwnWorld })
                foreach (var body in new[] { BodyType.Female, BodyType.Male })
                {
                    Add("1-figure", language, State(where, body), "figure");
                    for (var page = 0; page < Book.Pages.Count; page++) Add($"2-build-{page + 1}-{Book.Pages[page].Id}", language, State(where, body, page), "build");
                    for (var page = 0; page < SculptTab.PageCount; page++) Add($"3-sculpt-{page + 1}-{(page == 0 ? "glutes-hips" : body == BodyType.Male ? "male" : "bust")}", language, State(where, body, sculpt: page), "sculpt");
                }
        Add("x-no-pictures-yet", "en", State(Where.Creator, BodyType.Female), "figure", pictures: false);
        Add("x-nothing-changed", "en", Plain(Where.OwnWorld, BodyType.Female), "figure");
        Add("x-nothing-changed-sculpt", "en", Plain(Where.OwnWorld, BodyType.Female), "sculpt");
        Add("x-face-without-a-version", "de", State(Where.Creator, BodyType.Male) with { FaceFits = false }, "figure");
        foreach (var tab in new[] { "figure", "build", "sculpt", "face" })
            Add($"x-server-without-the-mod-{tab}", "en", Plain(Where.Server, BodyType.Male) with { Sculpt = SculptTab.Upper, Ready = false, Note = Words.English("note.noMod") }, tab);
        Add("x-server-with-an-older-mod", "de", State(Where.Server, BodyType.Female) with { LowerKept = false }, "sculpt");
        Add("x-server-with-an-older-mod", "en", State(Where.Server, BodyType.Female) with { LowerKept = false }, "sculpt");
        Add("x-large-figure-shows-nothing", "de", State(Where.Creator, BodyType.Female, 1) with { Note = Words.Read(Text("de"))["note.unseen"] }, "build");
    });

    private static void Draw(string into, Action<Action<string, string, TabState, string, bool>> fill)
    {
        var folder = Path.Combine(Look.Folder, into, "parts");
        Directory.CreateDirectory(folder);
        for (var i = 0; i < TabIcons.All.Count; i++) Look.Save($"{into}/parts/icon-{i}.png", TabIcons.Size, TabIcons.Size, TabIcons.All[i].Rgba8.Span);
        var pages = new List<object>();
        fill((name, language, state, tab, pictures) => In(language, () =>
        {
            var it = Tabs.All(Book, state, pictures ? Portraits.Of(Book, state.Body, FigureTab.Portrait(Book, state)) : null, Session()).Single(t => t.Id.EndsWith("." + tab, StringComparison.Ordinal));
            pages.Add(new
            {
                name, language, screen = state.Where == Where.Creator ? "creator" : "barber", body = state.Body.ToString().ToLowerInvariant(), width = Tabs.Width(state.Where), title = it.Title,
                icon = Tabs.Ids.ToList().IndexOf(it.Id), camera = it.Camera.ToString(), height = Height(it.Rows), rows = it.Rows.Select(r => Row(r, $"{state.Where}-{state.Body}")).ToArray(),
            });
        }));
        File.WriteAllText(Path.Combine(folder, "tabs.json"), JsonSerializer.Serialize(pages));
    }

    [Fact]
    public void Every_language_has_every_word()
    {
        var english = Words.Read(Text("en"));
        foreach (var key in Book.Pages.Select(p => "page." + p.Id).Concat(["page.lower", "page.bust", "page.male", "section.lower", "section.bust", "section.male", "status.none", "status.one", "status.many",
                     "reset", "resetTo", "resetAll", "keep", "bounce", "bandages.name", "bandages.on", "bandages.off", "note.oldServer", "note.oldServerFace", "note.gameFace", "note.otherFace", "wearDetailedFace"])
                     .Concat(FaceBook.Pages.SelectMany(p => new[] { "facePage." + p.Id, "faceSection." + p.Id })).Concat(FaceBook.Parts.Select(p => "facePart." + p.Id)).Concat(FacePicks.Embedded.For(BodyType.Female).Concat(FacePicks.Embedded.For(BodyType.Male)).Select(p => "faceShape." + p.Id)).Concat(SculptTab.Bounces.Select(b => "bounceAt." + b.Word))
                     .Concat(SculptBook.Embedded.For(BodyType.Female).Concat(SculptBook.Embedded.For(BodyType.Male)).Select(s => "sculpt." + s.Id)).Concat(Book.Picks.Select(p => "figure." + p.Id)).Concat(Book.Parts.Select(p => "part." + p.Id)).Concat(ContourBook.Parts.Select(p => "contour." + p.Id)))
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
        var tile = FigureTab.Portrait(Book, State((Where)where, BodyType.Female));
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
        Assert.Equal([("Body and face", true, true), ("Body only", true, false), ("Face only", false, true), ("Vanilla", false, false), ("Body and face", true, true)], shown);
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
        Assert.Equal(("Detail", "Body only, Vanilla"), Of(Bodies, Faces.None, Faces.Hers));
        Assert.Equal(("Detail", "Face only, Vanilla"), Of(none, Faces.Ours, Faces.Hers));
        Assert.Equal(("Detail (none for this face)", "Body only, Vanilla"), Of(Bodies, Faces.Ours, Faces.Other));
        Assert.Equal(("Detail (none for this face)", "Vanilla"), Of(none, Faces.Ours, Faces.Other));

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
        var tab = BuildTab.Build(Book, game.Shown, session);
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
        EditorButtonRow Row() => BuildTab.Build(Book, game.Shown, session).Rows.OfType<EditorButtonRow>().Single();
        Assert.Equal(("back", "Reset Torso to Athletic", true), (Row().Id, Row().Label, Row().Disabled));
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

    private static EditorSession Session() => new(Book, new EditorTests.Game());

    private static EditorTab Build(TabState state, bool pictures, EditorSession? session = null) =>
        FigureTab.Build(Book, state, pictures ? Portraits.Of(Book, state.Body, FigureTab.Portrait(Book, state)) : null, session ?? Session());

    private static EditorTilesRow Pages(EditorTab tab) => tab.Rows.OfType<EditorTilesRow>().Single(r => r.TextTabs);

    private static IEnumerable<TabState> States() =>
        from screen in Screens
        from body in new[] { BodyType.Female, BodyType.Male }
        from build in Enumerable.Range(0, Book.Pages.Count)
        from sculpt in Enumerable.Range(0, SculptTab.PageCount)
        from face in Enumerable.Range(0, FaceBook.Pages.Count)
        from faceFits in new[] { true, false }
        from bandages in new bool?[] { true, null }
        select State(screen, body, build, sculpt) with { FaceFits = faceFits, Bandages = bandages, FacePage = face, NewFace = face != 1 };

    // two sliders of the open page are off the figure, and the contours are one of the shapes but for two
    private static TabState State(Where where, BodyType body, int build = 0, int sculpt = 0)
    {
        var figure = where == Where.Creator ? 1 : 4;
        int[] values = [.. Book.Picks[figure].For(body)];
        foreach (var part in Book.Pages[build].Parts.TakeLast(2)) values[part] = -65;
        var shape = body == BodyType.Male ? 2 : where == Where.Creator ? 3 : 4;
        int[] contours = [.. SculptBook.Embedded.For(body)[shape].Values];
        if (where == Where.Creator) contours[ContourBook.GluteSeparation] = -15;
        return new TabState(where, body, ContourBook.With(Book.With(BodyShape.Normal, values), contours, _ => []), values, contours, figure, build, sculpt, true, true, true, true, true, "", Bandages: true);
    }

    private static TabState Plain(Where where, BodyType body) => State(where, body) is var s
        ? s with { Values = [.. Book.Picks[s.Figure].For(body)], Contours = ContourBook.Zero(), Unsaved = false } : s;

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
                if (tile.Image is { } image) Look.Save($"tab-v2/parts/{pictures}-{i}.png", image.Width, image.Height, image.Rgba8.Span);
                return new { tile.Label, color = Rgb(tile.Color), image = tile.Image is null ? null : $"{pictures}-{i}.png" };
            }).ToArray(),
        },
        EditorSliderRow s => new { kind = "slider", s.Small, s.Label, s.Min, s.Max, s.Value, s.Disabled },
        EditorChoiceRow c => new { kind = "choice", c.Small, c.Label, value = c.Choices[c.SelectedIndex], c.Disabled },
        EditorButtonRow b => new { kind = "button", b.Label, b.Small, b.Disabled },
        EditorLabelRow l => new { kind = "label", l.Label, color = Rgb(l.Color) },
        _ => throw new NotSupportedException(row.GetType().Name),
    };

    private static int[]? Rgb(Color? color) => color is { } c ? [c.R, c.G, c.B] : null;
}

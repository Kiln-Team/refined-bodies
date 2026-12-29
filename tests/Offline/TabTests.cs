// SPDX-License-Identifier: MIT
using System.Text.Json;
using Kiln;
using RefinedBodies.Editor;
using RefinedBodies.Figure;

namespace RefinedBodies.Offline;

/// <summary>The tab as Kiln gets it: its height, its pictures, and its rows for tools/draw_tab.py, which draws them the way
/// Kiln's native side does.</summary>
public sealed class TabTests(ITestOutputHelper output)
{
    private static readonly FigureBook Book = FigureBook.Embedded;

    [Fact]
    public void Every_page_fits_and_is_laid_out_for_a_picture()
    {
        Directory.CreateDirectory(Path.Combine(Look.Folder, "tab"));
        var pages = new List<object>();
        foreach (var (where, body, pick, changes) in new[]
                 {
                     (Where.OwnWorld, BodyType.Female, 1, new[] { ("waist", -65), ("legLength", 30), ("neckLength", 20) }),
                     (Where.Creator, BodyType.Male, 1, []),
                 })
            for (var page = 0; page <= Book.Pages.Count; page++)
            {
                int[] values = [.. Book.Picks[pick].For(body)];
                if (page > 0) foreach (var (part, value) in changes) values[Book.Find(part)] = value;
                var state = new TabState(where, body, Skins.Usual, Book.With(BodyShape.Normal, values), values, page, true, page > 0, true, true, true, "");
                var tab = FigureTab.Build(Book, state, Paint(state), new EditorSession(Book, new EditorTests.Game()));
                var views = Assert.IsType<EditorTilesRow>(tab.Rows[0]);
                Assert.Equal(3, views.Columns);
                Assert.Equal(3, views.Tiles.Count);
                Assert.Equal(180, views.TileAspect * 72);
                Assert.All(views.Tiles, t => Assert.NotNull(t.Image));
                var height = Height(tab);
                output.WriteLine($"{where} {(page == 0 ? "Figures" : Book.Pages[page - 1].Name)}: {height} units high");
                // the panel has room for about 750 (an estimate from the game's code), and a mod's tab can't be scrolled
                Assert.InRange(height, 300, 700);
                Assert.True(Height(FigureTab.Build(Book, state with { Note = ServerPart.Loading }, null,
                    new EditorSession(Book, new EditorTests.Game()))) <= 750);
                if (page > 0 && (Book.Pages[page - 1].Name switch { "Arms" => new[] { "Arms", "Arm length", "Hands" }, "Head" => ["Neck", "Neck length", "Head"], _ => null }) is { } sliders)
                    Assert.Equal(sliders, tab.Rows.OfType<EditorSliderRow>().Select(s => s.Label));
                pages.Add(new { where = where.ToString(), width = FigureTab.Width(where), title = tab.Title, rows = tab.Rows.Select((r, i) => Row(r, $"{where}-{page}-{i}")).ToArray() });
            }
        File.WriteAllText(Path.Combine(Look.Folder, "tab", "tab.json"), JsonSerializer.Serialize(pages));
    }

    [Fact]
    public void The_face_row_is_there_with_the_model_and_closed_for_a_face_without_one()
    {
        EditorToggleRow? Row(NewFace faces, CharacterLook look)
        {
            var game = new EditorTests.Game { NewFace = faces, Draft = look };
            var session = game.Open(Where.Creator);
            return FigureTab.Build(Book, game.Shown, null, session).Rows.OfType<EditorToggleRow>().SingleOrDefault(r => r.Id == "new-face");
        }
        Assert.Null(Row(Faces.None, Faces.Hers));
        var row = Row(Faces.Ours, Faces.Hers)!;
        Assert.Equal((true, false), (row.Checked, row.Disabled));
        row = Row(Faces.Ours, Faces.Other)!;
        Assert.Equal((false, true), (row.Checked, row.Disabled));
        Assert.Contains("no new version", row.Label);
    }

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
    public void Quick_steps_draw_only_the_newest_figure_and_each_only_once()
    {
        var sets = new List<TabPictures>();
        using var first = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        var easel = new Easel(Book, (_, set) =>
        {
            lock (sets) sets.Add(set);
            first.Set();
            go.Wait(TimeSpan.FromSeconds(10));
        }, e => throw e);
        easel.Draw(State(0));
        Assert.True(first.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        for (var waist = 5; waist <= 100; waist += 5) easel.Draw(State(waist));
        go.Set();
        easel.Draw(State(100));
        SpinWait.SpinUntil(() => { lock (sets) return sets.Count >= 2; }, 10_000);
        easel.Stop();
        lock (sets)
        {
            Assert.Equal(2, sets.Count);
            Assert.Same(sets[0].Picks, sets[1].Picks);   // the portraits are drawn once per sex and skin
        }

        static TabState State(int waist)
        {
            var values = new int[Book.Parts.Count];
            values[Book.Find("waist")] = waist;
            return new TabState(Where.OwnWorld, BodyType.Female, Skins.Usual, Book.With(BodyShape.Normal, values), values, 0, true, true, null, null, false, "");
        }
    }

    [Fact]
    public void Closing_during_upload_invalidates_identical_work_and_stop_drains_the_worker()
    {
        var state = new TabState(Where.Creator, BodyType.Male, Skins.Usual, BodyShape.Normal, new int[Book.Parts.Count],
            1, true, false, null, null, false, "");
        using var started = new ManualResetEventSlim();
        using var second = new ManualResetEventSlim();
        var visits = 0;
        var installed = 0;
        Easel? easel = null;
        easel = new Easel(Book, (job, _) =>
        {
            if (Interlocked.Increment(ref visits) == 1) started.Set();
            else second.Set();
            if (easel!.Current(job, 10_000)) Interlocked.Increment(ref installed);
        }, e => throw e);
        easel.Draw(state);
        Assert.True(started.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        easel.Forget();
        easel.Draw(state);
        Assert.True(second.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        easel.Stop();
        Assert.Equal(2, visits);
        Assert.Equal(0, installed);
    }

    private TabPictures Paint(TabState state)
    {
        TabPictures? got = null;
        var easel = new Easel(Book, (_, set) => Volatile.Write(ref got, set), e => throw e);
        easel.Draw(state);
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref got) is not null, 10_000));
        easel.Stop();
        return got!;
    }

    // as native/services/characters/character_editor_core.cpp lays rows out: 10 between rows, and a text line is one
    private static float Height(EditorTab tab)
    {
        const float title = 30, text = 22;
        return title + tab.Rows.Sum(row => 10 + row switch
        {
            EditorTilesRow t => (t.Label.Length > 0 ? text + 10 : 0) + Lines(t) * (72 * t.TileAspect + 8) - 8,
            EditorSliderRow => text + 10 + 28,
            EditorToggleRow => 32,
            EditorButtonRow => 34,
            _ => text,
        });

        static int Lines(EditorTilesRow t) => (t.Tiles.Count + t.Columns - 1) / t.Columns;
    }

    private static object Row(EditorRow row, string file) => row switch
    {
        EditorTilesRow t => new
        {
            kind = "tiles", t.Label, t.Columns, t.TileAspect, t.SelectedIndex, t.Disabled,
            tiles = t.Tiles.Select((tile, i) =>
            {
                if (tile.Image is { } image) Look.Save($"tab/{file}-{i}.png", image.Width, image.Height, image.Rgba8.Span);
                return new { tile.Label, color = tile.Color is { } c ? new int[] { c.R, c.G, c.B } : null, image = tile.Image is null ? null : $"{file}-{i}.png" };
            }).ToArray(),
        },
        EditorSliderRow s => new { kind = "slider", s.Label, s.Min, s.Max, s.Value },
        EditorToggleRow t => new { kind = "toggle", t.Label, t.Checked },
        _ => new { kind = "label", row.Label },
    };
}

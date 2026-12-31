// SPDX-License-Identifier: MIT
using Kiln;
using RefinedBodies.Figure;

namespace RefinedBodies.Editor;

/// <summary>Lays the tab out in the game's own rows: how much detail and the six figures on its first page, then a page of sliders for each part of
/// the body. The game's own large figure beside the panel shows the result. Pure.</summary>
internal static class FigureTab
{
    public const string Id = "refined-bodies.figure";

    /// <summary>The height all rows of a page may take, in units of a 1080 high screen; the height of the portraits follows from it. The creator has 805
    /// between its tabs and its buttons, then the tab scrolls: 40 of it stay free for a note, which comes below.</summary>
    public const int Room = 765;

    /// <summary>The width of the rows. The game's panels are 770 and 900 wide. In the creator 720 of it were ours without a scroll bar (measured in a picture,
    /// 12-29), and a bar takes up to 24: the middle of both, so that no portrait is stretched by more than 2 in 100.</summary>
    public const int CreatorWidth = 705, BarberWidth = 835;

    // as Kiln draws the rows
    private const int PageNames = 40, Row = 84, LowRow = 56, Space = 10, TileUnit = 72, Gap = 8, Columns = 3;

    private static readonly (string Word, bool Body, bool Face)[] Details =
        [("both", true, true), ("body", true, false), ("face", false, true), ("none", false, false)];

    /// <summary>The tab's name in the player's language.</summary>
    public static string Title => Words.Of("tab");

    public static int Width(Where where) => where == Where.Creator ? CreatorWidth : BarberWidth;

    /// <summary>A portrait's tile, in units. The picture covers it.</summary>
    public static (float Width, float Height) Portrait(FigureBook book, TabState state)
    {
        var lines = (book.Picks.Count + Columns - 1) / Columns;
        var others = PageNames + Space + (HasDetail(state) ? Row + Space : 0) + (AtBarber(state) ? Space + LowRow : 0);
        return ((Width(state.Where) - (Columns - 1) * Gap) / (float)Columns, (Room - others - (lines - 1) * Gap) / (float)lines);
    }

    /// <param name="portraits">One for each figure of the book. Null while they are read: a tile without one shows its name in the middle.</param>
    public static EditorTab Build(FigureBook book, TabState state, IReadOnlyList<EditorImage>? portraits, EditorSession session)
    {
        string[] pages = ["figures", .. book.Pages.Select(p => p.Id), ContourBook.PageId];
        var rows = new List<EditorRow>
        {
            new EditorTilesRow("pages", "", [.. pages.Select(p => new EditorTile(Words.Of("page." + p).ToUpperInvariant()))], state.Page, pages.Length,
                OnSelect: session.Turn) { TextTabs = true },
        };
        if (state.Page == 0)
        {
            if (HasDetail(state)) rows.Add(Detail(state, session));
            rows.Add(Figures(book, state, portraits, session));
        }
        else if (state.Page <= book.Pages.Count)
        {
            Sliders(rows, book, state, session);
        }
        else
        {
            ContourSliders(rows, state, session);
        }
        if (AtBarber(state)) rows.Add(new EditorButtonRow("keep", Words.Of("keep"), session.Keep, Disabled: !state.Unsaved || !state.Ready) { Small = true });
        // last, so that nothing moves when it comes and goes
        if (state.Note.Length > 0) rows.Add(new EditorLabelRow("note", state.Note, Color.Orange, Small: true));
        return new EditorTab(Id, Title, rows, Order: 20, Icon: CharacterEditorTabIcon.Body, Camera: CharacterEditorCamera.FullBody);
    }

    // Only what the package and the face on the screen have. A face without a version of ours: detail on is on for the next face too.
    private static EditorChoiceRow Detail(TabState state, EditorSession session)
    {
        var (hasBody, hasFace) = (state.NewBody is not null, state.NewFace is not null && state.FaceFits);
        var ways = Details.Where(d => (hasBody || !d.Body) && (hasFace || !d.Face)).ToArray();
        var now = Array.FindIndex(ways, d => d.Body == (hasBody && state.NewBody == true) && d.Face == (hasFace && state.NewFace == true));
        return new("detail", Words.Of(state.NewFace is not null && !hasFace ? "detail.noFace" : "detail.name"), [.. ways.Select(d => Words.Of("detail." + d.Word))],
            now, i => session.Switch(Changed(state.NewBody, ways[i].Body), Changed(state.NewFace, hasFace ? ways[i].Face : ways[i].Body)), !state.Ready);

        static bool? Changed(bool? was, bool to) => was is null || was == to ? null : to;
    }

    private static EditorTilesRow Figures(FigureBook book, TabState state, IReadOnlyList<EditorImage>? portraits, EditorSession session)
    {
        var picked = -1;
        for (var i = 0; i < book.Picks.Count && state.Ready; i++)
            if (picked < 0 && book.Picks[i].For(state.Body).AsSpan().SequenceEqual(state.Values)) picked = i;
        return new("picks", "", [.. book.Picks.Select((p, i) => new EditorTile(Words.Of("figure." + p.Id), Image: portraits?[i]))],
            picked, Columns, Portrait(book, state).Height / TileUnit, session.Pick, !state.Ready);
    }

    private static void Sliders(List<EditorRow> rows, FigureBook book, TabState state, EditorSession session)
    {
        var parts = book.Pages[state.Page - 1].Parts;
        foreach (var part in parts)
        {
            // Kiln snaps the displayed value to Step. Presets and chat can supply numbers between the marks.
            var current = state.Values[part];
            var step = current % FigureBook.Step == 0 ? FigureBook.Step : 1;
            rows.Add(new EditorSliderRow("part-" + book.Parts[part].Id, Words.Of("part." + book.Parts[part].Id), FigureBook.Least, FigureBook.Most,
                current, step, OnChange: value =>
                {
                    if (step == 1 && MathF.Abs(value - current) == 1)
                        value = (value > current ? MathF.Ceiling(value / FigureBook.Step) : MathF.Floor(value / FigureBook.Step)) * FigureBook.Step;
                    session.Slide(part, value);
                }, Disabled: !state.Ready));
        }

        var figure = book.Picks[state.Figure];
        var own = figure.For(state.Body);
        rows.Add(new EditorButtonRow("back", Words.Of("back", Words.Of("figure." + figure.Id)), () => session.Back(parts),
            Disabled: !state.Ready || parts.All(p => state.Values[p] == own[p])));
    }

    private static void ContourSliders(List<EditorRow> rows, TabState state, EditorSession session)
    {
        var contours = state.Contours ?? ContourBook.Zero();
        var parts = ContourBook.ForBody(state.Body);
        foreach (var part in parts)
        {
            var current = contours[part];
            var step = current % FigureBook.Step == 0 ? FigureBook.Step : 1;
            rows.Add(new EditorSliderRow("contour-" + ContourBook.Parts[part].Id, Words.Of("contour." + ContourBook.Parts[part].Id),
                FigureBook.Least, FigureBook.Most, current, step, OnChange: value =>
                {
                    if (step == 1 && MathF.Abs(value - current) == 1)
                        value = (value > current ? MathF.Ceiling(value / FigureBook.Step) : MathF.Floor(value / FigureBook.Step)) * FigureBook.Step;
                    session.SlideContour(part, value);
                }, Disabled: !state.Ready));
        }

        rows.Add(new EditorButtonRow("back-contours", Words.Of("backDefault"), () => session.ResetContours(parts),
            Disabled: !state.Ready || parts.All(p => contours[p] == 0)));
    }

    private static bool HasDetail(TabState state) => state.NewBody is not null || state.NewFace is not null;
    private static bool AtBarber(TabState state) => state.Where is Where.OwnWorld or Where.Server;
}

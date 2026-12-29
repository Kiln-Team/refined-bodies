// SPDX-License-Identifier: MIT
using Kiln;
using RefinedBodies.Figure;

namespace RefinedBodies.Editor;

/// <summary>The pictures the tab shows: three views of the current figure and one portrait per preset. Null while the first ones are drawn.</summary>
internal sealed record TabPictures(IReadOnlyList<EditorImage> Views, IReadOnlyList<EditorImage> Picks);

/// <summary>Lays the tab out. A mod's tab doesn't scroll, so it has pages, and everything together is at most 726 of the
/// screen's 1080 units high. Pure.</summary>
internal static class FigureTab
{
    public const string Id = "refined-bodies.figure";

    /// <summary>The tab's name in the player's language (locales/).</summary>
    public static string Title { get; set; } = "Figure";

    // of the game's panels, in units of a 1080 high screen: the barber's is 900 wide, the creator's 770, both with a margin
    public const int BarberWidth = 860, CreatorWidth = 730;
    private const float PictureAspect = 2.5f, ButtonAspect = 0.5f, NameAspect = 0.4f;
    private const int TileUnits = 72, Gap = 8, Frame = 2;

    private static readonly Color Plain = Color.FromRgba(0x2b2f37ff), Go = Color.FromRgba(0x8a6a2cff);

    public static int Width(Where where) => where == Where.Creator ? CreatorWidth : BarberWidth;

    public static (int Width, int Height) PictureSize(Where where, int columns) =>
        ((Width(where) - (columns - 1) * Gap) / columns - 2 * Frame, (int)(TileUnits * PictureAspect) - 2 * Frame);

    public static EditorTab Build(FigureBook book, TabState state, TabPictures? pictures, EditorSession session)
    {
        var rows = new List<EditorRow>
        {
            new EditorTilesRow("figure", "", [Picture(pictures?.Views[0]), Picture(pictures?.Views[1]), Picture(pictures?.Views[2])],
                Columns: 3, TileAspect: PictureAspect, Disabled: true),
            new EditorTilesRow("pages", "", [new EditorTile("Figures", Plain), .. book.Pages.Select(p => new EditorTile(p.Name, Plain))],
                state.Page, book.Pages.Count + 1, ButtonAspect, session.Turn),
        };
        if (state.Note.Length > 0) rows.Add(new EditorLabelRow("note", state.Note, Color.Orange, Small: true));

        if (state.Page == 0)
        {
            var picked = -1;
            for (var i = 0; i < book.Picks.Count && state.Ready; i++)
                if (picked < 0 && book.Picks[i].For(state.Body).AsSpan().SequenceEqual(state.Values)) picked = i;
            rows.Add(new EditorTilesRow("picks", "", [.. book.Picks.Select((_, i) => Picture(pictures?.Picks[i]))], picked, book.Picks.Count,
                PictureAspect, session.Pick, !state.Ready));
            // the names in a row of their own: a tile's label would lie across the figure
            rows.Add(new EditorTilesRow("names", "", [.. book.Picks.Select(p => new EditorTile(p.Name, Plain))], picked, book.Picks.Count,
                NameAspect, session.Pick, !state.Ready));
            if (state.NewBody is { } on) rows.Add(new EditorToggleRow("new-body", "New body model", on, session.SwitchBody, !state.Ready));
            if (state.NewFace is { } ours)
                rows.Add(new EditorToggleRow("new-face", state.FaceFits ? "New face" : "New face (this face has no new version)",
                    ours && state.FaceFits, session.SwitchFace, !state.Ready || !state.FaceFits));
        }
        else
        {
            rows.Add(new EditorLabelRow("zero", "0 = the game's body", Small: true));
            foreach (var part in book.Pages[state.Page - 1].Parts)
            {
                // Kiln snaps the displayed value to Step. Presets and chat can supply numbers between the marks.
                var current = state.Values[part];
                var step = current % FigureBook.Step == 0 ? FigureBook.Step : 1;
                rows.Add(new EditorSliderRow("part-" + book.Parts[part].Id, book.Parts[part].Name, FigureBook.Least, FigureBook.Most,
                    current, step, OnChange: value =>
                    {
                        if (step == 1 && MathF.Abs(value - current) == 1)
                            value = (value > current ? MathF.Ceiling(value / FigureBook.Step) : MathF.Floor(value / FigureBook.Step)) * FigureBook.Step;
                        session.Slide(part, value);
                    }, Disabled: !state.Ready));
            }
        }

        var barber = state.Where is Where.OwnWorld or Where.Server;
        rows.Add(new EditorTilesRow("buttons", "",
            barber ? [new EditorTile("Reset", Plain), new EditorTile("Keep this figure", state.Unsaved && state.Ready ? Go : Plain)] : [new EditorTile("Reset", Plain)],
            -1, 2, ButtonAspect, button =>
            {
                if (button == 0) session.Reset();
                else session.Keep();
            }, !state.Ready));
        return new EditorTab(Id, Title, rows, Order: 20, Icon: CharacterEditorTabIcon.Body, Camera: CharacterEditorCamera.FullBody);
    }

    private static EditorTile Picture(EditorImage? image) => new("", Plain, image);
}

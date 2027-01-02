// SPDX-License-Identifier: MIT
using Kiln;
using RefinedBodies.Figure;

namespace RefinedBodies.Editor;

/// <summary>The third tab: the contours. Shapes for one click on both pages, then the glutes and hips on the first, and on the second the bust or what only his
/// body has, with the bounce of this PC. Pure.</summary>
internal static class SculptTab
{
    public const string Id = "refined-bodies.sculpt";
    public const int Lower = 0, Upper = 1, PageCount = 2;

    private const int ShapesInLine = 3;
    private const float ShapeHeight = 50;

    /// <summary>What the chips below the bounce set, in percent.</summary>
    public static readonly (string Word, int Percent)[] Bounces = [("off", 0), ("soft", 50), ("usual", BounceSetting.Usual), ("strong", 200), ("most", BounceSetting.Most)];

    public static EditorTab Build(FigureBook book, TabState state, EditorSession session)
    {
        var upper = state.Body == BodyType.Male ? "male" : "bust";
        var (word, parts) = state.Sculpt == Lower ? ("lower", ContourBook.LowerParts) : (upper, Upperparts(state.Body));
        int Changed(int[] some) => some.Count(p => state.Contours[p] != 0);
        bool Moves(int part) => state.Ready && (state.LowerKept || !ContourBook.Parts[part].Since111);

        var rows = new List<EditorRow>
        {
            Tabs.Head(book, state, state.Ready && !state.LowerKept && state.Sculpt == Lower ? Words.Of("note.oldServer") : null),
            Tabs.Pages([("page.lower", Changed(ContourBook.LowerParts)), ("page." + upper, Changed(Upperparts(state.Body)))], state.Sculpt, state.Ready, session.TurnSculpt),
            Shapes(state, session),
        };
        foreach (var part in parts)
            rows.Add(Tabs.Slider("contour-" + ContourBook.Parts[part].Id, "contour." + ContourBook.Parts[part].Id, FigureBook.Least, FigureBook.Most, FigureBook.Step,
                state.Contours[part], !Moves(part), value => session.SlideContour(part, value)));
        rows.Add(Tabs.Button("back-contours", Words.Of("reset", Words.Of("section." + word)), parts.Any(p => Moves(p) && state.Contours[p] != 0), () => session.ResetContours(parts)));
        if (state.Sculpt == Upper)
        {
            // Below that button, which leaves it alone: it isn't the character's but a setting of this PC, as its name says. So it needs no server and is never dim.
            rows.Add(Tabs.Slider("bounce", "bounce", 0, BounceSetting.Most, BounceSetting.Step, state.Bounce, false, session.SlideBounce));
            rows.Add(new EditorTilesRow("bounces", "", [.. Bounces.Select(b => new EditorTile(Words.Of("bounceAt." + b.Word)))],
                Array.FindIndex(Bounces, b => b.Percent == state.Bounce), Bounces.Length, .6f, i => session.SlideBounce(Bounces[i].Percent)));
        }
        Tabs.Keep(rows, state, session);
        return Tabs.Tab(Id, rows);
    }

    private static EditorTilesRow Shapes(TabState state, EditorSession session)
    {
        var shapes = SculptBook.Embedded.For(state.Body);
        int[] count = [.. ContourBook.ForBody(state.Body).Where(p => state.LowerKept || !ContourBook.Parts[p].Since111)];
        return new("shapes", "", [.. shapes.Select(s => new EditorTile(Words.Of("sculpt." + s.Id)))], state.Ready ? SculptBook.Embedded.Find(state.Body, state.Contours, count) : -1,
            shapes.Count % ShapesInLine == 0 ? ShapesInLine : shapes.Count, ShapeHeight / Tabs.TileUnit, session.PickSculpt, !state.Ready);
    }

    private static int[] Upperparts(BodyType body) => body == BodyType.Male ? ContourBook.PenisParts : ContourBook.BreastParts;
}

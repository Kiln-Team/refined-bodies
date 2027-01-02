// SPDX-License-Identifier: MIT
using Kiln;
using RefinedBodies.Figure;

namespace RefinedBodies.Editor;

/// <summary>The fourth tab: the face. Six ready faces on every page, then the sliders of one part of it. The camera goes to the eyes for the eyes and the brows, else to
/// the head. Only our faces have the bones: on the game's own all of it is dim, and one button puts the detailed one on. Pure.</summary>
internal static class FaceTab
{
    public const string Id = "refined-bodies.face";

    private const float PickHeight = 50;

    public static EditorTab Build(FigureBook book, TabState state, EditorSession session)
    {
        var page = FaceBook.Pages[state.FacePage];
        var moves = state.Ready && state.FaceKept && state.FaceMoves;
        var picks = FacePicks.Embedded.For(state.Body);
        var rows = new List<EditorRow>
        {
            Tabs.Head(book, state, Standing(state)),
            Tabs.Pages(FaceBook.Pages.Select(p => ("facePage." + p.Id, p.Parts.Count(i => state.Face[i] != 0))), state.FacePage, state.Ready, session.TurnFace, " {0}"),
            new EditorTilesRow("faces", "", [.. picks.Select(p => new EditorTile(Words.Of("faceShape." + p.Id)))], moves ? FacePicks.Embedded.Find(state.Body, state.Face) : -1,
                picks.Count, PickHeight / Tabs.TileUnit, session.PickFace, !moves),
        };
        foreach (var part in page.Parts)
            rows.Add(Tabs.Slider("face-" + FaceBook.Parts[part].Id, "facePart." + FaceBook.Parts[part].Id, FigureBook.Least, FigureBook.Most, FigureBook.Step,
                state.Face[part], !moves, value => session.SlideFace(part, value)));
        rows.Add(state.Ready && state.FaceKept && state.NewFace == false && state.FaceFits
            ? Tabs.Button("face-detail", Words.Of("wearDetailedFace"), true, () => session.Switch(null, true))
            : Tabs.Button("back-face", Words.Of("reset", Words.Of("faceSection." + page.Id)), moves && page.Parts.Any(p => state.Face[p] != 0), () => session.ResetFace(page.Parts)));
        Tabs.Keep(rows, state, session);
        return Tabs.Tab(Id, rows, page.Camera);
    }

    // why nothing moves here; null while it does
    private static string? Standing(TabState state) =>
        !state.Ready ? null : !state.FaceKept ? Words.Of("note.oldServerFace") : state.FaceMoves ? null : Words.Of(state.NewFace is not null && state.FaceFits ? "note.gameFace" : "note.otherFace");
}

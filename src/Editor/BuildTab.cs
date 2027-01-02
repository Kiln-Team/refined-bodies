// SPDX-License-Identifier: MIT
using Kiln;
using RefinedBodies.Figure;

namespace RefinedBodies.Editor;

/// <summary>The second tab: the 15 proportions, on a page each for the torso, the limbs, and the head and neck. There the camera goes to the head. Pure.</summary>
internal static class BuildTab
{
    public const string Id = "refined-bodies.build";

    public static EditorTab Build(FigureBook book, TabState state, EditorSession session)
    {
        var page = book.Pages[state.Build];
        var rows = new List<EditorRow>
        {
            Tabs.Head(book, state),
            Tabs.Pages(book.Pages.Select(p => ("page." + p.Id, Tabs.Changed(book, state, p.Parts))), state.Build, state.Ready, session.TurnBuild),
        };
        foreach (var part in page.Parts)
            rows.Add(Tabs.Slider("part-" + book.Parts[part].Id, "part." + book.Parts[part].Id, FigureBook.Least, FigureBook.Most, FigureBook.Step, state.Values[part],
                !state.Ready, value => session.Slide(part, value)));
        rows.Add(Tabs.Button("back", Words.Of("resetTo", Words.Of("page." + page.Id), Words.Of("figure." + book.Picks[state.Figure].Id)),
            state.Ready && Tabs.Changed(book, state, page.Parts) > 0, () => session.Back(page.Parts)));
        Tabs.Keep(rows, state, session);
        return Tabs.Tab(Id, rows, page.Id == "head" ? CharacterEditorCamera.Head : CharacterEditorCamera.FullBody);
    }
}

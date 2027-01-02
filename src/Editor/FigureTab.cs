// SPDX-License-Identifier: MIT
using Kiln;
using RefinedBodies.Figure;

namespace RefinedBodies.Editor;

/// <summary>The first tab: the six figures as portraits, how much detail, the bandages, and everything back at once. The game's own large figure beside the panel
/// shows the result. Pure.</summary>
internal static class FigureTab
{
    public const string Id = "refined-bodies.figure";

    private const int Columns = 3;

    private static readonly (string Word, bool Body, bool Face)[] Details =
        [("both", true, true), ("body", true, false), ("face", false, true), ("none", false, false)];

    /// <summary>A portrait's tile, in units: all the height the other rows leave. The picture covers it.</summary>
    public static (float Width, float Height) Portrait(FigureBook book, TabState state)
    {
        var lines = (book.Picks.Count + Columns - 1) / Columns;
        var low = 1 + (HasDetail(state) ? 1 : 0) + (HasBandages(state) ? 1 : 0) + (Tabs.AtBarber(state) ? 1 : 0);
        var others = Tabs.Text + Tabs.Space + low * (Tabs.LowRow + Tabs.Space);
        return ((Tabs.Width(state.Where) - (Columns - 1) * Tabs.Gap) / (float)Columns, (Tabs.Room - others - (lines - 1) * Tabs.Gap) / (float)lines);
    }

    public static EditorTab Build(FigureBook book, TabState state, IReadOnlyList<EditorImage>? portraits, EditorSession session)
    {
        var rows = new List<EditorRow> { Tabs.Head(book, state), Figures(book, state, portraits, session) };
        if (HasDetail(state)) rows.Add(Detail(state, session));
        if (HasBandages(state)) rows.Add(Bandages(state, session));
        rows.Add(Tabs.Button("reset-all", Words.Of("resetAll", Words.Of("figure." + book.Picks[state.Figure].Id)), state.Ready && Tabs.Changed(book, state) > 0, session.ResetAll));
        Tabs.Keep(rows, state, session);
        return Tabs.Tab(Id, rows);
    }

    // The figure the sliders count from stays marked while they are moved: the line above says how many are, the button below goes back to it.
    private static EditorTilesRow Figures(FigureBook book, TabState state, IReadOnlyList<EditorImage>? portraits, EditorSession session) =>
        new("picks", "", [.. book.Picks.Select((p, i) => new EditorTile(Words.Of("figure." + p.Id), Image: portraits?[i]))],
            state.Ready ? state.Figure : -1, Columns, Portrait(book, state).Height / Tabs.TileUnit, session.Pick, !state.Ready);

    // Only what the package and the face on the screen have. A face without a version of ours: detail on is on for the next face too.
    private static EditorChoiceRow Detail(TabState state, EditorSession session)
    {
        var (hasBody, hasFace) = (state.NewBody is not null, state.NewFace is not null && state.FaceFits);
        var ways = Details.Where(d => (hasBody || !d.Body) && (hasFace || !d.Face)).ToArray();
        var now = Array.FindIndex(ways, d => d.Body == (hasBody && state.NewBody == true) && d.Face == (hasFace && state.NewFace == true));
        return new("detail", Words.Of(state.NewFace is not null && !hasFace ? "detail.noFace" : "detail.name"), [.. ways.Select(d => Words.Of("detail." + d.Word))],
            now, i => session.Switch(Changed(state.NewBody, ways[i].Body), Changed(state.NewFace, hasFace ? ways[i].Face : ways[i].Body)), !state.Ready) { Small = true };

        static bool? Changed(bool? was, bool to) => was is null || was == to ? null : to;
    }

    // Always there, so that nothing moves with "Detail". The game's own body has its bandages for good: then the row says so and is dim.
    private static EditorChoiceRow Bandages(TabState state, EditorSession session)
    {
        var ours = state.NewBody == true;
        return new("bandages", Words.Of("bandages.name"), [Words.Of("bandages.on"), Words.Of("bandages.off")], ours && state.Bandages == false ? 1 : 0,
            i => session.Bandage(i == 0), !state.Ready || !ours || !state.BandagesKept) { Small = true };
    }

    private static bool HasDetail(TabState state) => state.NewBody is not null || state.NewFace is not null;
    private static bool HasBandages(TabState state) => state.Bandages is not null;
}

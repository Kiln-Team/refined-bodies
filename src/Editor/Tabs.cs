// SPDX-License-Identifier: MIT
using System.Globalization;
using Kiln;
using RefinedBodies.Figure;

namespace RefinedBodies.Editor;

/// <summary>The four tabs after the game's Body tab, and what they share: the line on top that says how the character is, the small sliders, and "Keep". Each has
/// the same order of rows: that line, the pages, what one can change, what puts it back, "Keep". Pure.</summary>
internal static class Tabs
{
    /// <summary>The height all rows of a page may take, in units of a 1080 high screen; the height of the portraits follows from it. The creator has 805
    /// between its tabs and its buttons, then the tab scrolls: 40 of it stay free.</summary>
    public const int Room = 765;

    /// <summary>The width of the rows. The game's panels are 770 and 900 wide. In the creator 720 of it were ours without a scroll bar (measured in a picture,
    /// 12-29), and a bar takes up to 24: the middle of both, so that no portrait is stretched by more than 2 in 100.</summary>
    public const int CreatorWidth = 705, BarberWidth = 835;

    // as Kiln draws the rows
    public const int Text = 30, PageNames = 40, LowRow = 56, Space = 10, TileUnit = 72, Gap = 8;

    public static readonly IReadOnlyList<string> Ids = [FigureTab.Id, BuildTab.Id, SculptTab.Id, FaceTab.Id];

    public static int Width(Where where) => where == Where.Creator ? CreatorWidth : BarberWidth;

    public static bool AtBarber(TabState state) => state.Where is Where.OwnWorld or Where.Server;

    /// <param name="portraits">One for each figure of the book. Null while they are read: a tile without one shows its name in the middle.</param>
    public static EditorTab[] All(FigureBook book, TabState state, IReadOnlyList<EditorImage>? portraits, EditorSession session) =>
        [FigureTab.Build(book, state, portraits, session), BuildTab.Build(book, state, session), SculptTab.Build(book, state, session), FaceTab.Build(book, state, session)];

    /// <summary>The tabs between two visits: in the tab bar from the first frame, with no rows and no portraits.</summary>
    public static EditorTab[] Empty() => [.. Ids.Select(id => Tab(id, []))];

    public static string Title(string id) => Words.Of("tab." + id[(id.IndexOf('.') + 1)..]);

    public static EditorTab Tab(string id, IReadOnlyList<EditorRow> rows, CharacterEditorCamera camera = CharacterEditorCamera.FullBody)
    {
        var at = Ids.Index().First(i => i.Item == id).Index;
        return new(id, Title(id), rows, Order: 20 + at, Icon: CharacterEditorTabIcon.Body, IconImage: TabIcons.All[at], Camera: camera)
        {
            Place = EditorTabPlace.After(EditorTabRef.Body),
        };
    }

    /// <summary>The first row of every tab: what the player has to know now, else the figure and how many sliders are off it. Always one line, so nothing below it
    /// moves when a note comes and goes.</summary>
    public static EditorLabelRow Head(FigureBook book, TabState state, string? standing = null)
    {
        var note = state.Note.Length > 0 ? state.Note : standing;
        return note is not null ? new("head", note, Color.Orange, Small: true) : new("head", Summary(book, state), Small: true);
    }

    private static string Summary(FigureBook book, TabState state)
    {
        var figure = Words.Of("figure." + book.Picks[state.Figure].Id);
        return Changed(book, state) switch { 0 => Words.Of("status.none", figure), 1 => Words.Of("status.one", figure), var n => Words.Of("status.many", figure, n) };
    }

    /// <summary>How many sliders of all tabs aren't where the figure and the model have them.</summary>
    public static int Changed(FigureBook book, TabState state) =>
        Changed(book, state, Enumerable.Range(0, book.Parts.Count)) + ContourBook.ForBody(state.Body).Count(p => state.Contours[p] != 0) + state.Face.Count(v => v != 0);

    public static int Changed(FigureBook book, TabState state, IEnumerable<int> parts)
    {
        var figure = book.Picks[state.Figure].For(state.Body);
        return parts.Count(p => state.Values[p] != figure[p]);
    }

    /// <summary>The pages of a tab, each with the number of its sliders that were changed.</summary>
    /// <param name="count">How that number follows the name: six pages in the creator leave a name 100 units.</param>
    public static EditorTilesRow Pages(IEnumerable<(string Word, int Changed)> pages, int page, bool ready, Action<int> turn, string count = " ({0})")
    {
        EditorTile[] names = [.. pages.Select(p => new EditorTile(Capitals(Words.Of(p.Word)) + (ready && p.Changed > 0 ? string.Format(CultureInfo.InvariantCulture, count, p.Changed) : "")))];
        return new("pages", "", names, page, names.Length, OnSelect: turn) { TextTabs = true };
    }

    private static string Capitals(string word) => word.ToUpperInvariant().Replace("ß", "SS", StringComparison.Ordinal);

    /// <summary>A small slider. Kiln snaps what it shows to the step, and the chat or a figure can have set a number between two marks: then a click goes to the next one.</summary>
    public static EditorSliderRow Slider(string id, string word, int least, int most, int mark, int now, bool disabled, Action<float> set)
    {
        var step = now % mark == 0 ? mark : 1;
        return new(id, Words.Of(word), least, most, now, step, OnChange: value =>
        {
            if (step == 1 && MathF.Abs(value - now) == 1) value = (value > now ? MathF.Ceiling(value / mark) : MathF.Floor(value / mark)) * mark;
            set(value);
        }, Disabled: disabled) { Small = true };
    }

    public static EditorButtonRow Button(string id, string label, bool on, Action click) => new(id, label, click, Disabled: !on) { Small = true };

    /// <summary>The last row at the barber: keeps the character without the game's Apply, which it offers only after a change of its own fields.</summary>
    public static void Keep(List<EditorRow> rows, TabState state, EditorSession session)
    {
        if (AtBarber(state)) rows.Add(Button("keep", Words.Of("keep"), state.Unsaved && state.Ready, session.Keep));
    }
}

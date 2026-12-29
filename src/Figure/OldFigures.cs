// SPDX-License-Identifier: MIT
using System.Text.Json;
using Kiln;

namespace RefinedBodies.Figure;

/// <summary>The Refined figures of earlier versions (data/old-figures.json). A character keeps sizes, not the name of a figure, so
/// one that still wears an old Refined is known by its sizes. Pure.</summary>
internal sealed class OldFigures
{
    // Sizes are saved as floats; one step of a slider changes a bone by 0.0004 at the least.
    private const float Close = 0.0001f;

    private readonly FigureBook _now;
    private readonly (FigureBook Book, int[][] Refined)[] _old;

    public static OldFigures Embedded { get; } = new(FigureBook.Embedded, OwnFiles.Text("old-figures.json"));

    public OldFigures(FigureBook now, string json)
    {
        _now = now;
        using var file = JsonDocument.Parse(json);
        _old =
        [
            .. file.RootElement.GetProperty("versions").EnumerateObject().Select(v =>
            {
                var book = new FigureBook(v.Value.GetRawText(), """{ "pages": [], "figures": [] }""");
                return (book, new[] { book.Picks[1].Female, book.Picks[1].Male });
            }),
        ];
    }

    public int Count => _old.Length;

    /// <summary>The shape with today's Refined in place of an old one; null: it wears none, or somebody changed it by hand. Height,
    /// other bones and other mods' sizes stay. <paramref name="known"/>: how many of them were old already when these sizes were
    /// chosen; those are the player's own then.</summary>
    public BodyShape? Renew(BodyShape shape, BodyType body, int known)
    {
        if (shape.Proportions is not { } proportions) return null;
        foreach (var (book, refined) in _old.Skip(known))
        {
            var mine = book.Parts.Concat(_now.Parts).SelectMany(p => p.Bones).Select(b => BodyJoints.NameIn(proportions.Bones, b.Bone)).ToHashSet(StringComparer.Ordinal);
            var bare = shape with
            {
                Proportions = proportions with { Bones = proportions.Bones.Where(b => !mine.Contains(b.Key)).ToDictionary(b => b.Key, b => b.Value, StringComparer.Ordinal) },
            };
            if (refined.Any(values => Same(proportions.Bones, book.With(bare, values).Proportions?.Bones)))
                return _now.With(bare, _now.Picks[1].For(body));
        }
        return null;
    }

    private static bool Same(IReadOnlyDictionary<string, BoneSize> a, IReadOnlyDictionary<string, BoneSize>? b) =>
        a.Count == b?.Count && a.All(x => b.TryGetValue(BodyJoints.NameIn(b, x.Key), out var y) &&
            Math.Abs(x.Value.Length - y.Length) < Close && Math.Abs(x.Value.Thickness - y.Thickness) < Close);
}

// SPDX-License-Identifier: MIT
using System.Text.Json;
using Kiln;

namespace RefinedBodies.Figure;

/// <summary>One click for all the contours of a body. <paramref name="Values"/> in the order of <see cref="ContourBook.Parts"/>.</summary>
internal sealed record SculptPick(string Id, int[] Values);

/// <summary>The shapes of data/sculpt.json. Each sets every contour slider of its sex, and none of the other's. Pure.</summary>
internal sealed class SculptBook
{
    public static SculptBook Embedded { get; } = new(OwnFiles.Text("sculpt.json"));

    private readonly SculptPick[] _female, _male;

    public SculptBook(string json)
    {
        using var file = JsonDocument.Parse(json);
        (_female, _male) = (Read(file.RootElement.GetProperty("female"), ContourBook.FemaleParts), Read(file.RootElement.GetProperty("male"), ContourBook.MaleParts));

        static SculptPick[] Read(JsonElement shapes, int[] parts) => [.. shapes.EnumerateArray().Select(shape =>
        {
            var (id, values) = (shape.GetProperty("id").GetString()!, ContourBook.Zero());
            foreach (var value in shape.EnumerateObject().Where(v => v.Name != "id"))
            {
                var part = ContourBook.Find(value.Name);
                if (!parts.Contains(part)) throw new InvalidDataException($"sculpt.json: {id} has no {value.Name}");
                values[part] = FigureBook.Snap(value.Value.GetInt32());
            }
            return new SculptPick(id, values);
        })];
    }

    public IReadOnlyList<SculptPick> For(BodyType body) => body == BodyType.Male ? _male : _female;

    /// <summary>Which shape these contours are, or -1.</summary>
    /// <param name="parts">The sliders that count: those of the body that can be moved here.</param>
    public int Find(BodyType body, IReadOnlyList<int> contours, IReadOnlyCollection<int> parts)
    {
        var shapes = For(body);
        for (var i = 0; i < shapes.Count; i++)
            if (parts.All(p => shapes[i].Values[p] == contours[p])) return i;
        return -1;
    }
}

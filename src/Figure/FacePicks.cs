// SPDX-License-Identifier: MIT
using System.Text.Json;
using Kiln;

namespace RefinedBodies.Figure;

/// <summary>One click for the whole face. <paramref name="Values"/> in the order of <see cref="FaceBook.Parts"/>.</summary>
internal sealed record FacePick(string Id, int[] Values);

/// <summary>The ready faces of data/face.json, six for each sex. Each sets every slider, and the first of both sets all to 0. Pure.</summary>
internal sealed class FacePicks
{
    public static FacePicks Embedded { get; } = new(OwnFiles.Text("face.json"));

    private readonly FacePick[] _female, _male;

    public FacePicks(string json)
    {
        using var file = JsonDocument.Parse(json);
        (_female, _male) = (Read(file.RootElement.GetProperty("female")), Read(file.RootElement.GetProperty("male")));

        static FacePick[] Read(JsonElement picks) => [.. picks.EnumerateArray().Select(pick =>
        {
            var (id, values) = (pick.GetProperty("id").GetString()!, FaceBook.Zero());
            foreach (var value in pick.EnumerateObject().Where(v => v.Name != "id"))
            {
                var part = FaceBook.FindWire(value.Name);
                if (part < 0) throw new InvalidDataException($"face.json: {id} has no {value.Name}");
                values[part] = FigureBook.Snap(value.Value.GetInt32());
            }
            return new FacePick(id, values);
        })];
    }

    public IReadOnlyList<FacePick> For(BodyType body) => body == BodyType.Male ? _male : _female;

    /// <summary>Which ready face these values are, or -1.</summary>
    public int Find(BodyType body, IReadOnlyList<int> values)
    {
        var picks = For(body);
        for (var i = 0; i < picks.Count; i++)
            if (picks[i].Values.SequenceEqual(values)) return i;
        return -1;
    }
}

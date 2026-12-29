// SPDX-License-Identifier: MIT
using System.Reflection;
using System.Text.Json;
using Kiln;

namespace RefinedBodies.Figure;

/// <summary>One slider: a part of the body, and how much its bones change at 100.</summary>
internal sealed record FigurePart(string Id, string Name, IReadOnlyList<PartBone> Bones);

internal readonly record struct PartBone(string Bone, double Length, double Thickness);

/// <summary>A set of slider values to pick: one for each sex. Values are in the order of <see cref="FigureBook.Parts"/>.</summary>
internal sealed record FigurePick(string Name, int[] Female, int[] Male)
{
    public int[] For(BodyType body) => body == BodyType.Male ? Male : Female;
}

internal sealed record FigurePage(string Name, string View, int[] Parts);

/// <summary>What the two data files say, and the way from slider values to a character's saved sizes and back. Pure.</summary>
internal sealed class FigureBook
{
    public const int Least = -100, Most = 100, Step = 5;

    public static FigureBook Embedded { get; } = Read();

    // Where each part's value is read back from, in the order to read them: a bone and axis whose other parts were read before.
    private readonly Reading[] _reads;

    public FigureBook(string figureJson, string tabJson)
    {
        using var figure = JsonDocument.Parse(figureJson);
        using var tab = JsonDocument.Parse(tabJson);
        var names = tab.RootElement.GetProperty("names");
        Parts =
        [
            .. figure.RootElement.GetProperty("amounts").EnumerateObject().Select(part => new FigurePart(part.Name,
                names.TryGetProperty(part.Name, out var name) ? name.GetString()! : part.Name,
                [.. part.Value.EnumerateObject().Select(b => new PartBone(b.Name, b.Value[0].GetDouble(), b.Value[1].GetDouble()))])),
        ];
        foreach (var bone in Parts.SelectMany(p => p.Bones))
            if (BodyJoints.Of(bone.Bone).Length == 0) throw new InvalidDataException($"figure.json: no bone is called {bone.Bone}");

        Pages =
        [
            .. tab.RootElement.GetProperty("pages").EnumerateArray().Select(p => new FigurePage(p.GetProperty("name").GetString()!,
                p.GetProperty("view").GetString()!, [.. p.GetProperty("parts").EnumerateArray().Select(id => Index(id.GetString()!))])),
        ];
        Picks =
        [
            new FigurePick("Game", new int[Parts.Count], new int[Parts.Count]),
            Pick("Refined", figure.RootElement.GetProperty("figures")),
            .. tab.RootElement.GetProperty("figures").EnumerateArray().Select(f => Pick(f.GetProperty("name").GetString()!, f)),
        ];
        _reads = ReadingOrder(Parts);
    }

    public IReadOnlyList<FigurePart> Parts { get; }

    public IReadOnlyList<FigurePage> Pages { get; }

    /// <summary>The figures to pick: the game's body first, then the refined one, then the others.</summary>
    public IReadOnlyList<FigurePick> Picks { get; }

    /// <summary>The place of a part in <see cref="Parts"/> by its id or name, in any case; -1: there is none.</summary>
    public int Find(string part)
    {
        for (var i = 0; i < Parts.Count; i++)
            if (part.Equals(Parts[i].Id, StringComparison.OrdinalIgnoreCase) || part.Equals(Parts[i].Name, StringComparison.OrdinalIgnoreCase))
                return i;
        return -1;
    }

    /// <summary>The slider values a character's saved sizes stand for, each from -100 to 100.</summary>
    public int[] Values(BodyShape shape)
    {
        var values = new int[Parts.Count];
        if (shape.Proportions is not { } proportions) return values;
        foreach (var (part, bone, length, amount, others) in _reads)
        {
            var under = BodyJoints.Under(shape, bone);
            var size = proportions.Bones.GetValueOrDefault(BodyJoints.NameIn(proportions.Bones, bone)) ?? under;
            var factor = length ? size.Length / (double)under.Length : size.Thickness / (double)under.Thickness;
            foreach (var (other, share) in others) factor /= 1 + values[other] / 100.0 * share;
            values[part] = (int)Math.Round(Math.Clamp((factor - 1) / amount * 100, Least, Most));
        }
        return values;
    }

    /// <summary>The shape with these slider values. Only the bones of parts whose value differs from what the shape has are
    /// written: height, other bones and other mods' sizes stay as they are saved.</summary>
    public BodyShape With(BodyShape shape, IReadOnlyList<int> values)
    {
        var old = Values(shape);
        var changed = Enumerable.Range(0, Parts.Count).Where(i => old[i] != values[i]).ToHashSet();
        if (changed.Count == 0) return shape;

        var proportions = shape.Proportions ?? new BodyProportions();
        var bones = new Dictionary<string, BoneSize>(proportions.Bones, StringComparer.Ordinal);
        foreach (var bone in changed.SelectMany(i => Parts[i].Bones).Select(b => b.Bone).Distinct().ToArray())
        {
            var name = BodyJoints.NameIn(bones, bone);
            var under = BodyJoints.Under(shape, bone);
            var size = bones.GetValueOrDefault(name) ?? under;
            double length = under.Length, thickness = under.Thickness;
            bool longer = false, thicker = false;
            for (var i = 0; i < Parts.Count; i++)
                foreach (var b in Parts[i].Bones.Where(b => b.Bone == bone))
                {
                    length *= 1 + values[i] / 100.0 * b.Length;
                    thickness *= 1 + values[i] / 100.0 * b.Thickness;
                    longer |= changed.Contains(i) && b.Length != 0;
                    thicker |= changed.Contains(i) && b.Thickness != 0;
                }
            var now = new BoneSize(longer ? (float)length : size.Length, thicker ? (float)thickness : size.Thickness);
            if (now == under) bones.Remove(name);
            else bones[name] = now;
        }
        return shape with { Proportions = proportions with { Bones = bones } };
    }

    /// <summary>The nearest value a slider can have.</summary>
    public static int Snap(float value) => (int)Math.Clamp(MathF.Round(value / Step) * Step, Least, Most);

    private int Index(string id) => Find(id) is >= 0 and var i ? i : throw new InvalidDataException($"tab.json: no part is called {id}");

    private FigurePick Pick(string name, JsonElement sexes)
    {
        return new FigurePick(name, Of("female"), Of("male"));

        int[] Of(string sex)
        {
            var values = new int[Parts.Count];
            foreach (var part in sexes.GetProperty(sex).EnumerateObject())
                values[Index(part.Name)] = Math.Clamp((int)Math.Round(part.Value.GetDouble()), Least, Most);
            return values;
        }
    }

    private sealed record Reading(int Part, string Bone, bool Length, double Amount, (int Part, double Amount)[] Others);

    // A part that has a bone's axis to itself first ("height" on the lower back), then those that share theirs only with parts
    // already read; each time the largest amount there is, for the least rounding.
    private static Reading[] ReadingOrder(IReadOnlyList<FigurePart> parts)
    {
        var axes = parts.SelectMany((part, i) => part.Bones.SelectMany(b => new[] { (b.Bone, IsLength: true, Part: i, Amount: b.Length), (b.Bone, IsLength: false, Part: i, Amount: b.Thickness) }))
            .Where(a => a.Amount != 0).GroupBy(a => (a.Bone, a.IsLength)).ToArray();
        var order = new List<Reading>();
        var done = new HashSet<int>();
        while (done.Count < parts.Count)
        {
            var next = axes.Select(axis => (axis.Key, Open: axis.Where(a => !done.Contains(a.Part)).ToArray(), All: axis))
                .Where(a => a.Open.Length == 1).OrderByDescending(a => Math.Abs(a.Open[0].Amount)).FirstOrDefault();
            if (next.Open is null) throw new InvalidDataException($"figure.json: {parts[Enumerable.Range(0, parts.Count).First(i => !done.Contains(i))].Id} can't be read back from its bones");
            var mine = next.Open[0];
            order.Add(new Reading(mine.Part, next.Key.Bone, next.Key.IsLength, mine.Amount, [.. next.All.Where(a => a.Part != mine.Part).Select(a => (a.Part, a.Amount))]));
            done.Add(mine.Part);
        }
        return [.. order];
    }

    private static FigureBook Read() => new(Text("figure.json"), Text("tab.json"));

    internal static string Text(string name)
    {
        using var stream = Assets.Open(name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

/// <summary>The files inside the mod's own assembly.</summary>
internal static class Assets
{
    public static Stream Open(string name) =>
        Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new FileNotFoundException($"{name} is not in the mod's assembly");

    public static byte[] Bytes(string name)
    {
        using var stream = Open(name);
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }
}

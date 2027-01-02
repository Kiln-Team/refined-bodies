// SPDX-License-Identifier: MIT
using System.Globalization;
using Kiln;
using RefinedBodies.Figure;

namespace RefinedBodies;

/// <summary>What /face means, and /figure face with more than on or off. Pure.</summary>
internal static class FaceCommand
{
    /// <summary>"/figure face elven", "/figure face jawWidth 20": not "/figure face on", which is the switch of the detailed face.</summary>
    public static bool Means(string? what, string? number, string? last) =>
        Is(what, "face") && number is not null && !(last is null && (Is(number, "on") || Is(number, "off")));

    /// <summary>The new values; null: nothing was asked for but how they are. Or an exception that tells the player what one can type.</summary>
    public static int[]? Read(BodyType body, IReadOnlyList<int> now, string? what, string? number, string? last)
    {
        if (last is not null) (what, number) = ($"{what} {number}", last);              // "/face jaw width 20"
        if (what is null) return null;
        if (number is null)
        {
            if (Is(what, "reset")) return FaceBook.Zero();
            if (FacePicks.Embedded.For(body).FirstOrDefault(p => Is(what, p.Id) || Is(what, Words.English("faceShape." + p.Id))) is { } pick) return [.. pick.Values];
            if (FaceBook.Pages.FirstOrDefault(p => Is(what, p.Id)) is { } page) throw new CommandException($"{Words.English("faceSection." + page.Id)}: {Ids(page.Parts)}. Each with a number from -100 to 100, or reset.");
        }
        else if (Is(number, "reset") && FaceBook.Pages.FirstOrDefault(p => Is(what, p.Id)) is { } page) return Set(now, page.Parts, 0);
        else if (FaceBook.Find(what) is >= 0 and var part)
        {
            if (Is(number, "reset")) return Set(now, [part], 0);
            if (int.TryParse(number, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) && value is >= FigureBook.Least and <= FigureBook.Most) return Set(now, [part], value);
        }
        throw new CommandException("/face and a ready face (" + string.Join(", ", FacePicks.Embedded.For(body).Select(p => p.Id)) + "), /face reset, /face nose reset, or a slider with a number from -100 to 100, " +
            "such as /face jawWidth 20. Sliders: " + Ids(Enumerable.Range(0, FaceBook.Parts.Count)));
    }

    private static string Ids(IEnumerable<int> parts) => string.Join(", ", parts.Select(i => FaceBook.Parts[i].Id));

    private static int[] Set(IReadOnlyList<int> now, int[] parts, int value)
    {
        int[] values = [.. now];
        foreach (var part in parts) values[part] = value;
        return values;
    }

    private static bool Is(string? typed, string word) => word.Equals(typed, StringComparison.OrdinalIgnoreCase);

    public static string Describe(BodyType body, IReadOnlyList<int> values, WornModel worn, bool fits)
    {
        var moved = FaceBook.Parts.Select((p, i) => (p.Name, Value: values[i])).Where(p => p.Value != 0).ToArray();
        var reply = FacePicks.Embedded.Find(body, values) is >= 0 and var pick ? $"Your face: {Words.English("faceShape." + FacePicks.Embedded.For(body)[pick].Id)}."
            : "Your face: " + string.Join(", ", moved.Select(p => $"{p.Name.ToLowerInvariant()} {p.Value}")) + ".";
        if (moved.Length == 0 || worn == WornModel.Detailed) return reply;
        return reply + (worn == WornModel.Other ? " You wear another mod's head, which doesn't show it." : fits ? " It shows on the detailed face: /figure face on." : " Your face has no detailed version, so it doesn't show it.");
    }
}

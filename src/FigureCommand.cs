// SPDX-License-Identifier: MIT
using System.Globalization;
using Kiln;
using RefinedBodies.Figure;
using RefinedBodies.Net;

namespace RefinedBodies;

/// <summary>What /figure means: the words a player typed, turned into slider values and the switches of the models. Pure.</summary>
internal static class FigureCommand
{
    /// <summary>The new values, null where the words don't touch them, and the choice; or an exception that tells the player what one
    /// can type.</summary>
    public static (int[]? Values, Choice Choice) Read(FigureBook book, BodyType body, int[] now, string? what, string? number, string? last = null)
    {
        var figure = Choice.None with { Figure = true };
        if (last is not null)
        {
            what = $"{what} {number}";
            number = last;
        }
        if (what is null) return ([.. book.Picks[1].For(body)], figure);
        if (number is null && Is(what, "off")) return (new int[now.Length], new Choice(true, false, false));
        if (Is(what, "body") && (Is(number, "on") || Is(number, "off"))) return (null, Choice.None with { NewBody = Is(number, "on") });
        if (Is(what, "face") && (Is(number, "on") || Is(number, "off"))) return (null, Choice.None with { NewFace = Is(number, "on") });
        if (Is(what, "skinlight") && Enum.GetNames<SkinLight>().FirstOrDefault(l => Is(number, l)) is { } light)
            return (null, Choice.None with { Light = Enum.Parse<SkinLight>(light) });
        if (number is null && book.Picks.FirstOrDefault(p => Is(what, p.Name)) is { } pick) return ([.. pick.For(body)], figure);
        if (book.Find(what) is >= 0 and var part &&
            int.TryParse(number, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) &&
            value is >= FigureBook.Least and <= FigureBook.Most)
        {
            int[] values = [.. now];
            values[part] = value;
            return (values, figure);
        }
        throw new CommandException("/figure for the refined figure, /figure off for the game's body, /figure body on or off for the new " +
            "body model, /figure face on or off for the new face, /figure skinlight on, off or strong for the light under the skin, a figure (" +
            string.Join(", ", book.Picks.Select(p => p.Name.ToLowerInvariant())) + "), or a part with a number from -100 to 100, " +
            "such as /figure waist -40. Parts: " + string.Join(", ", book.Parts.Select(p => p.Id)));
    }

    private static bool Is(string? typed, string word) => word.Equals(typed, StringComparison.OrdinalIgnoreCase);

    /// <param name="worn">Whether the character wears any of our models: only they have the light the command sets.</param>
    public static string Describe(FigureBook book, int[]? values, Choice choice, bool faceFits, bool worn = true)
    {
        if (choice.Light is { } light)
            return (light switch
            {
                SkinLight.Off => "No light under your skin.",
                SkinLight.Strong => "Strong light under your skin: softer edges between light and shade.",
                _ => "Light under your skin, as usual.",
            }) + (worn ? "" : " It shows on the new body model and the new face, and you wear neither.");
        if (values is null && choice.NewFace is { } face)
            return !faceFits ? "Saved. Your face has no new version, so it stays as it is."
                : face ? "You wear the new version of your face." : "You wear the game's face.";
        if (values is null) return choice.NewBody == true ? "You wear the new body model." : "You wear the game's body model. Your figure stays.";
        var set = book.Parts.Select((p, i) => (p.Name, Value: values[i])).Where(p => p.Value != 0).ToArray();
        return set.Length > 0 ? "Your figure: " + string.Join(", ", set.Select(p => $"{p.Name.ToLowerInvariant()} {p.Value}")) + "."
            : choice.NewBody == false ? "The game's own body." : "The game's own figure.";
    }
}

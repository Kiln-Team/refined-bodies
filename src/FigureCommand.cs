// SPDX-License-Identifier: MIT
using System.Globalization;
using Kiln;
using RefinedBodies.Figure;
using RefinedBodies.Net;

namespace RefinedBodies;

/// <summary>What the character actually wears after /figure runs.</summary>
internal sealed record WornLook(int[] Values, WornModel Body, WornModel Face, bool FaceFits, IReadOnlyList<SkinLight> Lights, int[]? Contours = null, bool? Bandages = null);

/// <summary>What /figure means: the words a player typed, turned into slider values and the switches of the models. Pure.</summary>
internal static class FigureCommand
{
    /// <summary>The new values, null where the words don't touch them, and the choice; or an exception that tells the player what one
    /// can type.</summary>
    public static (int[]? Values, Choice Choice) Read(FigureBook book, BodyType body, int[] now, string? what, string? number, string? last = null)
    {
        var (values, _, choice) = Read(book, body, now, ContourBook.Zero(), what, number, last);
        return (values, choice);
    }

    private const string BounceHelp = "/figure bounce and a number from 0 to 400 for how strongly the body springs on your PC, /figure bounce off for not at all, " +
        "/figure bounce default for 100";

    /// <summary>"/figure bounce 150", "spring" or "springs" alike: a setting of the player's own PC, so it needs no character. False: the words mean something else.</summary>
    /// <param name="percent">Null: only the word, to hear how it is.</param>
    public static bool ReadBounce(string? what, string? number, string? last, out int? percent)
    {
        percent = null;
        if (!Is(what, "bounce") && !Is(what, "spring") && !Is(what, "springs")) return false;
        if (number is null && last is null) return true;
        if (last is not null) throw new CommandException(BounceHelp);
        if (Is(number, "off")) percent = 0;
        else if (Is(number, "default") || Is(number, "reset")) percent = BounceSetting.Usual;
        else if (int.TryParse(number!.TrimEnd('%'), NumberStyles.None, CultureInfo.InvariantCulture, out var typed) && typed <= BounceSetting.Most) percent = typed;
        else throw new CommandException(BounceHelp);
        return true;
    }

    private const string FitHelp = "/figure armorfit auto to tuck the body in under armor it would poke through on your PC, /figure armorfit off for full contours under everything";

    /// <summary>"/figure armorfit off": a setting of the player's own PC too. False: the words mean something else.</summary>
    /// <param name="on">Null: only the word, to hear how it is.</param>
    public static bool ReadArmorFit(string? what, string? number, string? last, out bool? on)
    {
        on = null;
        if (!Is(what, "armorfit") && !Is(what, "armourfit")) return false;
        if (number is null && last is null) return true;
        if (last is not null) throw new CommandException(FitHelp);
        if (Is(number, "off")) on = false;
        else if (Is(number, "auto") || Is(number, "on") || Is(number, "default") || Is(number, "reset")) on = true;
        else throw new CommandException(FitHelp);
        return true;
    }

    public static string DescribeArmorFit(bool on) => on
        ? "Armor fit is on auto on your PC: bodies are tucked in under armor they would poke through."
        : "Armor fit is off on your PC: bodies keep their full contours under all armor.";

    public static string DescribeBounce(int percent) => percent switch
    {
        0 => "Bounce is off on your PC: nothing springs.",
        BounceSetting.Usual => "Bounce is at 100% on your PC, as usual.",
        _ => $"Bounce is at {percent}% on your PC.",
    };

    /// <summary>Reads proportion and own-bone contour commands alike.</summary>
    public static (int[]? Values, int[]? Contours, Choice Choice) Read(FigureBook book, BodyType body, int[] now, int[] nowContours, string? what, string? number, string? last = null)
    {
        var figure = Choice.None with { Figure = true };
        if (last is not null)
        {
            what = $"{what} {number}";
            number = last;
        }
        if (what is null) return ([.. book.Picks[1].For(body)], null, figure);
        if (number is null && Is(what, "off")) return (new int[now.Length], ContourBook.Zero(), new Choice(true, false, false));
        if (Is(what, "body") && (Is(number, "on") || Is(number, "off"))) return (null, null, Choice.None with { NewBody = Is(number, "on") });
        if (Is(what, "face") && (Is(number, "on") || Is(number, "off"))) return (null, null, Choice.None with { NewFace = Is(number, "on") });
        if ((Is(what, "bandages") || Is(what, "wraps")) && (Is(number, "on") || Is(number, "off")))
            return (null, null, Choice.None with { Bandages = Is(number, "on") });
        if (Is(what, "skinlight") && Enum.GetNames<SkinLight>().FirstOrDefault(l => Is(number, l)) is { } light)
            return (null, null, Choice.None with { Light = Enum.Parse<SkinLight>(light) });
        if (Is(what, "contours") && (number is null || Is(number, "0") || Is(number, "off") || Is(number, "reset")))
            return (null, ContourBook.Zero(), figure);
        if (number is null && book.Picks.FirstOrDefault(p => Is(what, p.Id) || Is(what, Words.English("figure." + p.Id))) is { } pick) return ([.. pick.For(body)], null, figure);
        if (book.Find(what) is >= 0 and var part &&
            int.TryParse(number, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) &&
            value is >= FigureBook.Least and <= FigureBook.Most)
        {
            int[] values = [.. now];
            values[part] = value;
            return (values, null, figure);
        }
        if (ContourBook.Find(what) is >= 0 and var contour &&
            int.TryParse(number, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var cval) &&
            cval is >= FigureBook.Least and <= FigureBook.Most)
        {
            if (!ContourBook.ForBody(body).Contains(contour))
                throw new CommandException($"{ContourBook.Parts[contour].Name} does nothing on this body. Contours: {Contours(body)}");
            int[] contours = [.. nowContours];
            contours[contour] = cval;
            return (null, contours, figure);
        }
        throw new CommandException("/figure for the refined figure, /figure off for the game's body, /figure body on or off for the " +
            "detailed body, /figure face on or off for the detailed face (/face for its sliders), /figure bandages on or off for the bandages on the detailed body, /figure skinlight on, off or strong for the light under the skin, " + BounceHelp + ", " + FitHelp + ", a figure (" +
            string.Join(", ", book.Picks.Select(p => Words.English("figure." + p.Id).ToLowerInvariant())) + "), or a part with a number from -100 to 100, " +
            "such as /figure waist -40, /figure breastSize 50 or /figure gluteLift 20. Parts: " + string.Join(", ", book.Parts.Select(p => p.Id)) +
            ". Contours: " + Contours(body));
    }

    private static string Contours(BodyType body) => string.Join(", ", ContourBook.ForBody(body).Select(i => ContourBook.Parts[i].Id));

    private static bool Is(string? typed, string word) => word.Equals(typed, StringComparison.OrdinalIgnoreCase);

    public static string Describe(FigureBook book, Choice choice, WornLook after)
    {
        if (choice.Light is { } light)
        {
            var lights = after.Lights.Distinct().ToArray();
            if (lights.Length == 0) return LightText(light) + " It shows on the detailed body and the detailed face, and you wear neither.";
            if (lights.Length == 1) return (lights[0] == light ? "" : "Saved. ") + LightText(lights[0]);
            return "Saved. Your models use different lights under your skin.";
        }
        if (choice.Bandages is { } bandages)
        {
            if (after.Bandages is { } worn) return (worn == bandages ? "" : "Saved. ") + (worn ? "You wear the bandages." : "You wear no bandages.");
            return "Saved. " + (after.Body == WornModel.Game ? "The game's own body always has its bandages: this is for the detailed one."
                : "You wear another mod's parts there.");
        }
        if (!choice.Figure && choice.NewFace is { } face)
        {
            if (after.Face == WornModel.Detailed)
                return face ? "You wear the detailed version of your face." : "Saved. You wear the detailed version of your face.";
            if (!after.FaceFits) return "Saved. Your face has no detailed version, so it stays as it is.";
            if (after.Face == WornModel.Other) return "Saved. You wear another mod's head.";
            return face ? "Saved. You wear the game's face." : "You wear the game's face.";
        }
        if (!choice.Figure && choice.NewBody is { } body)
        {
            if (after.Body == WornModel.Detailed)
                return body ? "You wear the detailed body." : "Saved. You wear the detailed body.";
            if (after.Body == WornModel.Other) return "Saved. You wear another mod's body.";
            return body ? "Saved. You wear the game's own body." : "You wear the game's own body. Your figure stays.";
        }
        var set = book.Parts.Select((p, i) => (p.Name, Value: after.Values[i])).Where(p => p.Value != 0)
            .Concat((after.Contours ?? []).Select((v, i) => (ContourBook.Parts[i].Name, Value: v)).Where(p => p.Value != 0))
            .ToArray();
        var reply = set.Length > 0 ? "Your figure: " + string.Join(", ", set.Select(p => $"{p.Name.ToLowerInvariant()} {p.Value}")) + "."
            : choice.NewBody == false && after.Body == WornModel.Game ? "The game's own body." : "The game's own figure.";
        if (choice.NewBody == false && after.Body != WornModel.Game)
            reply += after.Body == WornModel.Detailed ? " You wear the detailed body." : " You wear another mod's body.";
        if (choice.NewFace == false && (after.Face == WornModel.Detailed || (after.FaceFits && after.Face == WornModel.Other)))
            reply += after.Face == WornModel.Detailed ? " You wear the detailed version of your face." : " You wear another mod's head.";
        return reply;
    }

    private static string LightText(SkinLight light) => light switch
    {
        SkinLight.Off => "No light under your skin.",
        SkinLight.Strong => "Strong light under your skin: softer edges between light and shade.",
        _ => "Light under your skin, as usual.",
    };
}

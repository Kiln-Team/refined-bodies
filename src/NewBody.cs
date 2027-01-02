// SPDX-License-Identifier: MIT
using System.Globalization;
using System.Text.Json;
using Kiln;
using RefinedBodies.Figure;

namespace RefinedBodies;

/// <summary>How much light goes under the skin of our models (/figure skinlight). A material can't change while the game runs, so every model is
/// in the package once for each: "body-chest", "unlit-body-chest" and "strong-body-chest" are the same files with another skin.</summary>
internal enum SkinLight { On, Off, Strong }

/// <summary>Which model a character actually wears in our body or head slots.</summary>
internal enum WornModel { Game, Detailed, Other }

internal static class SkinLights
{
    private static readonly (SkinLight Light, string Prefix)[] Names =
        [(SkinLight.On, "refined-bodies:"), (SkinLight.Off, "refined-bodies:unlit-"), (SkinLight.Strong, "refined-bodies:strong-")];

    /// <summary>What a block of ours is: "refined-bodies:strong-body-chest" is "body-chest" with the strong light. Null: neither a body nor a head.</summary>
    public static (string Name, SkinLight Light)? Of(string? block)
    {
        foreach (var (light, prefix) in Names)
            if (block?.StartsWith(prefix, StringComparison.Ordinal) == true && block[prefix.Length..] is var name &&
                (name.StartsWith("body-", StringComparison.Ordinal) || name.StartsWith("head-", StringComparison.Ordinal))) return (name, light);
        return null;
    }

    /// <summary>Our block under one of the nude add-on's: "refined-bodies:strong-body-chest" for "refined-bodies-nude:strong-nude-body-chest".
    /// Null: not one of the add-on's.</summary>
    public static string? UnderAddOn(string? block)
    {
        foreach (var (_, prefix) in Names)
            if (prefix.Replace(":", "-nude:") + "nude-body-" is var over && block?.StartsWith(over, StringComparison.Ordinal) == true)
                return prefix + "body-" + block[over.Length..];
        return null;
    }

    /// <summary>The part with that light, or the usual one where the package has none.</summary>
    public static LookItemRef? Pick(IEnumerable<(LookItemRef Part, SkinLight Light)> parts, SkinLight light)
    {
        LookItemRef? usual = null;
        foreach (var p in parts)
            if (p.Light == light) return p.Part;
            else if (p.Light == SkinLight.On) usual = p.Part;
        return usual;
    }

    /// <summary>The look with one of our parts, or the game's own, laid over what the character wears: at the barber the draft doesn't tell what
    /// that is, and the figure on the screen can only be given another part, not have one taken off. What another mod gave it, or hid, stays.</summary>
    /// <param name="ours">All of ours for the slot, however they look.</param>
    /// <param name="put">The one of them to wear. Null: the game's.</param>
    public static CharacterLook Over(CharacterLook look, BodyPartSlot slot, IEnumerable<LookItemRef> ours, bool on, LookItemRef? put, LookItemRef? worn, LookItemRef? game)
    {
        if (look.Part(slot) is not null || (worn is { } other && !ours.Contains(other))) return look;
        var part = on ? put : worn is null ? null : game;
        return part is { } shown && shown != worn ? look.WithPart(slot, shown) : look;
    }
}

/// <summary>The new body models: this mod's body parts called "body-..." (blocks/body.json, "bodyParts"), each once for every light under the
/// skin. None in the package: the switch doesn't show and nothing here does anything. The heads ("head-...") have a switch of their own.</summary>
/// <param name="parts">The body as it comes: with bandages on its arms, hands, lower legs and feet.</param>
/// <param name="bare">The pieces with bandages once more without them, "body-hands-bare". Null or none: the bandages stay on.</param>
internal sealed class NewBody(Func<IReadOnlyList<(BodyPartSlot Slot, LookItemRef Part, SkinLight Light)>> parts,
    Func<IReadOnlyList<(BodyPartSlot Slot, LookItemRef Part, SkinLight Light)>>? bare = null)
{
    // At the end, for the nude add-on knows our parts by how their names begin
    internal const string BareName = "-bare";

    public static NewBody OfThisMod { get; } = new(() => Ours(false), () => Ours(true));

    private static IReadOnlyList<(BodyPartSlot, LookItemRef, SkinLight)> Ours(bool bare) =>
        [.. from p in CharacterCatalog.AllParts where p.IsMod
            let ours = SkinLights.Of(p.BlockKey)
            where ours?.Name.StartsWith("body-", StringComparison.Ordinal) == true && ours.Value.Name.EndsWith(BareName, StringComparison.Ordinal) == bare
            select (p.Part, p.Id, ours.Value.Light)];

    private List<(BodyPartSlot Slot, LookItemRef Part, SkinLight Light, bool Bare)> All() =>
        [.. parts().Select(p => (p.Slot, p.Part, p.Light, false)), .. (bare?.Invoke() ?? []).Select(p => (p.Slot, p.Part, p.Light, true))];

    public bool Exists => All().Count > 0;

    /// <summary>Whether the bandages can come off.</summary>
    public bool HasBare => bare?.Invoke().Count > 0;

    public bool Has(SkinLight light) => All().Any(p => p.Light == light);

    /// <summary>Whether the look wears any of the parts.</summary>
    public bool IsOn(CharacterLook look) => All().Any(p => look.Part(p.Slot) == p.Part);

    /// <summary>What the look wears in the new body's slots.</summary>
    public WornModel Worn(CharacterLook look)
    {
        var all = All();
        if (all.Any(p => look.Part(p.Slot) == p.Part)) return WornModel.Detailed;
        return all.Count > 0 && all.GroupBy(p => p.Slot).All(s => look.Part(s.Key) is { } worn && s.All(p => p.Part != worn))
            ? WornModel.Other : WornModel.Game;
    }

    /// <summary>Whether the look's parts of ours have their bandages. Null: it wears none that comes without.</summary>
    public bool? Bandages(CharacterLook look)
    {
        bool? on = null;
        foreach (var slot in All().GroupBy(p => p.Slot).Where(s => s.Any(p => p.Bare)))
            foreach (var p in slot)
                if (look.Part(slot.Key) == p.Part)
                    if (p.Bare) return false;
                    else on = true;
        return on;
    }

    public IEnumerable<SkinLight> Lights(CharacterLook look) =>
        from p in All() where look.Part(p.Slot) == p.Part select p.Light;

    /// <summary>The light of any part of ours worn in these slots, or null.</summary>
    public SkinLight? LightOf(Func<BodyPartSlot, LookItemRef?> worn)
    {
        foreach (var slot in All().GroupBy(p => p.Slot))
            if (worn(slot.Key) is { } item)
                foreach (var p in slot)
                    if (p.Part == item) return p.Light;
        return null;
    }

    /// <summary>The look with the new body, or with the game's; <paramref name="on"/> null: as it is. Ours always with that light, and with or
    /// without bandages. A part another mod or a server gave the character stays.</summary>
    public CharacterLook Put(CharacterLook look, bool? on, SkinLight light = SkinLight.On, bool bandages = true)
    {
        foreach (var slot in All().GroupBy(p => p.Slot))
        {
            var worn = look.Part(slot.Key);
            if (worn is not null && slot.All(p => p.Part != worn)) continue;
            var part = on ?? worn is not null ? Pick(slot, light, bandages) : null;
            if (part != worn) look = part is { } ours ? look.WithPart(slot.Key, ours) : look.WithoutPart(slot.Key);
        }
        return look;
    }

    /// <summary>The look the large figure shows at the barber, with the new body or with the game's (<see cref="SkinLights.Over"/>).</summary>
    public CharacterLook Show(CharacterLook look, bool on, SkinLight light, bool bandages, Func<BodyPartSlot, LookItemRef?> worn, Func<BodyPartSlot, LookItemRef?> game)
    {
        foreach (var slot in All().GroupBy(p => p.Slot))
            look = SkinLights.Over(look, slot.Key, slot.Select(p => p.Part), on, Pick(slot, light, bandages), worn(slot.Key), game(slot.Key));
        return look;
    }

    // A piece without bandages of its own has only the one way it comes.
    private static LookItemRef? Pick(IEnumerable<(BodyPartSlot, LookItemRef Part, SkinLight Light, bool Bare)> slot, SkinLight light, bool bandages) =>
        (bandages ? null : SkinLights.Pick(slot.Where(p => p.Bare).Select(p => (p.Part, p.Light)), light)) ??
        SkinLights.Pick(slot.Where(p => !p.Bare).Select(p => (p.Part, p.Light)), light);
}

/// <summary>Our versions of faces the game has: this mod's body parts called "head-...". Each stands in for one face, only while the
/// character wears that one; every other face, and a head of another mod, stays. None in the package: the switch doesn't show.</summary>
/// <param name="another">Whether a preset is a face of its own: a mod's, ours too, that brings its own head ("characterPresets" with "parts") and
/// is picked as a tile. The switch has no say there, although such a preset is made from one of the game's.</param>
internal sealed class NewFace(Func<IReadOnlyList<(CharacterPresetRef Face, BodyType Body, LookItemRef Part, SkinLight Light)>> faces, Func<CharacterPresetRef, bool>? another = null)
{
    /// <summary>The faces that can have a version of ours (data/faces.json). The game's faces come with its presets.</summary>
    internal static IReadOnlyList<(string Block, CharacterPresetRef Face, BodyType Body, string Head)> Table { get; } = Read(OwnFiles.Text("faces.json"));

    /// <summary>The name of the game's own part in a slot of the look's face: its head, and one of the game's three bodies, which the old faces have
    /// for themselves (tools/game_faces.py compares that with the game). Null for a face that isn't in the table.</summary>
    internal static string? GamePart(CharacterLook look, BodyPartSlot slot)
    {
        var face = FaceOf(look);
        foreach (var f in Table)
            if (f.Face == face)
                return slot == BodyPartSlot.Head ? f.Head
                    : $"VC_Body_{slot}_{(!f.Head.Contains("_elder_", StringComparison.Ordinal) ? "01" : f.Body == BodyType.Male ? "Male_04_elder" : "Female_05_elder")}";
        return null;
    }

    private static CharacterPresetRef FaceOf(CharacterLook look) => CharacterCatalog.Preset(look.Preset)?.Base ?? look.Preset;

    public static NewFace OfThisMod { get; } = new(() =>
        [.. from part in CharacterCatalog.Parts(BodyPartSlot.Head) where part.IsMod
            let block = SkinLights.Of(part.BlockKey) where block is not null
            join ours in Table on block.Value.Name equals ours.Block select (ours.Face, ours.Body, part.Id, block.Value.Light)],
        preset => CharacterCatalog.Preset(preset)?.Parts.ContainsKey(BodyPartSlot.Head) == true);

    public bool Exists => faces().Count > 0;

    public bool Has(SkinLight light) => faces().Any(f => f.Light == light);

    /// <summary>Whether the look's face has a version of ours. A mod's preset without a head of its own has the face of the game's preset it is
    /// made from.</summary>
    public bool Fits(CharacterLook look) => For(look).Length > 0;

    public bool IsOn(CharacterLook look) => look.Part(BodyPartSlot.Head) is { } worn && For(look).Any(f => f.Part == worn);

    public WornModel Worn(CharacterLook look) =>
        IsOn(look) ? WornModel.Detailed : look.Part(BodyPartSlot.Head) is not null ? WornModel.Other : WornModel.Game;

    public IEnumerable<SkinLight> Lights(CharacterLook look) =>
        look.Part(BodyPartSlot.Head) is { } worn ? from f in For(look) where f.Part == worn select f.Light : [];

    /// <summary>The light of a head of ours worn in the head slot, or null.</summary>
    public SkinLight? LightOf(LookItemRef? worn)
    {
        if (worn is not { } item) return null;
        foreach (var f in faces())
            if (f.Part == item) return f.Light;
        return null;
    }

    /// <summary>The look with our version of its face, or with the game's; <paramref name="on"/> null: as it is. Ours always with that light, and
    /// never on a character with another face.</summary>
    public CharacterLook Put(CharacterLook look, bool? on, SkinLight light = SkinLight.On)
    {
        if (another?.Invoke(look.Preset) == true) return look;
        var worn = look.Part(BodyPartSlot.Head);
        if (worn is not null && faces().All(f => f.Part != worn)) return look;
        var part = on ?? worn is not null ? SkinLights.Pick(For(look), light) : null;
        return part == worn ? look : part is { } ours ? look.WithPart(BodyPartSlot.Head, ours) : look.WithoutPart(BodyPartSlot.Head);
    }

    /// <summary>The look the large figure shows at the barber, with our version of its face or with the game's (<see cref="SkinLights.Over"/>).</summary>
    public CharacterLook Show(CharacterLook look, bool on, SkinLight light, Func<BodyPartSlot, LookItemRef?> worn, Func<BodyPartSlot, LookItemRef?> game) =>
        SkinLights.Over(look, BodyPartSlot.Head, For(look).Select(f => f.Part), on, SkinLights.Pick(For(look), light), worn(BodyPartSlot.Head), game(BodyPartSlot.Head));

    private static (string, CharacterPresetRef, BodyType, string)[] Read(string json)
    {
        using var file = JsonDocument.Parse(json);
        return [.. file.RootElement.GetProperty("faces").EnumerateArray().Select(f => ("head-" + f.GetProperty("id").GetString(),
            new CharacterPresetRef(uint.Parse(f.GetProperty("preset").GetString()!, NumberStyles.HexNumber, CultureInfo.InvariantCulture)),
            Enum.Parse<BodyType>(f.GetProperty("body").GetString()!, true), f.GetProperty("head").GetString()!))];
    }

    private (LookItemRef Part, SkinLight Light)[] For(CharacterLook look)
    {
        if (another?.Invoke(look.Preset) == true) return [];
        var face = FaceOf(look);
        return [.. faces().Where(f => f.Face == face && f.Body == look.Body).Select(f => (f.Part, f.Light))];
    }
}

/// <summary>What a player chose for one character; travels with the character.</summary>
internal sealed class BodyChoice
{
    public const string Key = "new-body", FaceKey = "new-face", BandagesKey = "bandages";

    public bool On { get; set; }
}

/// <summary>The light under the skin a player chose for one character: "Off", "On" or "Strong". A word this version doesn't know counts as none.</summary>
internal sealed class LightChoice
{
    public const string Key = "skin-light";

    public string Light { get; set; } = "";
}

/// <summary>That a character has a figure: given once, or its player's own choice, the game's included.</summary>
internal sealed class FigureChoice
{
    public const string Key = "figure-chosen";

    public bool On { get; set; }

    /// <summary>How many old Refined figures this mod knew then (data/old-figures.json). Only those that got old after it are
    /// replaced: the same sizes can also be set by hand on today's sliders. Missing up to 0.2.2: 0.</summary>
    public int Known { get; set; }
}

/// <summary>The server's settings (kiln/config/refined-bodies-server.json, and the mod's page in the Kiln menu).</summary>
public sealed class ServerSettings
{
    [Comment("On: every character has the detailed body, until its player switches it off in the barber. Off: only characters " +
        "whose player switched it on have it.")]
    public bool NewBodyForEverybody { get; set; } = true;

    [Comment("On: every character whose face has a detailed version wears it, until its player switches it off in the " +
        "barber. Every other face stays. Off: only characters whose player switched it on have it.")]
    public bool NewFaceForEverybody { get; set; } = true;

    [Comment("On: the detailed body has bandages on its arms, hands, lower legs and feet, until its player takes them off. Off: it has " +
        "none, until its player puts them on.")]
    public bool BandagesForEverybody { get; set; } = true;

    [Comment("Give Refined once to characters without a figure or any bone sizes. Original and /figure off keep the game's figure.")]
    public bool NewFigureForEverybody { get; set; } = true;
}

// SPDX-License-Identifier: MIT
using Kiln;
using RefinedBodies.Figure;

namespace RefinedBodies.Net;

internal static class Limits
{
    public const string Channel = "refined-bodies:figure", Version = "5";
    /// <summary>A channel of its own, since 1.1.1: one more message on the other would shut out 1.1.0.</summary>
    public const string BounceChannel = "refined-bodies:bounce", BounceVersion = "1";
    /// <summary>The highest bit of a request's number: whoever asks knows about bandages (since 1.1.1). The answer comes back with the same number, and only
    /// then says how they are, which is how the asker learns that the server knows them too. 1.1.0 counts from 0, never sets it, and gets only what it can read.</summary>
    public const uint KnowsBandages = 1u << 31;
    /// <summary>The next bit, in the same way: whoever asks knows all sliders of the glutes and hips (<see cref="ContourPart.Since111"/>). Without it the answer names
    /// only the eight contours of 1.1.0, for that one drops an answer with a name it doesn't know. With it an answer that names them is from a server that takes
    /// them, and one without is not: then they are never sent.</summary>
    public const uint KnowsLower = 1u << 30;

    /// <summary>The third, in the same way: whoever asks knows the sliders of the face (<see cref="FaceBook.Parts"/>). An answer with their names is from a server that takes
    /// them; to any other they are never sent, for it would turn the whole message away.</summary>
    public const uint KnowsFace = 1u << 29;

    /// <summary>Parts: the 15 proportions, 13 contours and 34 of the face are 62 (32 up to the first 1.1.1, which never gets more than 28).</summary>
    public const int MessageBytes = 4096, Parts = 64, PartIdBytes = 32, Characters = 16, TextBytes = 256;

    public static int Count(ref NetReader r, int most)
    {
        // Both lists are short enough that a valid count always occupies one byte.
        var count = r.Byte();
        return count <= most ? count : throw new NetFormatException($"at most {most} entries");
    }

    public static void End(ref NetReader r)
    {
        // The game transports whole words.
        if (r.Remaining > 3 || r.Rest().IndexOfAnyExcept((byte)0) >= 0) throw new NetFormatException("unexpected trailing data");
    }

    public static void Write(NetWriter w, IReadOnlyList<(string Part, long Value)> values)
    {
        w.VarUInt((ulong)values.Count);
        foreach (var (part, value) in values) w.String(part).VarInt(value);
    }

    public static (string, long)[] Read(ref NetReader r)
    {
        var values = new (string, long)[Count(ref r, Parts)];
        for (var i = 0; i < values.Length; i++)
        {
            var part = r.String(PartIdBytes);
            var start = r.Position;
            var value = r.VarInt();
            // Sliders need at most two bytes. Reject overflow encodings even if a reader truncated them.
            if (r.Position - start > 2 && value is >= FigureBook.Least and <= FigureBook.Most) throw new NetFormatException("invalid slider number");
            values[i] = (part, value);
        }
        return values;
    }
}

/// <summary>The creator stores the actual figure in Kiln's draft. Even a choice of Game needs a separate mark.</summary>
internal sealed record Choice(bool Figure, bool? NewBody, bool? NewFace, SkinLight? Light = null, bool? Bandages = null)
{
    public static Choice None { get; } = new(false, null, null);

    // bits 0 and 1 the body, 2 the figure, 3 and 4 the face, 5 and 6 the light under the skin: 0 no choice, else SkinLight + 1. 7: the bandages follow in a
    // byte of their own, which 1.1.0 can't read: only for a server that knows them (Limits.KnowsBandages)
    public void Encode(NetWriter w)
    {
        w.Byte((byte)(Bits(NewBody) | (Figure ? 4 : 0) | Bits(NewFace) << 3 | (Light is { } l ? (int)l + 1 : 0) << 5 | (Bandages is null ? 0 : 128)));
        if (Bandages is not null) w.Byte((byte)Bits(Bandages));
    }

    public static Choice Decode(ref NetReader r)
    {
        var flags = r.Byte();
        var light = flags >> 5 & 3;
        return new Choice((flags & 4) != 0, Switch(flags & 3), Switch(flags >> 3 & 3), light == 0 ? null : (SkinLight)(light - 1),
            flags < 128 ? null : Switch(r.Byte()) ?? throw new NetFormatException("invalid choice"));
    }

    internal static int Bits(bool? on) => on switch { null => 0, true => 1, false => 2 };

    internal static bool? Switch(int bits) => bits switch { 0 => null, 1 => true, 2 => false, _ => throw new NetFormatException("invalid choice") };
}

/// <summary>Ask for the sender's own figure. The request number distinguishes replies to different visits.</summary>
internal sealed record Ask(uint Request, IReadOnlyList<(Guid Character, Choice Choice)> Chosen) : INetMessage<Ask>
{
    public void Encode(NetWriter w)
    {
        w.UInt32(Request).VarUInt((ulong)Chosen.Count);
        foreach (var (character, choice) in Chosen) choice.Encode(w.Guid(character));
    }

    public static Ask Decode(ref NetReader r)
    {
        var request = r.UInt32();
        var chosen = new (Guid, Choice)[Limits.Count(ref r, Limits.Characters)];
        for (var i = 0; i < chosen.Length; i++) chosen[i] = (r.Guid(), Choice.Decode(ref r));
        Limits.End(ref r);
        return new Ask(request, chosen);
    }
}

/// <summary>Apply slider values or just remember a choice already applied by Kiln. The id is a guard against reuse.</summary>
internal sealed record Wear(uint Request, Guid Character, Choice Choice, IReadOnlyList<(string Part, long Value)>? Values) : INetMessage<Wear>
{
    public void Encode(NetWriter w)
    {
        Choice.Encode(w.UInt32(Request).Guid(Character));
        w.Byte(Values is null ? (byte)1 : (byte)2);
        if (Values is not null) Limits.Write(w, Values);
    }

    public static Wear Decode(ref NetReader r)
    {
        var result = new Wear(r.UInt32(), r.Guid(), Choice.Decode(ref r), r.Byte() switch
        {
            1 => null, 2 => Limits.Read(ref r), _ => throw new NetFormatException("invalid edit"),
        });
        Limits.End(ref r);
        return result;
    }
}

/// <summary>/figure bounce of a player on somebody else's server: Kiln runs chat commands there, and the setting is on the player's PC. The server keeps nothing.</summary>
internal sealed record SetBounce(int Percent) : INetMessage<SetBounce>
{
    public void Encode(NetWriter w) => w.VarUInt((ulong)Percent);

    public static SetBounce Decode(ref NetReader r)
    {
        var percent = r.VarUInt();
        Limits.End(ref r);
        return percent <= BounceSetting.Most ? new((int)percent) : throw new NetFormatException("invalid bounce");
    }
}

/// <summary>/figure armorfit of a player on somebody else's server, as <see cref="SetBounce"/>.</summary>
internal sealed record SetArmorFit(bool On) : INetMessage<SetArmorFit>
{
    public void Encode(NetWriter w) => w.Bool(On);

    public static SetArmorFit Decode(ref NetReader r)
    {
        var on = r.Bool();
        Limits.End(ref r);
        return new(on);
    }
}

/// <summary>What the server sees now. Taken acknowledges a pending choice from the creator.</summary>
/// <param name="Bandages">Null: the server doesn't know them, or the asker doesn't (<see cref="Limits.KnowsBandages"/>).</param>
internal sealed record Has(uint Request, Guid Character, bool Taken, IReadOnlyList<(string Part, long Value)> Values, bool NewBody,
    bool NewFace, string Refused, bool? Bandages = null) : INetMessage<Has>
{
    public void Encode(NetWriter w)
    {
        Limits.Write(w.UInt32(Request).Guid(Character).Bool(Taken), Values);
        w.Bool(NewBody).Bool(NewFace).String(Refused);
        if (Bandages is not null) w.Byte((byte)Choice.Bits(Bandages));
    }

    public static Has Decode(ref NetReader r)
    {
        // Without the last one there is nothing more, or the transport's zeros.
        var result = new Has(r.UInt32(), r.Guid(), r.Bool(), Limits.Read(ref r), r.Bool(), r.Bool(), r.String(Limits.TextBytes),
            r.Remaining > 0 ? Choice.Switch(r.Byte()) : null);
        Limits.End(ref r);
        return result;
    }
}

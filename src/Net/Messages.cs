// SPDX-License-Identifier: MIT
using Kiln;
using RefinedBodies.Figure;

namespace RefinedBodies.Net;

internal static class Limits
{
    public const string Channel = "refined-bodies:figure", Version = "4";
    public const int MessageBytes = 4096, Parts = 32, PartIdBytes = 32, Characters = 16, TextBytes = 256;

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
internal sealed record Choice(bool Figure, bool? NewBody, bool? NewFace, SkinLight? Light = null)
{
    public static Choice None { get; } = new(false, null, null);

    // bits 0 and 1 the body, 2 the figure, 3 and 4 the face, 5 and 6 the light under the skin: 0 no choice, else SkinLight + 1
    public void Encode(NetWriter w) => w.Byte((byte)(Bits(NewBody) | (Figure ? 4 : 0) | Bits(NewFace) << 3 | (Light is { } l ? (int)l + 1 : 0) << 5));

    public static Choice Decode(ref NetReader r)
    {
        var flags = r.Byte();
        return flags < 128 ? new Choice((flags & 4) != 0, Switch(flags & 3), Switch(flags >> 3 & 3), flags < 32 ? null : (SkinLight)((flags >> 5) - 1)) : throw new NetFormatException("invalid choice");
    }

    private static int Bits(bool? on) => on switch { null => 0, true => 1, false => 2 };

    private static bool? Switch(int bits) => bits switch { 0 => null, 1 => true, 2 => false, _ => throw new NetFormatException("invalid choice") };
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

/// <summary>What the server sees now. Taken acknowledges a pending choice from the creator.</summary>
internal sealed record Has(uint Request, Guid Character, bool Taken, IReadOnlyList<(string Part, long Value)> Values, bool NewBody,
    bool NewFace, string Refused) : INetMessage<Has>
{
    public void Encode(NetWriter w)
    {
        Limits.Write(w.UInt32(Request).Guid(Character).Bool(Taken), Values);
        w.Bool(NewBody).Bool(NewFace).String(Refused);
    }

    public static Has Decode(ref NetReader r)
    {
        var result = new Has(r.UInt32(), r.Guid(), r.Bool(), Limits.Read(ref r), r.Bool(), r.Bool(), r.String(Limits.TextBytes));
        Limits.End(ref r);
        return result;
    }
}

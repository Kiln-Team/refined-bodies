// SPDX-License-Identifier: MIT
using System.Globalization;
using Kiln;

namespace RefinedBodies.Figure;

/// <summary>What a draft may carry to a server. Kiln sends the bones that changed in one visit as text of at most 32 KiB, and when they are more, none of them. So where many armor
/// mods follow the contours, copies for their sets are left out of a draft until the rest fits: the server makes them again when it has the draft
/// (<see cref="ContourBook.SyncMirrors"/>).</summary>
internal static class DraftRoom
{
    /// <summary>For the bones: 5 KiB stay for the figure, the hair and the colours in the same text.</summary>
    public const int Bytes = 27 * 1024;

    /// <param name="before">The shape the screen opened with: what is as it was there isn't sent.</param>
    public static BodyShape Fit(BodyShape shape, BodyShape before, int bytes = Bytes)
    {
        var (own, old) = (shape.OwnBones, before.OwnBones);
        int Cost(string name, BoneAdjustment? now) => now == old.GetValueOrDefault(name) ? 0 : Length(name, now);
        var total = own.Sum(b => Cost(b.Key, b.Value)) + old.Keys.Where(k => !own.ContainsKey(k)).Sum(k => Cost(k, null));
        if (total <= bytes) return shape;
        var kept = new Dictionary<string, BoneAdjustment>(own, StringComparer.Ordinal);
        foreach (var name in own.Keys.Where(ContourBook.IsMirror).Reverse().ToArray())
        {
            if (total <= bytes) break;
            total += Cost(name, null) - Cost(name, own[name]);
            kept.Remove(name);
        }
        return shape with { OwnBones = kept };
    }

    /// <summary>How long a bone is in that text: "set/bone":{"o":[x,y,z],"r":[x,y,z,w],"s":[x,y,z]} and a comma.</summary>
    internal static int Length(string name, BoneAdjustment? a)
    {
        var length = name.Length + 6;
        if (a is null) return length;
        if (a.Offset != default) length += Numbers(a.Offset.X, a.Offset.Y, a.Offset.Z);
        if (!a.Rotation.IsIdentity) length += Numbers(a.Rotation.X, a.Rotation.Y, a.Rotation.Z, a.Rotation.W);
        if (a.Scale != System.Numerics.Vector3.One) length += Numbers(a.Scale.X, a.Scale.Y, a.Scale.Z);
        return length;

        static int Numbers(params ReadOnlySpan<float> numbers)
        {
            var sum = 7 + numbers.Length - 1;
            foreach (var n in numbers) sum += n.ToString("R", CultureInfo.InvariantCulture).Length;
            return sum;
        }
    }
}

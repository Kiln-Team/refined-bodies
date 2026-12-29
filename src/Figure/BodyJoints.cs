// SPDX-License-Identifier: MIT
using System.Globalization;
using Kiln;

namespace RefinedBodies.Figure;

/// <summary>The joints of the player's body and the names BodyProportions knows them by, and which sizes a shape gives them
/// (the same order as Kiln's: the width, the wide groups, the narrow ones, single bones).</summary>
internal static class BodyJoints
{
    public const int Count = 102;

    private static readonly Dictionary<string, int[]> Groups = new(StringComparer.Ordinal)
    {
        ["Hips"] = [1], ["Spine"] = [.. Run(10, 15), 98, 99], ["Shoulders"] = [39, 69], ["Neck"] = [16], ["Head"] = Run(17, 38),
        ["ArmL"] = [.. Run(40, 43), 67, 68], ["ArmR"] = [.. Run(70, 73), 96, 97], ["HandL"] = Run(44, 66), ["HandR"] = Run(74, 95),
        ["LegL"] = Run(2, 4), ["LegR"] = Run(6, 8), ["FootL"] = [5], ["FootR"] = [9],
        ["Arms"] = [.. Run(40, 43), 67, 68, .. Run(70, 73), 96, 97], ["Hands"] = [.. Run(44, 66), .. Run(74, 95)],
        ["Legs"] = [.. Run(2, 4), .. Run(6, 8)], ["Feet"] = [5, 9], ["Body"] = Run(1, 99),
    };

    public static bool IsGroup(string name) => Groups.ContainsKey(name);

    /// <summary>The joints a name stands for: a group, "j3" or "j3_KneeL". Empty: not a name of the body.</summary>
    public static int[] Of(string name)
    {
        if (Groups.TryGetValue(name, out var group)) return group;
        var digits = name.StartsWith('j') ? name[1..].Split('_')[0] : "";
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var joint) && joint < Count ? [joint] : [];
    }

    /// <summary>The name <paramref name="bones"/> already uses for this bone or group: "j3" may be saved as "j3_KneeL", and
    /// Kiln refuses one bone under two names.</summary>
    public static string NameIn(IReadOnlyDictionary<string, BoneSize> bones, string name)
    {
        if (bones.ContainsKey(name) || IsGroup(name)) return name;
        var joint = Of(name)[0];
        return bones.Keys.FirstOrDefault(k => !IsGroup(k) && Of(k) is [var j] && j == joint) ?? name;
    }

    /// <summary>The size every joint is drawn with.</summary>
    public static BoneSize[] Sizes(BodyShape shape)
    {
        var sizes = new BoneSize[Count];
        Array.Fill(sizes, new BoneSize());
        foreach (var (joints, size, _) in Layers(shape))
            foreach (var joint in joints) sizes[joint] = size;
        return sizes;
    }

    /// <summary>The size this bone or group has without an entry of its own in Bones: from the width, the shape's named
    /// parts and wider groups.</summary>
    public static BoneSize Under(BodyShape shape, string name)
    {
        var mine = Of(name);
        var under = new BoneSize();
        foreach (var (joints, size, isEntry) in Layers(shape))
            if (joints.Contains(mine[0]) && (isEntry ? joints.Length > mine.Length : joints.Length >= mine.Length)) under = size;
        return under;
    }

    // in the order in which they count: a later one replaces an earlier one
    private static IEnumerable<(int[] Joints, BoneSize Size, bool IsEntry)> Layers(BodyShape shape)
    {
        var wide = (shape.Width ?? shape.Height) / shape.Height;
        yield return (Groups["Body"], new BoneSize(1, float.IsFinite(wide) && wide > 0 ? wide : 1), false);
        if (shape.Proportions is not { } p) yield break;
        foreach (var (group, size) in new[]
                 {
                     ("Head", p.Head), ("Neck", p.Neck), ("Spine", p.Torso), ("Shoulders", p.Torso), ("Arms", p.Arms),
                     ("Hands", p.Hands), ("Legs", p.Legs), ("Feet", p.Feet),
                 })
            if (size is not null) yield return (Groups[group], size, false);
        foreach (var (name, size) in p.Bones.OrderBy(b => IsGroup(b.Key) ? -Of(b.Key).Length : 0).ThenBy(b => b.Key, StringComparer.Ordinal))
            yield return (Of(name), size, true);
    }

    private static int[] Run(int from, int to) => [.. Enumerable.Range(from, to - from + 1)];
}

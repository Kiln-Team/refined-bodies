// SPDX-License-Identifier: MIT
using System.Numerics;
using Kiln;
using RefinedBodies.Figure;

namespace RefinedBodies.Fit;

/// <summary>The parts of the body that are tucked in under armor that doesn't move with it.</summary>
[Flags]
internal enum Tuck { None = 0, Chest = 1, Hips = 2 }

/// <summary>One of the body's own bones: where it rests, and where it goes under stiff armor.</summary>
/// <param name="Place">Its rest in the frame of the game's bone it hangs on, metres, the game's axes.</param>
/// <param name="Rest">Its rest turn in that frame.</param>
/// <param name="Scale">Its size under armor.</param>
/// <param name="Offset">How far it moves under armor, metres, the game's axes.</param>
internal sealed record TuckedBone(string Name, Tuck Region, Vector3 Place, Quaternion Rest, Vector3 Scale, Vector3 Offset)
{
    /// <summary>In the world, on this PC only: in place of the character's own contours, whatever they are. So it is the same for a guest's figure, which
    /// Kiln doesn't tell a client.</summary>
    public BoneTurn Turn { get; } = new() { Rotation = Rest, Offset = Place + Offset, Scale = Scale, Replaces = true };

    /// <summary>The same as a part of a shape, for the game's pictures of the player: there it counts from the rest.</summary>
    public BoneAdjustment Adjustment { get; } = new() { Scale = Scale, Offset = Offset };
}

/// <summary>How the body's contours are tucked in. The numbers are measured: tools/armor_fit/README.md. The rests are those of the models
/// (tools/check_tuck.py compares them).</summary>
internal static class TuckBook
{
    /// <summary>The sets of the bodies themselves. Armor with the rig has a set of its own, which stays as the player made it.</summary>
    public static readonly string[] BodySets = [ContourBook.CanonicalSet, "refined-bodies-nude:body-bones"];

    private static readonly Vector3 Breast = new(0.75f, 0.70f, 0.75f), Glute = new(0.85f, 0.70f, 0.85f), Thigh = new(0.94f, 0.86f, 1f);
    private static readonly Vector3 BreastBack = ContourBook.OffsetFromGltfWorld(0f, 0f, -0.018f), GluteIn = ContourBook.OffsetFromGltfWorld(0f, 0f, 0.012f);
    // as far in as the hip width goes at -100, and further than the curve does
    private static Vector3 ThighIn(bool left) => ContourBook.ThighOffset(-0.011f, 0f, 0.007f, left);

    public static readonly IReadOnlyList<TuckedBone> Bones =
    [
        new("breast_L", Tuck.Chest, new(-0.065814f, 0.066f, 0.117470f), new(0.370363f, 0.609641f, 0.358242f, 0.602355f), Breast, BreastBack),
        new("breast_R", Tuck.Chest, new(-0.065814f, -0.066f, 0.117470f), new(0.609641f, 0.370363f, 0.602355f, 0.358242f), Breast, BreastBack),
        new("glute_L", Tuck.Hips, new(-0.087984f, 0.08f, -0.060555f), new(-0.474129f, 0.552107f, -0.441790f, 0.524596f), Glute, GluteIn),
        new("glute_R", Tuck.Hips, new(-0.087984f, -0.08f, -0.060555f), new(0.552107f, -0.474129f, 0.524596f, -0.441790f), Glute, GluteIn),
        new("thigh_soft_L", Tuck.Hips, new(0.199060f, 0.018136f, -0.004743f), new(-0.452841f, -0.590499f, 0.458531f, 0.485794f), Thigh, ThighIn(left: true)),
        new("thigh_soft_R", Tuck.Hips, new(0.199060f, -0.018136f, -0.004743f), new(0.590498f, 0.452841f, -0.485794f, -0.458531f), Thigh, ThighIn(left: false)),
        new("penis", Tuck.Hips, new(-0.100984f, 0f, 0.109445f), new(0.049977f, 0.049977f, 0.705338f, 0.705338f), new(0.4f), ContourBook.OffsetFromGltfWorld(0f, 0f, -0.045f)),
        new("scrotum", Tuck.Hips, new(-0.134984f, 0f, 0.079445f), new(0.030091f, 0.030091f, 0.706466f, 0.706466f), new(0.5f), ContourBook.OffsetFromGltfWorld(0f, 0.010f, -0.045f)),
    ];

    /// <summary>A shape as the game's pictures of the player show it under that armor. Never saved and never the draft of an editor: the character keeps its own.</summary>
    /// <param name="sets">The sets that are loaded.</param>
    public static BodyShape Shown(BodyShape own, Tuck tuck, IReadOnlyCollection<string> sets)
    {
        var bones = new Dictionary<string, BoneAdjustment>(own.OwnBones, StringComparer.Ordinal);
        foreach (var set in BodySets.Where(sets.Contains))
            foreach (var bone in Bones.Where(b => tuck.HasFlag(b.Region)))
            {
                var name = $"{set}/{bone.Name}";
                if (bones.ContainsKey(name) || bones.Count < ContourBook.MostBones) bones[name] = bone.Adjustment;
            }
        return own with { OwnBones = bones };
    }
}

// SPDX-License-Identifier: MIT
using System.Numerics;
using Kiln;

namespace RefinedBodies.Figure;

/// <summary>Bones that move together: all of a group stand in one place and get the same numbers, each hangs on another joint of the game (tools/face_sculpt.py, GROUPS). The eyeballs and
/// the lids move with the eyes and have small numbers of their own on top: a lid turns about the game's joint, so what moved it turns with it when it closes.</summary>
internal enum FaceGroup { Eyes, Eyeballs, UpperLids, LowerLids, Brow, NoseBridge, NoseTip, Cheekbones, Cheeks, Ears, Mouth, UpperLip, LowerLip, Jaw, Chin }

/// <summary>One slider of the face.</summary>
/// <param name="Id">Its name in messages and in the chat.</param>
/// <param name="Name">In English, as the chat says it.</param>
/// <param name="Group">The bones its value is read back from, by the number <paramref name="Reads"/>, which no slider after it in the list changes there.</param>
internal sealed record FacePart(string Id, string Name, FaceGroup Group, int Reads)
{
    public bool Is(string name) => name.Equals(Id, StringComparison.OrdinalIgnoreCase) || name.Equals(Name, StringComparison.OrdinalIgnoreCase);
}

/// <summary>A page of the Face tab.</summary>
internal sealed record FacePage(string Id, CharacterEditorCamera Camera, int[] Parts);

/// <summary>What a slider does to a group at -100 and at +100: the way out to her left, up and forward (mm), the turn (degrees; of an eye its tilt, of a lid how far it goes down, of
/// all else the nod), the size sideways, up and forward.
/// At 0 it does nothing, in between it is a straight line; sizes are multiplied, ways and turns added.</summary>
internal sealed record FaceMove(string Slider, FaceGroup Group, float[] Least, float[] Most);

/// <summary>Maps the sliders of the face (-100..100) to the bones of <c>refined-bodies:face-bones</c> and back. That set belongs to this mod's 25 faces alone: no other
/// mod has it, so nothing is mirrored. Every mix can be read back exactly, for each slider has a number of its own (<see cref="FacePart.Reads"/>).</summary>
internal static class FaceBook
{
    public const string Set = "refined-bodies:face-bones";

    // the seven numbers of a group
    internal const int Out = 0, Up = 1, Forward = 2, Turn = 3, Wide = 4, High = 5, Deep = 6;

    /// <summary>In the order of the pages, and in the order in which they are read back.</summary>
    public static readonly IReadOnlyList<FacePart> Parts =
    [
        new("eyeSize", "Eye size", FaceGroup.Eyes, Wide),
        new("eyeHeight", "Eye height", FaceGroup.Eyes, Up),
        new("eyeSpacing", "Eye spacing", FaceGroup.Eyes, Out),
        new("eyeDepth", "Eye depth", FaceGroup.Eyes, Forward),
        new("eyeTilt", "Eye tilt", FaceGroup.Eyes, Turn),
        new("browHeight", "Brow height", FaceGroup.Brow, Up),
        new("browDepth", "Brow depth", FaceGroup.Brow, Forward),
        new("browAngle", "Brow angle", FaceGroup.Brow, Turn),
        new("browSpacing", "Brow spacing", FaceGroup.Brow, Wide),
        new("noseLength", "Nose length", FaceGroup.NoseTip, Up),
        new("noseWidth", "Nose width", FaceGroup.NoseTip, Deep),
        new("bridgeDepth", "Bridge depth", FaceGroup.NoseBridge, Forward),
        new("bridgeWidth", "Bridge width", FaceGroup.NoseBridge, Wide),
        new("noseTipUp", "Nose tip up", FaceGroup.NoseTip, Turn),
        new("noseTipOut", "Nose tip out", FaceGroup.NoseTip, Forward),
        new("nostrilWidth", "Nostril width", FaceGroup.NoseTip, Wide),
        new("cheekboneHeight", "Cheekbone height", FaceGroup.Cheekbones, Up),
        new("cheekboneWidth", "Cheekbone width", FaceGroup.Cheekbones, Wide),
        new("cheekboneDepth", "Cheekbone depth", FaceGroup.Cheekbones, Forward),
        new("cheekFullness", "Cheek fullness", FaceGroup.Cheeks, Wide),
        new("earSize", "Ear size", FaceGroup.Ears, Deep),
        new("earFlare", "Ear angle", FaceGroup.Ears, Wide),
        new("earPoint", "Ear point", FaceGroup.Ears, High),
        new("mouthHeight", "Mouth height", FaceGroup.Mouth, Up),
        new("mouthWidth", "Mouth width", FaceGroup.Mouth, Wide),
        new("mouthDepth", "Mouth depth", FaceGroup.Mouth, Forward),
        new("upperLip", "Upper lip", FaceGroup.UpperLip, Up),
        new("lowerLip", "Lower lip", FaceGroup.LowerLip, Up),
        new("mouthCorners", "Mouth corners", FaceGroup.Cheeks, Up),
        new("jawWidth", "Jaw width", FaceGroup.Jaw, Wide),
        new("jawHeight", "Jaw height", FaceGroup.Jaw, Up),
        new("chinLength", "Chin length", FaceGroup.Chin, Up),
        new("chinWidth", "Chin width", FaceGroup.Chin, Wide),
        new("chinOut", "Chin forward", FaceGroup.Chin, Forward),
    ];

    /// <summary>The pages of the tab. The ears are with the cheeks: what one sees from the side.</summary>
    public static readonly IReadOnlyList<FacePage> Pages =
    [
        Page("eyes", CharacterEditorCamera.Eyes, "eyeSize", "eyeHeight", "eyeSpacing", "eyeDepth", "eyeTilt"),
        Page("brows", CharacterEditorCamera.Eyes, "browHeight", "browDepth", "browAngle", "browSpacing"),
        Page("nose", CharacterEditorCamera.Head, "noseLength", "noseWidth", "bridgeDepth", "bridgeWidth", "noseTipUp", "noseTipOut", "nostrilWidth"),
        Page("cheeks", CharacterEditorCamera.Head, "cheekboneHeight", "cheekboneWidth", "cheekboneDepth", "cheekFullness", "earSize", "earFlare", "earPoint"),
        Page("mouth", CharacterEditorCamera.Head, "mouthHeight", "mouthWidth", "mouthDepth", "upperLip", "lowerLip", "mouthCorners"),
        Page("jaw", CharacterEditorCamera.Head, "jawWidth", "jawHeight", "chinLength", "chinWidth", "chinOut"),
    ];

    // tools/face_sculpt.py and tools/check_face.py read these lines: what they measure is what the sliders do. A group's weight on the skin is less than 1 in some places
    // (FULL there), so these numbers are larger than the way the skin goes. The lips move with the mouth, the eyeballs and lids with the eyes: what stands here for them comes on top.
    internal static readonly IReadOnlyList<FaceMove> Moves =
    [
        new("browHeight", FaceGroup.Brow, [0f, -3.2f, 0f, 0f, 1f, 1f, 1f], [0f, +5.5f, +0.5f, 0f, 1f, 1f, 1f]),
        new("browDepth", FaceGroup.Brow, [0f, 0f, -4.5f, 0f, 1f, 1f, 1f], [0f, 0f, +5f, 0f, 1f, 1f, 1f]),
        new("browAngle", FaceGroup.Brow, [0f, 0f, 0f, -10f, 1f, 1f, 1f], [0f, 0f, 0f, +10f, 1f, 1f, 1f]),
        new("browSpacing", FaceGroup.Brow, [0f, 0f, 0f, 0f, 0.92f, 1f, 1f], [0f, 0f, 0f, 0f, 1.08f, 1f, 1f]),
        new("eyeSize", FaceGroup.Eyes, [0f, 0f, 0f, 0f, 0.88f, 0.88f, 0.88f], [0f, 0f, 0f, 0f, 1.13f, 1.13f, 1.13f]),
        new("eyeHeight", FaceGroup.Eyes, [0f, -2.5f, 0f, 0f, 1f, 1f, 1f], [0f, +2.5f, 0f, 0f, 1f, 1f, 1f]),
        new("eyeSpacing", FaceGroup.Eyes, [-3.2f, 0f, 0f, 0f, 1f, 1f, 1f], [+3.2f, 0f, 0f, 0f, 1f, 1f, 1f]),
        new("eyeDepth", FaceGroup.Eyes, [0f, 0f, -2.5f, 0f, 1f, 1f, 1f], [0f, 0f, +2.5f, 0f, 1f, 1f, 1f]),
        // so that the lids close over the ball wherever the eye is: deep eyes are a little heavier, eyes that come forward a little wider. They turn about the
        // joint they blink with, and the corners of the eye lie beside it
        new("eyeDepth", FaceGroup.UpperLids, [0f, 0f, +0.3f, +4.5f, 1f, 1f, 1f], [0f, 0f, +0.4f, -3.5f, 1f, 1f, 1f]),
        new("eyeDepth", FaceGroup.LowerLids, [0f, 0f, +0.3f, -3.5f, 1f, 1f, 1f], [0f, 0f, +0.4f, +3f, 1f, 1f, 1f]),
        new("eyeHeight", FaceGroup.UpperLids, [0f, 0f, +0.4f, 0f, 1f, 1f, 1f], [0f, 0f, +0.4f, +1f, 1f, 1f, 1f]),
        new("eyeHeight", FaceGroup.LowerLids, [0f, 0f, +0.4f, 0f, 1f, 1f, 1f], [0f, 0f, +0.4f, -0.7f, 1f, 1f, 1f]),
        new("eyeHeight", FaceGroup.Eyeballs, [0f, 0f, -0.5f, 0f, 1f, 1f, 1f], [0f, 0f, -0.5f, 0f, 1f, 1f, 1f]),
        // the brow goes a part of the way with the eye, as the skin between them does
        new("eyeSize", FaceGroup.Brow, [0f, -1f, 0f, 0f, 1f, 1f, 1f], [0f, +1.6f, 0f, 0f, 1f, 1f, 1f]),
        new("eyeHeight", FaceGroup.Brow, [0f, -1.4f, 0f, 0f, 1f, 1f, 1f], [0f, +1.8f, 0f, 0f, 1f, 1f, 1f]),
        new("eyeSpacing", FaceGroup.Brow, [0f, 0f, 0f, 0f, 0.98f, 1f, 1f], [0f, 0f, 0f, 0f, 1.02f, 1f, 1f]),
        new("eyeDepth", FaceGroup.Brow, [0f, 0f, -0.8f, 0f, 1f, 1f, 1f], [0f, 0f, +0.8f, 0f, 1f, 1f, 1f]),
        new("eyeTilt", FaceGroup.Brow, [0f, 0f, 0f, -2.5f, 1f, 1f, 1f], [0f, 0f, 0f, +2.5f, 1f, 1f, 1f]),
        new("eyeDepth", FaceGroup.NoseBridge, [0f, 0f, -0.8f, 0f, 1f, 1f, 1f], [0f, 0f, +2f, 0f, 1f, 1f, 1f]),
        new("eyeTilt", FaceGroup.Eyes, [0f, 0f, 0f, -8f, 1f, 1f, 1f], [0f, 0f, 0f, +8f, 1f, 1f, 1f]),
        new("noseLength", FaceGroup.NoseTip, [0f, +5.5f, 0f, 0f, 1f, 1f, 1f], [0f, -6.5f, 0f, 0f, 1f, 1f, 1f]),
        new("noseWidth", FaceGroup.NoseBridge, [0f, 0f, 0f, 0f, 0.72f, 1f, 1f], [0f, 0f, 0f, 0f, 1.35f, 1f, 1f]),
        new("noseWidth", FaceGroup.NoseTip, [0f, 0f, 0f, 0f, 0.84f, 1f, 1.04f], [0f, 0f, 0f, 0f, 1.20f, 1f, 0.96f]),
        new("bridgeDepth", FaceGroup.NoseBridge, [0f, 0f, -5.5f, 0f, 1f, 1f, 1f], [0f, 0f, +6f, 0f, 1f, 1f, 1f]),
        new("bridgeWidth", FaceGroup.NoseBridge, [0f, 0f, 0f, 0f, 0.65f, 1f, 1f], [0f, 0f, 0f, 0f, 1.5f, 1f, 1f]),
        new("noseTipUp", FaceGroup.NoseTip, [0f, 0f, 0f, +13f, 1f, 1f, 1f], [0f, 0f, 0f, -14f, 1f, 1f, 1f]),
        new("noseTipOut", FaceGroup.NoseTip, [0f, 0f, -6f, 0f, 1f, 1f, 1f], [0f, 0f, +7f, 0f, 1f, 1f, 1f]),
        new("nostrilWidth", FaceGroup.NoseTip, [0f, 0f, 0f, 0f, 0.76f, 1f, 1f], [0f, 0f, 0f, 0f, 1.26f, 1f, 1f]),
        new("cheekboneHeight", FaceGroup.Cheekbones, [0f, -8.5f, 0f, 0f, 1f, 1f, 1f], [0f, +8.5f, 0f, 0f, 1f, 1f, 1f]),
        new("cheekboneWidth", FaceGroup.Cheekbones, [0f, 0f, 0f, 0f, 0.87f, 1f, 1f], [0f, 0f, 0f, 0f, 1.13f, 1f, 1f]),
        new("cheekboneDepth", FaceGroup.Cheekbones, [0f, 0f, -8f, 0f, 1f, 1f, 1f], [0f, 0f, +9f, 0f, 1f, 1f, 1f]),
        new("cheekFullness", FaceGroup.Cheeks, [0f, 0f, -6f, 0f, 0.76f, 1f, 1f], [0f, 0f, +6f, 0f, 1.24f, 1f, 1f]),
        new("earSize", FaceGroup.Ears, [0f, 0f, 0f, 0f, 1f, 0.70f, 0.70f], [0f, 0f, 0f, 0f, 1f, 1.35f, 1.35f]),
        new("earFlare", FaceGroup.Ears, [0f, 0f, 0f, 0f, 0.95f, 1f, 1f], [0f, 0f, 0f, 0f, 1.13f, 1f, 1f]),
        new("earPoint", FaceGroup.Ears, [0f, -4f, 0f, 0f, 1f, 0.85f, 1f], [0f, +11f, -7f, 0f, 1f, 1.5f, 1f]),
        new("mouthHeight", FaceGroup.Mouth, [0f, -4f, 0f, 0f, 1f, 1f, 1f], [0f, +4f, 0f, 0f, 1f, 1f, 1f]),
        new("mouthWidth", FaceGroup.Mouth, [0f, 0f, 0f, 0f, 0.82f, 1f, 1f], [0f, 0f, 0f, 0f, 1.17f, 1f, 1f]),
        new("mouthDepth", FaceGroup.Mouth, [0f, 0f, -4.5f, 0f, 1f, 1f, 1f], [0f, 0f, +5f, 0f, 1f, 1f, 1f]),
        new("upperLip", FaceGroup.UpperLip, [0f, -3.6f, -4f, 0f, 1f, 1f, 1f], [0f, +5f, +5f, 0f, 1f, 1f, 1f]),
        new("lowerLip", FaceGroup.LowerLip, [0f, +4.5f, -6f, 0f, 1f, 1f, 1f], [0f, -7f, +7f, 0f, 1f, 1f, 1f]),
        new("mouthCorners", FaceGroup.Cheeks, [0f, -9f, 0f, 0f, 1f, 1f, 1f], [0f, +9f, 0f, 0f, 1f, 1f, 1f]),
        new("jawWidth", FaceGroup.Jaw, [0f, 0f, 0f, 0f, 0.60f, 1f, 1f], [0f, 0f, 0f, 0f, 1.42f, 1f, 1f]),
        new("jawHeight", FaceGroup.Jaw, [0f, -30f, 0f, 0f, 1f, 1f, 1f], [0f, +30f, 0f, 0f, 1f, 1f, 1f]),
        new("chinLength", FaceGroup.Chin, [0f, +13f, 0f, 0f, 1f, 1f, 1f], [0f, -15f, 0f, 0f, 1f, 1f, 1f]),
        new("chinWidth", FaceGroup.Chin, [0f, 0f, 0f, 0f, 0.45f, 1f, 1f], [0f, 0f, 0f, 0f, 1.7f, 1f, 1f]),
        new("chinOut", FaceGroup.Chin, [0f, 0f, -15f, 0f, 1f, 1f, 1f], [0f, 0f, +16f, 0f, 1f, 1f, 1f]),
    ];

    // the groups that have another one's numbers too
    private static FaceGroup? Under(FaceGroup group) => group switch
    {
        FaceGroup.UpperLip or FaceGroup.LowerLip => FaceGroup.Mouth, FaceGroup.Eyeballs or FaceGroup.UpperLids or FaceGroup.LowerLids => FaceGroup.Eyes, _ => null,
    };

    // of these there is one on each side, a mirror image; all others are one for both
    private static bool Eye(FaceGroup group) => group is FaceGroup.Eyes || Under(group) is FaceGroup.Eyes;

    private static bool Lids(FaceGroup group) => group is FaceGroup.UpperLids or FaceGroup.LowerLids;

    /// <summary>The bones of the set: the name, the joint of the game it hangs on, its group. The values are read from the first of each group.</summary>
    internal static readonly IReadOnlyList<(string Name, string Joint, FaceGroup Group)> Bones =
    [
        ("eye_L", "j17", FaceGroup.Eyes), ("eyeball_L", "j25", FaceGroup.Eyeballs), ("lid_up_L", "j27", FaceGroup.UpperLids), ("lid_lo_L", "j26", FaceGroup.LowerLids),
        ("eye_R", "j17", FaceGroup.Eyes), ("eyeball_R", "j21", FaceGroup.Eyeballs), ("lid_up_R", "j23", FaceGroup.UpperLids), ("lid_lo_R", "j22", FaceGroup.LowerLids),
        ("brow", "j17", FaceGroup.Brow), ("brow_in_L", "j32", FaceGroup.Brow), ("brow_mid_L", "j29", FaceGroup.Brow), ("brow_out_L", "j33", FaceGroup.Brow),
        ("brow_in_R", "j31", FaceGroup.Brow), ("brow_mid_R", "j28", FaceGroup.Brow), ("brow_out_R", "j30", FaceGroup.Brow),
        ("nose_bridge", "j17", FaceGroup.NoseBridge), ("nose_tip", "j17", FaceGroup.NoseTip), ("cheekbones", "j17", FaceGroup.Cheekbones), ("cheeks", "j17", FaceGroup.Cheeks),
        ("ears", "j17", FaceGroup.Ears), ("mouth_up", "j17", FaceGroup.Mouth), ("mouth_lo", "j35", FaceGroup.Mouth), ("lip_up", "j17", FaceGroup.UpperLip), ("lip_lo", "j35", FaceGroup.LowerLip),
        ("jaw", "j17", FaceGroup.Jaw), ("chin", "j35", FaceGroup.Chin),
    ];

    // How the joints are turned at rest in all 25 faces (rows), those of her left side: a joint of the right side is the mirror image with its own Y the other way.
    // tools/test_face.py compares them with the models.
    private static readonly IReadOnlyDictionary<string, float[][]> Rest = new Dictionary<string, float[][]>(StringComparer.Ordinal)
    {
        ["j17"] = [[0f, 1f, 0f], [-1f, 0f, 0f], [0f, 0f, 1f]],
        ["j25"] = [[-0.052336f, 0.998630f, 0f], [0f, 0f, -1f], [-0.998630f, -0.052336f, 0f]],
        ["j26"] = [[-0.123424f, 0.992342f, 0.004933f], [0.342400f, 0.047251f, -0.938365f], [-0.931412f, -0.114128f, -0.345610f]],
        ["j27"] = [[-0.102845f, 0.994682f, -0.005574f], [-0.237421f, -0.029989f, -0.970944f], [-0.965947f, -0.098533f, 0.239243f]],
        ["j29"] = [[-0.573504f, 0.818331f, -0.037775f], [0.003801f, -0.043453f, -0.999048f], [-0.819194f, -0.573102f, 0.021810f]],
        ["j32"] = [[-0.240234f, 0.970149f, -0.033157f], [0.083572f, -0.013360f, -0.996412f], [-0.967111f, -0.242143f, -0.077868f]],
        ["j33"] = [[-0.866025f, 0.469847f, -0.171011f], [0.000001f, -0.342020f, -0.939693f], [-0.500001f, -0.813797f, 0.296198f]],
        ["j35"] = [[0f, 1f, 0f], [0.608761f, 0f, -0.793353f], [-0.793353f, 0f, -0.608761f]],
    };

    private static readonly IReadOnlyDictionary<string, string> LeftOf = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["j21"] = "j25", ["j22"] = "j26", ["j23"] = "j27", ["j28"] = "j29", ["j31"] = "j32", ["j30"] = "j33",
    };

    private static readonly string[] Names = [.. Bones.Select(b => $"{Set}/{b.Name}")];

    private static FacePage Page(string id, CharacterEditorCamera camera, params string[] parts) => new(id, camera, [.. parts.Select(Index)]);

    private static int Index(string id)
    {
        for (var i = 0; i < Parts.Count; i++)
            if (Parts[i].Id == id) return i;
        return -1;
    }

    public static int[] Zero() => new int[Parts.Count];

    /// <summary>A slider by its name in messages, or -1.</summary>
    public static int FindWire(string name) => Index(name);

    /// <summary>A slider by its id or its English name, in any case, or -1.</summary>
    public static int Find(string name)
    {
        for (var i = 0; i < Parts.Count; i++)
            if (Parts[i].Is(name)) return i;
        return -1;
    }

    /// <summary>A way (metres; out to her left, up, forward) as the offset of a bone that hangs on <paramref name="joint"/>: Kiln counts it along the joint's own axes, and its X is glTF's mirrored.</summary>
    internal static Vector3 Offset(string joint, Vector3 way)
    {
        var left = !LeftOf.TryGetValue(joint, out var other);
        var rest = Rest[left ? joint : other!];
        if (!left) way.X = -way.X;
        float Along(int axis) => rest[0][axis] * way.X + rest[1][axis] * way.Y + rest[2][axis] * way.Z;
        return new(-Along(0), left ? Along(1) : -Along(1), Along(2));
    }

    /// <summary>The same back.</summary>
    internal static Vector3 Way(string joint, Vector3 offset)
    {
        var left = !LeftOf.TryGetValue(joint, out var other);
        var rest = Rest[left ? joint : other!];
        Vector3 own = new(-offset.X, left ? offset.Y : -offset.Y, offset.Z);
        float Back(int row) => rest[row][0] * own.X + rest[row][1] * own.Y + rest[row][2] * own.Z;
        return new(left ? Back(0) : -Back(0), Back(1), Back(2));
    }

    private static float At(FaceMove move, int number, float t) => number >= Wide
        ? 1f + ((t < 0f ? move.Least : move.Most)[number] - 1f) * MathF.Abs(t) : (t < 0f ? move.Least : move.Most)[number] * MathF.Abs(t);

    // what the sliders do to the group by themselves, without the group under it
    private static float[] Alone(FaceGroup group, IReadOnlyList<int> values)
    {
        float[] sum = [0f, 0f, 0f, 0f, 1f, 1f, 1f];
        foreach (var move in Moves)
        {
            if (move.Group != group || Math.Clamp(values[Index(move.Slider)], FigureBook.Least, FigureBook.Most) / 100f is not (not 0f and var t)) continue;
            for (var i = 0; i < sum.Length; i++)
                if (i >= Wide) sum[i] *= At(move, i, t);
                else sum[i] += At(move, i, t);
        }
        return sum;
    }

    /// <summary>The adjustment of every bone that these values (one for each of <see cref="Parts"/>) move.</summary>
    public static Dictionary<string, BoneAdjustment> ComputeBones(IReadOnlyList<int> values)
    {
        var result = new Dictionary<string, BoneAdjustment>(StringComparer.Ordinal);
        if (values.Count < Parts.Count || values.All(v => v == 0)) return result;
        var groups = new Dictionary<FaceGroup, float[]>();
        foreach (var (name, joint, group) in Bones)
        {
            if (!groups.TryGetValue(group, out var n))
            {
                n = Alone(group, values);
                if (Under(group) is { } under)
                {
                    var with = Alone(under, values);
                    for (var i = 0; i < n.Length; i++) n[i] = i >= Wide ? n[i] * with[i] : n[i] + with[i];
                }
                groups[group] = n;
            }
            var (eye, side) = (Eye(group), name.EndsWith("_R", StringComparison.Ordinal) ? -1f : 1f);
            var lids = Lids(group) ? Alone(group, values)[Turn] : 0f;
            var way = new Vector3(eye ? side * n[Out] : n[Out], n[Up], n[Forward]) / 1000f;
            var bone = new BoneAdjustment
            {
                Scale = new(n[Wide], n[High], n[Deep]),
                Offset = way == Vector3.Zero ? Vector3.Zero : Offset(joint, way),
                Rotation = eye ? ContourBook.RotationFromGltfDeg(lids) * ContourBook.RotationFromGltfDeg(0f, 0f, side * (n[Turn] - lids)) : ContourBook.RotationFromGltfDeg(n[Turn]),
            };
            if (!bone.IsNormal) result[name] = bone;
        }
        return result;
    }

    /// <summary>The values that a character's saved bones stand for.</summary>
    public static int[] Values(BodyShape shape)
    {
        var values = Zero();
        var own = shape.OwnBones;
        if (!Names.Any(own.ContainsKey)) return values;
        // A bone that isn't saved is as it always was. A lip can be that while its mouth is not: then its own slider has just taken back what the mouth did.
        var groups = new Dictionary<FaceGroup, float[]>();
        foreach (var (name, joint, group) in Bones)
            if (!groups.ContainsKey(group)) groups[group] = Numbers(own.GetValueOrDefault($"{Set}/{name}") ?? new BoneAdjustment(), joint, group);

        for (var i = 0; i < Parts.Count; i++)
        {
            var (part, reads) = (Parts[i], Parts[i].Reads);
            var left = groups[part.Group][reads];
            foreach (var move in Moves)
            {
                if (move.Slider == part.Id || (move.Group != part.Group && move.Group != Under(part.Group)) || values[Index(move.Slider)] is not (not 0 and var known)) continue;
                left = reads >= Wide ? left / At(move, reads, known / 100f) : left - At(move, reads, known / 100f);
            }
            values[i] = Invert(Moves.First(m => m.Slider == part.Id && m.Group == part.Group), reads, left);
        }
        return values;
    }

    private static float[] Numbers(BoneAdjustment bone, string joint, FaceGroup group)
    {
        var way = Way(joint, bone.Offset) * 1000f;
        var turn = Eye(group) ? -ContourBook.PitchXDegFromQuaternion(new(bone.Rotation.Z, 0f, 0f, bone.Rotation.W)) : ContourBook.PitchXDegFromQuaternion(bone.Rotation);
        return [way.X, way.Y, way.Z, turn, bone.Scale.X, bone.Scale.Y, bone.Scale.Z];
    }

    private static int Invert(FaceMove move, int reads, float now)
    {
        var still = reads >= Wide ? 1f : 0f;
        var (d, least, most) = (now - still, move.Least[reads] - still, move.Most[reads] - still);
        var value = d * most > 0f ? d / most * 100f : d / least * -100f;
        return Math.Clamp((int)MathF.Round(value), FigureBook.Least, FigureBook.Most);
    }

    /// <summary>The shape with these values. All other bones stay, but where there are too many, copies of the contours for other mods' sets make room (<see cref="ContourBook.IsMirror"/>).</summary>
    public static BodyShape With(BodyShape shape, IReadOnlyList<int> values)
    {
        var computed = ComputeBones(values);
        var bones = new Dictionary<string, BoneAdjustment>(shape.OwnBones, StringComparer.Ordinal);
        foreach (var name in Names) bones.Remove(name);
        foreach (var copy in bones.Keys.Where(ContourBook.IsMirror).Reverse().Take(Math.Max(0, bones.Count + computed.Count - ContourBook.MostBones)).ToArray()) bones.Remove(copy);
        foreach (var (bone, adjustment) in computed)
            if (bones.Count < ContourBook.MostBones) bones[$"{Set}/{bone}"] = adjustment;
        var next = shape with { OwnBones = bones };
        return next == shape ? shape : next;
    }
}

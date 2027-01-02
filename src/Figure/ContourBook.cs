// SPDX-License-Identifier: MIT
using System.Numerics;
using Kiln;

namespace RefinedBodies.Figure;

/// <summary>One soft-tissue contour slider backed by Kiln 33.46 <see cref="BodyShape.OwnBones"/>.</summary>
/// <param name="Wire">Its name in messages and in a server's answer: what every version since 1.1.0 calls it.</param>
/// <param name="Since111">Not known to 1.1.0 and the first 1.1.1: their servers turn a request with its name away.</param>
internal sealed record ContourPart(string Id, string Name, bool Female, bool Male, string Wire, bool Since111 = false, params string[] Aliases)
{
    public ContourPart(string id, string name, bool female, bool male) : this(id, name, female, male, id) { }

    public bool Is(string name) => name.Equals(Id, StringComparison.OrdinalIgnoreCase) || name.Equals(Name, StringComparison.OrdinalIgnoreCase) ||
        name.Equals(Wire, StringComparison.OrdinalIgnoreCase) || Aliases.Contains(name, StringComparer.OrdinalIgnoreCase);
}

/// <summary>Maps character-creator contour sliders (-100..100) to canonical <c>body-bones</c> <see cref="BoneAdjustment"/>s and back.
/// Stores <c>refined-bodies:body-bones/&lt;bone&gt;</c> as the source of truth in <see cref="BodyShape.OwnBones"/> and mirrors identical
/// adjustments onto the same rig in other loaded mods (such as <c>refined-bodies-nude:body-bones</c>): a set called <c>body-bones</c>, or
/// <c>&lt;anything&gt;-body-bones</c> in a mod with several (<c>refined-bodies-vanity:seductress-body-bones</c>), with all of <see cref="DrivenBones"/>.
/// Another mod's set never counts, not even one with a bone of the same name.</summary>
internal static class ContourBook
{
    public const string CanonicalSet = "refined-bodies:body-bones";

    /// <summary>The most own bones one character can have (Kiln's limit): <see cref="BodyShape.OwnBones"/> refuses more.</summary>
    public const int MostBones = 256;

    private const string SetId = ":body-bones", SetEnd = "-body-bones";

    public const int BreastSize = 0;
    public const int BreastLift = 1;
    public const int BreastSpacing = 2;
    public const int PenisLength = 3;
    public const int PenisGirth = 4;
    public const int PenisAngle = 5;
    public const int Scrotum = 6;
    public const int GluteSize = 7;
    public const int GluteLift = 8;
    public const int GluteSeparation = 9;
    public const int GluteRoundness = 10;
    public const int GluteThighCurve = 11;
    public const int HipWidth = 12;

    public static readonly IReadOnlyList<ContourPart> Parts =
    [
        new("breastSize", "Breast size", true, false),
        new("breastLift", "Breast lift", true, false),
        new("breastSpacing", "Breast spacing", true, false),
        new("penisLength", "Penis length", false, true),
        new("penisGirth", "Penis girth", false, true),
        new("penisAngle", "Penis angle", false, true),
        new("scrotum", "Scrotum", false, true),
        new("gluteSize", "Glute size", true, true, Wire: "glutes"),
        new("gluteLift", "Glute lift", true, true, Wire: "gluteLift", Since111: true),
        new("gluteSeparation", "Glute separation", true, true, Wire: "gluteSeparation", Since111: true),
        new("gluteRoundness", "Glute roundness", true, true, Wire: "gluteRoundness", Since111: true),
        new("gluteThighCurve", "Glute-thigh curve", true, true, Wire: "gluteThighCurve", Since111: true, "gluteThigh", "gluteThighBlend", "thighCurve"),
        new("hipWidth", "Hip width", true, true, Wire: "hipWidth", Since111: true),
    ];

    /// <summary>The six sliders of the glutes and hips, which both bodies have.</summary>
    public static readonly int[] LowerParts = [GluteSize, GluteLift, GluteSeparation, GluteRoundness, GluteThighCurve, HipWidth];
    public static readonly int[] BreastParts = [BreastSize, BreastLift, BreastSpacing];
    public static readonly int[] PenisParts = [PenisLength, PenisGirth, PenisAngle, Scrotum];
    public static readonly int[] FemaleParts = [.. BreastParts, .. LowerParts];
    public static readonly int[] MaleParts = [.. PenisParts, .. LowerParts];

    public static readonly string[] DrivenBones = ["breast_L", "breast_R", "penis", "scrotum", "glute_L", "glute_R", "thigh_soft_L", "thigh_soft_R"];

    public static int[] ForBody(BodyType body) => body == BodyType.Male ? MaleParts : FemaleParts;

    public static int[] Zero() => new int[Parts.Count];

    /// <summary>The contours an older game or server named, with the others (<see cref="ContourPart.Since111"/>) as <paramref name="own"/> has them.</summary>
    public static int[] Filled(IReadOnlyList<int> named, IReadOnlyList<int> own) => [.. Parts.Select((p, i) => p.Since111 ? own[i] : named[i])];

    /// <summary>A slider by its name in messages, or -1.</summary>
    public static int FindWire(string name)
    {
        for (var i = 0; i < Parts.Count; i++)
            if (Parts[i].Wire == name) return i;
        return -1;
    }

    /// <summary>Finds a contour slider by id, English display name or another name it goes by (case-insensitive), or -1.</summary>
    public static int Find(string name)
    {
        for (var i = 0; i < Parts.Count; i++)
            if (Parts[i].Is(name))
                return i;
        return -1;
    }

    // Six of the contour bones hang on j15_Chest (breast_L/R) or j1_Pelvis (penis, scrotum, glute_L/R).
    // Both player joints share the same glTF bind rotation R_parent = [[0,1,0],[-1,0,0],[0,0,1]], and Kiln's
    // game space mirrors glTF's X axis (S = diag(-1,1,1)). Conjugating gives:
    //   Offset_kiln = S * (R_parent^T * [dxLeft, dyUp, dzFwd]) = (+dyUp, +dxLeft, +dzFwd).
    internal static Vector3 OffsetFromGltfWorld(float dxLeft, float dyUp, float dzFwd) => new(dyUp, dxLeft, dzFwd);

    internal static (float DxLeft, float DyUp, float DzFwd) OffsetToGltfWorld(Vector3 offset) => (offset.Y, offset.X, offset.Z);

    // thigh_soft_L hangs on j2, whose bind rotation in the models is this (rows; j6 of thigh_soft_R is its mirror image in X with its own Y the other way, so one table does for both; tools/check_tuck.py compares them).
    // As above: Offset_kiln = S * (R_parent^T * d). tools/check_tuck.py compares it with the models.
    private static readonly float[][] ThighRest =
    [
        [-0.121376f, -0.992334f, 0.023255f],
        [0.992573f, -0.121145f, 0.011087f],
        [-0.008185f, 0.024428f, 0.999668f],
    ];

    /// <summary>A way in the world, as the offset of thigh_soft_L or thigh_soft_R: <paramref name="dxOut"/> away from the middle, metres.</summary>
    internal static Vector3 ThighOffset(float dxOut, float dyUp, float dzFwd, bool left)
    {
        float Along(int axis) => ThighRest[0][axis] * dxOut + ThighRest[1][axis] * dyUp + ThighRest[2][axis] * dzFwd;
        return left ? new(-Along(0), Along(1), Along(2)) : new(-Along(0), -Along(1), Along(2));
    }

    // Kiln BoneAdjustment.Euler(rx, ry, rz) keeps glTF X rotation sign and mirrors Y and Z.
    internal static Quaternion RotationFromGltfDeg(float rx, float ry = 0f, float rz = 0f) =>
        rx == 0f && ry == 0f && rz == 0f ? Quaternion.Identity : BoneAdjustment.Euler(rx, -ry, -rz).Rotation;

    internal static float PitchXDegFromQuaternion(Quaternion q)
    {
        var angle = 2f * MathF.Atan2(q.X, q.W) * (180f / MathF.PI);
        if (angle > 180f) angle -= 360f;
        if (angle < -180f) angle += 360f;
        return angle;
    }

    /// <summary>Computes the canonical per-bone adjustments for the given contour slider values (one for each of <see cref="Parts"/>) (-100..100).</summary>
    public static Dictionary<string, BoneAdjustment> ComputeBones(IReadOnlyList<int> values)
    {
        var result = new Dictionary<string, BoneAdjustment>(StringComparer.Ordinal);
        if (values.Count < Parts.Count) return result;

        // 1. Female breasts (V6.4 clinical progression: Small A/B -> Default C -> Large DD -> Extra Full F)
        int bSize = Math.Clamp(values[BreastSize], FigureBook.Least, FigureBook.Most);
        int bLift = Math.Clamp(values[BreastLift], FigureBook.Least, FigureBook.Most);
        int bSpace = Math.Clamp(values[BreastSpacing], FigureBook.Least, FigureBook.Most);
        if (bSize != 0 || bLift != 0 || bSpace != 0)
        {
            var (sxBase, syBase, szBase, dxBase, dyBase, rxBase) = BreastSizeCurve(bSize);
            float lift = bLift / 100f;
            float space = bSpace / 100f;
            float sx = sxBase * (space >= 0f ? 1f + space * 0.06f : 1f + space * 0.04f);
            float dy = dyBase + lift * 0.010f;
            float rx = rxBase + lift * 7f;
            float dxL = dxBase + space * 0.008f;
            float dxR = -dxL;
            var rot = RotationFromGltfDeg(rx);
            result["breast_L"] = new BoneAdjustment { Scale = new(sx, syBase, szBase), Offset = OffsetFromGltfWorld(dxL, dy, 0f), Rotation = rot };
            result["breast_R"] = new BoneAdjustment { Scale = new(sx, syBase, szBase), Offset = OffsetFromGltfWorld(dxR, dy, 0f), Rotation = rot };
        }

        // 2. Male penis (length, girth, angle)
        int pLen = Math.Clamp(values[PenisLength], FigureBook.Least, FigureBook.Most);
        int pGirth = Math.Clamp(values[PenisGirth], FigureBook.Least, FigureBook.Most);
        int pAngle = Math.Clamp(values[PenisAngle], FigureBook.Least, FigureBook.Most);
        if (pLen != 0 || pGirth != 0 || pAngle != 0)
        {
            var (sxL, syL) = PenisLengthFactors(pLen);
            var (sxG, syG) = PenisGirthFactors(pGirth);
            float sx = sxL * sxG;
            float sy = syL * syG;
            float ang = pAngle / 100f;
            float rx = ang >= 0f ? ang * 24f : ang * 12f;
            float dz = ang >= 0f ? ang * 0.004f : ang * 0.002f;
            result["penis"] = new BoneAdjustment
            {
                Scale = new(sx, sy, sx),
                Offset = OffsetFromGltfWorld(0f, 0f, dz),
                Rotation = RotationFromGltfDeg(rx),
            };
        }

        // 3. Male scrotum (size & hang)
        int scr = Math.Clamp(values[Scrotum], FigureBook.Least, FigureBook.Most);
        if (scr != 0)
        {
            float t = scr / 100f;
            float sx = t >= 0f ? Lerp(1f, 1.22f, t) : Lerp(0.82f, 1f, t + 1f);
            float sy = t >= 0f ? Lerp(1f, 1.35f, t) : Lerp(0.76f, 1f, t + 1f);
            float dy = t >= 0f ? Lerp(0f, -0.008f, t) : Lerp(+0.004f, 0f, t + 1f);
            result["scrotum"] = new BoneAdjustment
            {
                Scale = new(sx, sy, sx),
                Offset = OffsetFromGltfWorld(0f, dy, 0f),
            };
        }

        // 4. Glutes and hips (both sexes)
        if (LowerParts.Any(i => values[i] != 0))
        {
            var (scale, dxOut, dyUp, dzFwd) = GluteCurve(Math.Clamp(values[GluteSize], FigureBook.Least, FigureBook.Most));
            var soft = SoftAt(values);
            scale = new(scale.X * soft.GluteScaleX, scale.Y, scale.Z * soft.GluteScaleZ);
            dxOut += soft.GluteOut;
            dyUp += soft.GluteUp;
            result["glute_L"] = new BoneAdjustment { Scale = scale, Offset = OffsetFromGltfWorld(dxOut, dyUp, dzFwd), Rotation = RotationFromGltfDeg(soft.GlutePitch, 0f, soft.GluteYaw) };
            result["glute_R"] = new BoneAdjustment { Scale = scale, Offset = OffsetFromGltfWorld(-dxOut, dyUp, dzFwd), Rotation = RotationFromGltfDeg(soft.GlutePitch, 0f, -soft.GluteYaw) };
            foreach (var (bone, left) in (ReadOnlySpan<(string, bool)>)[("thigh_soft_L", true), ("thigh_soft_R", false)])
                result[bone] = new BoneAdjustment
                {
                    Scale = new(soft.ThighScaleX, soft.ThighScaleY, 1f),
                    Offset = ThighOffset(soft.ThighOut, soft.ThighUp, soft.ThighForward, left),
                    Rotation = RotationFromGltfDeg(soft.ThighPitch),
                };
        }

        return result;
    }

    /// <summary>Decodes the contour slider values back from <see cref="BodyShape.OwnBones"/> (exact round-trip).</summary>
    public static int[] Values(BodyShape shape)
    {
        var values = Zero();
        var own = shape.OwnBones;
        if (own.Count == 0) return values;

        // Breast: invert size from Scale.Y, lift from dy, spacing from dx
        if (TryGetBone(own, "breast_L", out var bL))
        {
            int size = InvertBreastSize(bL.Scale.Y);
            var (_, _, _, dxBase, dyBase, _) = BreastSizeCurve(size);
            var (dxL, dy, _) = OffsetToGltfWorld(bL.Offset);
            values[BreastSize] = size;
            values[BreastLift] = ClampInt((dy - dyBase) / 0.010f * 100f);
            values[BreastSpacing] = ClampInt((dxL - dxBase) / 0.008f * 100f);
        }

        // Penis: invert (length, girth) from (Scale.Y, Scale.X), angle from Rotation X
        if (TryGetBone(own, "penis", out var pen))
        {
            var (len, girth) = InvertPenisScale(pen.Scale.X, pen.Scale.Y);
            values[PenisLength] = len;
            values[PenisGirth] = girth;
            float rx = PitchXDegFromQuaternion(pen.Rotation);
            values[PenisAngle] = ClampInt(rx >= 0f ? rx / 24f * 100f : rx / 12f * 100f);
        }

        // Scrotum: invert from Scale.Y
        if (TryGetBone(own, "scrotum", out var scr))
        {
            float sy = scr.Scale.Y;
            values[Scrotum] = ClampInt(sy >= 1f ? (sy - 1f) / 0.35f * 100f : (sy - 1f) / 0.24f * 100f);
        }

        // Hips and curve: only they change the size of the thigh's bone, each on an axis of its own
        var hasThigh = TryGetBone(own, "thigh_soft_L", out var th);
        if (hasThigh)
        {
            values[HipWidth] = InvertSoft(HipRow, ThighScaleX, th.Scale.X, 1f);
            values[GluteThighCurve] = InvertSoft(CurveRow, ThighScaleY, th.Scale.Y, 1f);
        }

        // Glutes: the size alone owns Scale.Y. The others are what is left once it is taken away: roundness Scale.Z, lift the way up (without the curve's part),
        // separation the way out (without the hips'). 1.1.0 never moved the thigh's bone, so a glute beside one that is moved is never of 1.1.0
        if (TryGetBone(own, "glute_L", out var gl))
        {
            int size = values[GluteSize] = InvertGlutes(gl.Scale.Y);
            if (hasThigh || !IsGluteOf110(gl))
            {
                var (scale, dxBase, dyBase, _) = GluteCurve(size);
                var (dxOut, dyUp, _) = OffsetToGltfWorld(gl.Offset);
                var curveUp = SoftPart(CurveRow, GluteUp, values[GluteThighCurve], 0f);
                var hipOut = SoftPart(HipRow, GluteOut, values[HipWidth], 0f);
                values[GluteRoundness] = InvertSoft(RoundRow, GluteScaleZ, gl.Scale.Z / scale.Z, 1f);
                values[GluteLift] = InvertSoft(LiftRow, GluteUp, dyUp - dyBase - curveUp, 0f);
                values[GluteSeparation] = InvertSoft(SeparationRow, GluteOut, dxOut - dxBase - hipOut, 0f);
            }
        }

        return values;
    }

    /// <summary>Returns <paramref name="shape"/> with the contour slider values written into <see cref="BodyShape.OwnBones"/>
    /// under <see cref="CanonicalSet"/> and mirrored into the same rig of other mods, loaded or saved earlier. Other mods' own bones stay as they are,
    /// and keep their room: where a character has too many bones, mirrored copies are left out first.</summary>
    public static BodyShape With(BodyShape shape, IReadOnlyList<int> values, Func<string, IEnumerable<string>>? targetSets = null)
    {
        var computed = ComputeBones(values);
        var bones = new Dictionary<string, BoneAdjustment>(shape.OwnBones, StringComparer.Ordinal);
        foreach (var name in shape.OwnBones.Keys)
            if (IsOurs(name)) bones.Remove(name);

        foreach (var (bone, adj) in computed)
            if (!adj.IsNormal && bones.Count < MostBones) bones[$"{CanonicalSet}/{bone}"] = adj;
        foreach (var (bone, adj) in computed)
        {
            if (adj.IsNormal) continue;
            var saved = shape.OwnBones.Keys.Where(k => IsOurs(k) && k.EndsWith("/" + bone, StringComparison.Ordinal)).Select(k => k[..^(bone.Length + 1)]);
            foreach (var set in (targetSets ?? LoadedSetsFor)(bone).Where(IsRig).Concat(saved))
                if (bones.Count < MostBones) bones[$"{set}/{bone}"] = adj;
        }

        var next = shape with { OwnBones = bones };
        return next == shape ? shape : next;
    }

    /// <summary>Mirrors any saved <c>refined-bodies:body-bones/*</c> entries onto the same rig of every loaded mod
    /// (for example when a player installs <c>refined-bodies-nude</c> or an armor mod after saving their character), as far as there is room.</summary>
    public static CharacterLook SyncMirrors(CharacterLook look, Func<string, IEnumerable<string>>? targetSets = null)
    {
        var own = look.Shape.OwnBones;
        if (own.Count == 0) return look;

        var resolver = targetSets ?? LoadedSetsFor;
        Dictionary<string, BoneAdjustment>? updated = null;
        foreach (var bone in DrivenBones)
        {
            if (!own.TryGetValue($"{CanonicalSet}/{bone}", out var adj)) continue;
            foreach (var set in resolver(bone).Where(IsRig))
            {
                var mirrorKey = $"{set}/{bone}";
                if (own.TryGetValue(mirrorKey, out var cur) ? cur == adj : (updated ?? own).Count >= MostBones) continue;
                updated ??= new Dictionary<string, BoneAdjustment>(own, StringComparer.Ordinal);
                updated[mirrorKey] = adj;
            }
        }
        return updated is null ? look : look with { Shape = look.Shape with { OwnBones = updated } };
    }

    /// <summary>The loaded bone sets that are this rig and let <paramref name="bone"/> be adjusted.</summary>
    public static IEnumerable<string> LoadedSetsFor(string bone)
    {
        try
        {
            return [.. from set in CharacterBones.Sets where IsRig(set.Name, set.AdjustableBones) && set.AdjustableBones.Contains(bone) select set.Name];
        }
        catch (KilnUnavailableException)
        {
            return [];
        }
    }

    /// <summary>Whether a loaded set is this rig: by its name, and by the bones it lets be adjusted.</summary>
    internal static bool IsRig(string set, IReadOnlyCollection<string> adjustable) => IsRig(set) && DrivenBones.All(adjustable.Contains);

    /// <summary>"mod:body-bones", or "mod:slug-body-bones" in a mod with several rigs.</summary>
    internal static bool IsRig(string set) => set.IndexOf(':') is > 0 and var at &&
        (set.AsSpan(at).Equals(SetId, StringComparison.Ordinal) || (set.EndsWith(SetEnd, StringComparison.Ordinal) && set.Length - SetEnd.Length > at + 1));

    // "refined-bodies-nude:body-bones/breast_L": one of the bones the sliders drive, in this rig of any mod
    private static bool IsOurs(string name) => name.LastIndexOf('/') is > 0 and var at && IsRig(name[..at]) && DrivenBones.Contains(name[(at + 1)..]);

    /// <summary>A copy of a contour for the same rig of another mod: it can be made again any time (<see cref="SyncMirrors"/>).</summary>
    internal static bool IsMirror(string name) => IsOurs(name) && !name.StartsWith(CanonicalSet + "/", StringComparison.Ordinal);

    private static bool TryGetBone(IReadOnlyDictionary<string, BoneAdjustment> own, string bone, out BoneAdjustment adj)
    {
        if (own.TryGetValue($"{CanonicalSet}/{bone}", out adj!)) return true;
        foreach (var (k, v) in own)
            if (IsOurs(k) && k.EndsWith("/" + bone, StringComparison.Ordinal))
            {
                adj = v;
                return true;
            }
        adj = default!;
        return false;
    }

    private static (float Sx, float Sy, float Sz, float DxL, float Dy, float Rx) BreastSizeCurve(int size)
    {
        if (size <= 0)
        {
            float t = (size + 100) / 100f;
            return (Lerp(0.89f, 1.00f, t), Lerp(0.70f, 1.00f, t), Lerp(0.89f, 1.00f, t), 0f, Lerp(+0.002f, 0f, t), Lerp(+2f, 0f, t));
        }
        if (size <= 50)
        {
            float t = size / 50f;
            return (Lerp(1.00f, 1.20f, t), Lerp(1.00f, 1.22f, t), Lerp(1.00f, 1.24f, t), 0f, Lerp(0f, -0.007f, t), Lerp(0f, -5f, t));
        }
        else
        {
            float t = (size - 50) / 50f;
            return (Lerp(1.20f, 1.30f, t), Lerp(1.22f, 1.34f, t), Lerp(1.24f, 1.36f, t), Lerp(0f, -0.004f, t), Lerp(-0.007f, -0.013f, t), Lerp(-5f, -8f, t));
        }
    }

    private static int InvertBreastSize(float sy)
    {
        if (sy <= 1.00f) return ClampInt((sy - 1.00f) / 0.30f * 100f);
        if (sy <= 1.22f) return ClampInt((sy - 1.00f) / 0.22f * 50f);
        return ClampInt(50f + (sy - 1.22f) / 0.12f * 50f);
    }

    // -100, 0, 50, 100: size sideways, backward and up, then the way out to the side, up and forward (metres). In between a straight line.
    // tools/check_glutes.py reads this table and measures what it does to the bodies.
    private static readonly float[][] GluteKeys =
    [
        [0.90f, 0.82f, 0.91f, 0f, -0.002f, +0.014f],
        [1.00f, 1.00f, 1.00f, 0f, 0f, 0f],
        [1.07f, 1.12f, 1.10f, 0.0015f, +0.002f, -0.016f],
        [1.14f, 1.23f, 1.19f, 0.003f, +0.004f, -0.032f],
    ];

    private static (Vector3 Scale, float DxLeft, float DyUp, float DzFwd) GluteCurve(int value)
    {
        var (from, to, t) = value <= 0 ? (GluteKeys[0], GluteKeys[1], (value + 100) / 100f) : value <= 50 ? (GluteKeys[1], GluteKeys[2], value / 50f) : (GluteKeys[2], GluteKeys[3], (value - 50) / 50f);
        float At(int i) => Lerp(from[i], to[i], t);
        return (new(At(0), At(1), At(2)), At(3), At(4), At(5));
    }

    private static int InvertGlutes(float sy)
    {
        float least = GluteKeys[0][1], half = GluteKeys[2][1], most = GluteKeys[3][1];
        if (sy <= 1f) return ClampInt((sy - 1f) / (1f - least) * 100f);
        return ClampInt(sy <= half ? (sy - 1f) / (half - 1f) * 50f : 50f + (sy - half) / (most - half) * 50f);
    }

    // The glutes of a character that 1.1.0 saved: its one slider had other numbers, which would read as a lift and a roundness nobody chose.
    private static bool IsGluteOf110(BoneAdjustment a)
    {
        var up = a.Scale.Y >= 1f;
        float t = up ? (a.Scale.Y - 1f) / 0.28f : (1f - a.Scale.Y) / 0.18f;
        if (t < 0.005f || !a.Rotation.IsIdentity) return false;
        var (scale, offset) = up
            ? (new Vector3(1f + 0.10f * t, a.Scale.Y, 1f + 0.12f * t), OffsetFromGltfWorld(0f, 0.010f * t, -0.005f * t))
            : (new Vector3(1f - 0.06f * t, a.Scale.Y, 1f - 0.08f * t), OffsetFromGltfWorld(0f, -0.006f * t, 0.002f * t));
        return Vector3.Distance(a.Scale, scale) < 2e-4f && Vector3.Distance(a.Offset, offset) < 2e-5f;
    }

    // What the other five do at -100 and at +100. At 0 they do nothing, in between it is a straight line; sizes are multiplied, ways (metres) and turns (degrees) added.
    //   glute_L: size sideways, size up, way out, way up, turn up, turn in | thigh_soft_L: size sideways, size backward, way out, way up, way forward, turn up
    // The size of the glutes alone has Scale.Y of the glute's bone, roundness Scale.Z, hip width Scale.X of the thigh's and the curve its Scale.Y. Lift has the glute's
    // way up and separation its way out once what the curve and the hip width add to them is taken away: so every mix can be read back (Values).
    // tools/check_glutes.py reads this table and measures what every mix does to the bodies.
    private const int LiftRow = 0, SeparationRow = 2, RoundRow = 4, CurveRow = 6, HipRow = 8;
    private const int GluteScaleX = 0, GluteScaleZ = 1, GluteOut = 2, GluteUp = 3, GlutePitch = 4, GluteYaw = 5, ThighScaleX = 6, ThighScaleY = 7, ThighOut = 8, ThighUp = 9, ThighForward = 10, ThighPitch = 11;

    private static readonly float[][] SoftKeys =
    [
        [1.00f, 1.00f, 0f, -0.010f, -5f, 0f, 1.00f, 1.00f, 0f, 0f, 0f, 0f],
        [1.00f, 1.00f, 0f, +0.012f, +6f, 0f, 1.00f, 1.00f, 0f, 0f, 0f, 0f],
        [1.00f, 1.00f, -0.008f, 0f, 0f, +3f, 1.00f, 1.00f, 0f, 0f, 0f, 0f],
        [1.00f, 1.00f, +0.010f, 0f, 0f, -4f, 1.00f, 1.00f, 0f, 0f, 0f, 0f],
        [0.93f, 0.86f, 0f, 0f, 0f, 0f, 1.00f, 1.00f, 0f, 0f, 0f, 0f],
        [1.10f, 1.18f, 0f, 0f, 0f, 0f, 1.00f, 1.00f, 0f, 0f, 0f, 0f],
        [1.00f, 1.00f, 0f, +0.003f, -2.5f, 0f, 1.00f, 0.91f, 0f, -0.003f, +0.004f, +3.0f],
        [1.00f, 1.00f, 0f, -0.004f, +4.0f, 0f, 1.00f, 1.12f, 0f, +0.005f, -0.006f, -4.5f],
        [0.94f, 1.00f, -0.004f, 0f, 0f, 0f, 0.94f, 1.00f, -0.011f, 0f, 0f, 0f],
        [1.08f, 1.00f, +0.007f, 0f, 0f, 0f, 1.08f, 1.00f, +0.015f, 0f, 0f, 0f],
    ];

    private readonly record struct Soft(float GluteScaleX, float GluteScaleZ, float GluteOut, float GluteUp, float GlutePitch, float GluteYaw,
        float ThighScaleX, float ThighScaleY, float ThighOut, float ThighUp, float ThighForward, float ThighPitch);

    private static Soft SoftAt(IReadOnlyList<int> values)
    {
        Span<float> at = [1f, 1f, 0f, 0f, 0f, 0f, 1f, 1f, 0f, 0f, 0f, 0f];
        foreach (var (slider, row) in (ReadOnlySpan<(int, int)>)[(GluteLift, LiftRow), (GluteSeparation, SeparationRow), (GluteRoundness, RoundRow), (GluteThighCurve, CurveRow), (HipWidth, HipRow)])
        {
            if (values[slider] == 0) continue;
            for (var i = 0; i < at.Length; i++)
                if (i is GluteScaleX or GluteScaleZ or ThighScaleX or ThighScaleY) at[i] *= SoftPart(row, i, values[slider], 1f);
                else at[i] += SoftPart(row, i, values[slider], 0f);
        }
        return new(at[0], at[1], at[2], at[3], at[4], at[5], at[6], at[7], at[8], at[9], at[10], at[11]);
    }

    /// <summary>What one slider alone makes of a number that is <paramref name="still"/> without it.</summary>
    private static float SoftPart(int row, int column, int value, float still)
    {
        var t = Math.Clamp(value, FigureBook.Least, FigureBook.Most) / 100f;
        return still + (SoftKeys[t < 0f ? row : row + 1][column] - still) * MathF.Abs(t);
    }

    /// <summary>The value of a slider from a number that only it changes, or from which the others' parts are taken away.</summary>
    private static int InvertSoft(int row, int column, float now, float still)
    {
        float d = now - still;
        return ClampInt(d >= 0f ? d / (SoftKeys[row + 1][column] - still) * 100f : d / (SoftKeys[row][column] - still) * -100f);
    }

    private static (float Sx, float Sy) PenisLengthFactors(int len)
    {
        float t = len / 100f;
        return t >= 0f
            ? (Lerp(1f, 1.02f, t), Lerp(1f, 1.50f, t))
            : (Lerp(0.95f, 1f, t + 1f), Lerp(0.68f, 1f, t + 1f));
    }

    private static (float Sx, float Sy) PenisGirthFactors(int girth)
    {
        float t = girth / 100f;
        return t >= 0f
            ? (Lerp(1f, 1.32f, t), Lerp(1f, 1.05f, t))
            : (Lerp(0.78f, 1f, t + 1f), Lerp(0.97f, 1f, t + 1f));
    }

    private static (int Len, int Girth) InvertPenisScale(float sxTarget, float syTarget)
    {
        float len = 0f, girth = 0f;
        for (var i = 0; i < 8; i++)
        {
            float sxL = len >= 0f ? Lerp(1f, 1.02f, len) : Lerp(0.95f, 1f, len + 1f);
            float sxG = sxTarget / sxL;
            girth = Math.Clamp(sxG >= 1f ? (sxG - 1f) / 0.32f : (sxG - 1f) / 0.22f, -1f, 1f);

            float syG = girth >= 0f ? Lerp(1f, 1.05f, girth) : Lerp(0.97f, 1f, girth + 1f);
            float syL = syTarget / syG;
            len = Math.Clamp(syL >= 1f ? (syL - 1f) / 0.50f : (syL - 1f) / 0.32f, -1f, 1f);
        }
        return (ClampInt(len * 100f), ClampInt(girth * 100f));
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
    private static int ClampInt(float v) => Math.Clamp((int)MathF.Round(v), FigureBook.Least, FigureBook.Most);
}

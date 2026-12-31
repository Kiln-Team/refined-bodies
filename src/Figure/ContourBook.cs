// SPDX-License-Identifier: MIT
using System.Numerics;
using Kiln;

namespace RefinedBodies.Figure;

/// <summary>One soft-tissue contour slider backed by Kiln 33.46 <see cref="BodyShape.OwnBones"/>.</summary>
internal sealed record ContourPart(string Id, string Name, bool Female, bool Male);

/// <summary>Maps character-creator contour sliders (-100..100) to canonical <c>body-bones</c> <see cref="BoneAdjustment"/>s and back.
/// Stores <c>refined-bodies:body-bones/&lt;bone&gt;</c> as the source of truth in <see cref="BodyShape.OwnBones"/> and mirrors identical
/// adjustments onto the same rig in other loaded mods (such as <c>refined-bodies-nude:body-bones</c>): a set called <c>body-bones</c> with all of
/// <see cref="DrivenBones"/>. Another mod's set never counts, not even one with a bone of the same name.</summary>
internal static class ContourBook
{
    public const string CanonicalSet = "refined-bodies:body-bones";
    public const string PageId = "contours";

    /// <summary>The most own bones one character can have (Kiln's limit): <see cref="BodyShape.OwnBones"/> refuses more.</summary>
    public const int MostBones = 256;

    private const string SetId = ":body-bones";

    public const int BreastSize = 0;
    public const int BreastLift = 1;
    public const int BreastSpacing = 2;
    public const int PenisLength = 3;
    public const int PenisGirth = 4;
    public const int PenisAngle = 5;
    public const int Scrotum = 6;
    public const int Glutes = 7;

    public static readonly IReadOnlyList<ContourPart> Parts =
    [
        new("breastSize", "Breast size", Female: true, Male: false),
        new("breastLift", "Breast lift", Female: true, Male: false),
        new("breastSpacing", "Breast spacing", Female: true, Male: false),
        new("penisLength", "Penis length", Female: false, Male: true),
        new("penisGirth", "Penis girth", Female: false, Male: true),
        new("penisAngle", "Penis angle", Female: false, Male: true),
        new("scrotum", "Scrotum", Female: false, Male: true),
        new("glutes", "Glutes", Female: true, Male: true),
    ];

    public static readonly int[] FemaleParts = [BreastSize, BreastLift, BreastSpacing, Glutes];
    public static readonly int[] MaleParts = [PenisLength, PenisGirth, PenisAngle, Scrotum, Glutes];

    public static readonly string[] DrivenBones = ["breast_L", "breast_R", "penis", "scrotum", "glute_L", "glute_R"];

    public static int[] ForBody(BodyType body) => body == BodyType.Male ? MaleParts : FemaleParts;

    public static int[] Zero() => new int[Parts.Count];

    /// <summary>Finds a contour slider by id or English display name (case-insensitive), or -1.</summary>
    public static int Find(string name)
    {
        for (var i = 0; i < Parts.Count; i++)
            if (name.Equals(Parts[i].Id, StringComparison.OrdinalIgnoreCase) ||
                name.Equals(Parts[i].Name, StringComparison.OrdinalIgnoreCase))
                return i;
        return -1;
    }

    // All six contour bones hang on j15_Chest (breast_L/R) or j1_Pelvis (penis, scrotum, glute_L/R).
    // Both player joints share the same glTF bind rotation R_parent = [[0,1,0],[-1,0,0],[0,0,1]], and Kiln's
    // game space mirrors glTF's X axis (S = diag(-1,1,1)). Conjugating gives:
    //   Offset_kiln = S * (R_parent^T * [dxLeft, dyUp, dzFwd]) = (+dyUp, +dxLeft, +dzFwd).
    internal static Vector3 OffsetFromGltfWorld(float dxLeft, float dyUp, float dzFwd) => new(dyUp, dxLeft, dzFwd);

    internal static (float DxLeft, float DyUp, float DzFwd) OffsetToGltfWorld(Vector3 offset) => (offset.Y, offset.X, offset.Z);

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

    /// <summary>Computes the canonical per-bone adjustments for the given 8 contour slider values (-100..100).</summary>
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

        // 4. Glutes (both sexes)
        int gl = Math.Clamp(values[Glutes], FigureBook.Least, FigureBook.Most);
        if (gl != 0)
        {
            float t = gl / 100f;
            float sx = t >= 0f ? Lerp(1f, 1.10f, t) : Lerp(0.94f, 1f, t + 1f);
            float sy = t >= 0f ? Lerp(1f, 1.28f, t) : Lerp(0.82f, 1f, t + 1f);
            float sz = t >= 0f ? Lerp(1f, 1.12f, t) : Lerp(0.92f, 1f, t + 1f);
            float dy = t >= 0f ? Lerp(0f, +0.010f, t) : Lerp(-0.006f, 0f, t + 1f);
            float dz = t >= 0f ? Lerp(0f, -0.005f, t) : Lerp(+0.002f, 0f, t + 1f);
            var adj = new BoneAdjustment { Scale = new(sx, sy, sz), Offset = OffsetFromGltfWorld(0f, dy, dz) };
            result["glute_L"] = adj;
            result["glute_R"] = adj;
        }

        return result;
    }

    /// <summary>Decodes the 8 contour slider values back from <see cref="BodyShape.OwnBones"/> (exact round-trip).</summary>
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

        // Glutes: invert from Scale.Y
        if (TryGetBone(own, "glute_L", out var gl))
        {
            float sy = gl.Scale.Y;
            values[Glutes] = ClampInt(sy >= 1f ? (sy - 1f) / 0.28f * 100f : (sy - 1f) / 0.18f * 100f);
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

    private static bool IsRig(string set) => set.EndsWith(SetId, StringComparison.Ordinal);

    // "refined-bodies-nude:body-bones/breast_L": one of the bones the sliders drive, in this rig of any mod
    private static bool IsOurs(string name) => name.LastIndexOf('/') is > 0 and var at && IsRig(name[..at]) && DrivenBones.Contains(name[(at + 1)..]);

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

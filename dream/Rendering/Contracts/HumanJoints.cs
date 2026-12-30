using System.Collections.Immutable;
using OpenTK.Mathematics;

namespace Dream.Rendering.Contracts;

public readonly record struct HumanHalfJoint(int Joint, int Follows);

public readonly record struct HumanSocket(string Name, int Joint, Matrix4 Local);

public readonly record struct HumanClothChain(string Name, ImmutableArray<int> Joints, Vector3 Tip, float Radius, float SwingDegrees);

public readonly record struct HumanCollider(int Joint, Vector3 A, Vector3 B, float Radius);

[Flags]
public enum BodyRegions : uint
{
    None = 0,
    Scalp = 1u << 0,
    Face = 1u << 1,
    Neck = 1u << 2,
    Chest = 1u << 3,
    Belly = 1u << 4,
    Hips = 1u << 5,
    ShoulderL = 1u << 6,
    UpperArmL = 1u << 7,
    ElbowL = 1u << 8,
    ForearmUpperL = 1u << 9,
    ForearmLowerL = 1u << 10,
    HandL = 1u << 11,
    ThighL = 1u << 12,
    KneeL = 1u << 13,
    ShinL = 1u << 14,
    FootL = 1u << 15,
    ShoulderR = 1u << 16,
    UpperArmR = 1u << 17,
    ElbowR = 1u << 18,
    ForearmUpperR = 1u << 19,
    ForearmLowerR = 1u << 20,
    HandR = 1u << 21,
    ThighR = 1u << 22,
    KneeR = 1u << 23,
    ShinR = 1u << 24,
    FootR = 1u << 25,
}

public static class HumanJoints
{
    public const int RigVersion = 0;
    public const int Count = 0;

    public const string Root = "root", Pelvis = "pelvis", Spine1 = "spine1", Spine2 = "spine2", Neck = "neck", Head = "head";
    public const string ClavicleL = "clavicle-l", ShoulderHalfL = "shoulder-half-l", UpperarmL = "upperarm-l", ElbowHalfL = "elbow-half-l",
        ForearmL = "forearm-l", HandL = "hand-l", FingersL = "fingers-l", HipHalfL = "hip-half-l", ThighL = "thigh-l",
        KneeHalfL = "knee-half-l", ShinL = "shin-l", FootL = "foot-l", ToeL = "toe-l";
    public const string ClavicleR = "clavicle-r", ShoulderHalfR = "shoulder-half-r", UpperarmR = "upperarm-r", ElbowHalfR = "elbow-half-r",
        ForearmR = "forearm-r", HandR = "hand-r", FingersR = "fingers-r", HipHalfR = "hip-half-r", ThighR = "thigh-r",
        KneeHalfR = "knee-half-r", ShinR = "shin-r", FootR = "foot-r", ToeR = "toe-r";
    public const string Cloak1 = "cloak-1", Cloak2 = "cloak-2", Cloak3 = "cloak-3", Cloak4 = "cloak-4";
    public const string SkirtFront1 = "skirt-front-1", SkirtFront2 = "skirt-front-2", SkirtBack1 = "skirt-back-1", SkirtBack2 = "skirt-back-2";
    public const string Cloak1L = "cloak-1-l", Cloak2L = "cloak-2-l", Cloak3L = "cloak-3-l", Cloak4L = "cloak-4-l",
        SkirtSide1L = "skirt-side-1-l", SkirtSide2L = "skirt-side-2-l", Wing1L = "wing-1-l", Wing2L = "wing-2-l";
    public const string Cloak1R = "cloak-1-r", Cloak2R = "cloak-2-r", Cloak3R = "cloak-3-r", Cloak4R = "cloak-4-r",
        SkirtSide1R = "skirt-side-1-r", SkirtSide2R = "skirt-side-2-r", Wing1R = "wing-1-r", Wing2R = "wing-2-r";
    public const string WristHalfL = "wrist-half-l", WristHalfR = "wrist-half-r";

    public const string GripL = "grip-l", GripR = "grip-r", ShieldL = "shield-l", ShieldR = "shield-r", Back = "back", Companion = "companion";
    public const string OldHead = "old-head", OldTorso = "old-torso", OldArmL = "old-arm-l", OldArmR = "old-arm-r",
        OldShieldL = "old-shield-l", OldShieldR = "old-shield-r", OldLegL = "old-leg-l", OldLegR = "old-leg-r",
        OldFootL = "old-foot-l", OldFootR = "old-foot-r";

    public static ImmutableArray<string> Names { get; } = [];
    public static ImmutableArray<int> Parents { get; } = [];
    public static ImmutableArray<Vector3> RestPositions { get; } = [];
    public static ImmutableArray<HumanHalfJoint> Halves { get; } = [];
    public static ImmutableArray<HumanSocket> Sockets { get; } = [];
    public static ImmutableArray<HumanClothChain> ClothChains { get; } = [];
    public static ImmutableArray<HumanCollider> Colliders { get; } = [];

    public static int IndexOf(string joint) => throw new NotImplementedException();

    public static int SocketIndexOf(string socket) => throw new NotImplementedException();

    public static bool TryParseRegion(string name, out BodyRegions region) => throw new NotImplementedException();
}

public static class HumanFigure
{
    public const string PlayerModelPath = "";
    public const float TargetWorldHeight = 0f;
    public const float RestHeight = 0f;

    public static Vector3 BodyCenterToFootOffset => throw new NotImplementedException();

    public static string VillagerModelPath(string? visualKey) => throw new NotImplementedException();
}

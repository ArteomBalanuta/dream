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
    /// <summary>The <c>version</c> of the rig; every actor asset carries it.</summary>
    public const int RigVersion = 1;
    public const int Count = 58;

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

    /// <summary>Joint names in palette order. Parents come before their children.</summary>
    public static ImmutableArray<string> Names { get; } =
    [
        Root, Pelvis, Spine1, Spine2, Neck, Head,
        ClavicleL, ShoulderHalfL, UpperarmL, ElbowHalfL, ForearmL, HandL, FingersL, HipHalfL, ThighL, KneeHalfL, ShinL, FootL, ToeL,
        ClavicleR, ShoulderHalfR, UpperarmR, ElbowHalfR, ForearmR, HandR, FingersR, HipHalfR, ThighR, KneeHalfR, ShinR, FootR, ToeR,
        Cloak1, Cloak2, Cloak3, Cloak4, SkirtFront1, SkirtFront2, SkirtBack1, SkirtBack2,
        Cloak1L, Cloak2L, Cloak3L, Cloak4L, SkirtSide1L, SkirtSide2L, Wing1L, Wing2L,
        Cloak1R, Cloak2R, Cloak3R, Cloak4R, SkirtSide1R, SkirtSide2R, Wing1R, Wing2R,
        WristHalfL, WristHalfR,
    ];

    /// <summary>The parent of each joint; -1 for the root.</summary>
    public static ImmutableArray<int> Parents { get; } =
    [
        -1, 0, 1, 2, 3, 4,
        3, 6, 6, 8, 8, 10, 11, 1, 1, 14, 14, 16, 17,
        3, 19, 19, 21, 21, 23, 24, 1, 1, 27, 27, 29, 30,
        3, 32, 33, 34, 1, 36, 1, 38,
        3, 40, 41, 42, 1, 44, 3, 46,
        3, 48, 49, 50, 1, 52, 3, 54,
        10, 23,
    ];

    /// <summary>Model space at rest (+Y up, +Z forward, +X the figure's left). Every rest rotation is the identity.</summary>
    public static ImmutableArray<Vector3> RestPositions { get; } =
    [
        new(0f, 0f, 0f), new(0f, 1.3f, 0f), new(0f, 1.5f, 0f), new(0f, 1.72f, 0f), new(0f, 2.12f, -.01f), new(0f, 2.25f, .01f),

        new(.06f, 2.04f, 0f), new(.275f, 2.02f, -.01f), new(.275f, 2.02f, -.01f), new(.365f, 1.575f, -.03f), new(.365f, 1.575f, -.03f),
        new(.425f, 1.165f, .02f), new(.45f, .985f, .045f), new(.125f, 1.3f, 0f), new(.125f, 1.3f, 0f), new(.142f, .735f, .012f),
        new(.142f, .735f, .012f), new(.155f, .165f, -.03f), new(.172f, .05f, .13f),

        new(-.06f, 2.04f, 0f), new(-.275f, 2.02f, -.01f), new(-.275f, 2.02f, -.01f), new(-.365f, 1.575f, -.03f), new(-.365f, 1.575f, -.03f),
        new(-.425f, 1.165f, .02f), new(-.45f, .985f, .045f), new(-.125f, 1.3f, 0f), new(-.125f, 1.3f, 0f), new(-.142f, .735f, .012f),
        new(-.142f, .735f, .012f), new(-.155f, .165f, -.03f), new(-.172f, .05f, .13f),

        new(0f, 2.02f, -.25f), new(0f, 1.72f, -.26f), new(0f, 1.42f, -.27f), new(0f, 1.12f, -.28f),
        new(0f, 1.22f, .22f), new(0f, .95f, .24f), new(0f, 1.22f, -.22f), new(0f, .95f, -.24f),

        new(.24f, 2f, -.2f), new(.27f, 1.72f, -.22f), new(.29f, 1.42f, -.23f), new(.31f, 1.12f, -.24f),
        new(.3f, 1.22f, 0f), new(.32f, .95f, 0f), new(.1f, 1.95f, -.17f), new(.33f, 2.15f, -.3f),

        new(-.24f, 2f, -.2f), new(-.27f, 1.72f, -.22f), new(-.29f, 1.42f, -.23f), new(-.31f, 1.12f, -.24f),
        new(-.3f, 1.22f, 0f), new(-.32f, .95f, 0f), new(-.1f, 1.95f, -.17f), new(-.33f, 2.15f, -.3f),

        new(.425f, 1.165f, .02f), new(-.425f, 1.165f, .02f),
    ];

    /// <summary>Joints that take half the rotation of the joint whose pivot and parent they share.</summary>
    public static ImmutableArray<HumanHalfJoint> Halves { get; } =
    [
        Half(ShoulderHalfL, UpperarmL), Half(ElbowHalfL, ForearmL), Half(HipHalfL, ThighL), Half(KneeHalfL, ShinL),
        Half(ShoulderHalfR, UpperarmR), Half(ElbowHalfR, ForearmR), Half(HipHalfR, ThighR), Half(KneeHalfR, ShinR),
        Half(WristHalfL, HandL), Half(WristHalfR, HandR),
    ];

    /// <summary>
    /// Fixed frames on a joint, outside the palette. World = <c>Local * joint world</c>, row vectors: the first three rows of
    /// <c>Local</c> are where the item's X, Y and Z axes point at rest. The <c>old-</c> sockets carry today's part models.
    /// </summary>
    public static ImmutableArray<HumanSocket> Sockets { get; } =
    [
        Socket(GripL, HandL, new(.43f, 1.005f, .05f), Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitY),
        Socket(GripR, HandR, new(-.43f, 1.005f, .05f), Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitY),
        Socket(ShieldL, HandL, new(.43f, 1.005f, .05f), Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX),
        Socket(ShieldR, HandR, new(-.43f, 1.005f, .05f), -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitX),
        Socket(Back, Spine2, new(0f, 1.95f, -.16f)),
        Socket(Companion, Spine2, new(.42f, 2.245f, -.1f)),
        Socket(OldHead, Head, new(0f, 2.2607f, .0352f)),
        Socket(OldTorso, Spine2, new(0f, 1.2954f, 0f)),
        Socket(OldArmL, ForearmL, new(.0909f, 2.0667f, -.0935f),
            new(.9895f, .1448f, 0f), new(-.1438f, .9823f, -.1198f), new(-.0173f, .1185f, .9928f)),
        Socket(OldArmR, ForearmR, new(-.0909f, 2.0667f, -.0935f),
            new(.9895f, -.1448f, 0f), new(.1438f, .9823f, -.1198f), new(.0173f, .1185f, .9928f)),
        Socket(OldShieldL, ForearmL, new(.465f, 1.37f, -.005f), -Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX),
        Socket(OldShieldR, ForearmR, new(-.465f, 1.37f, -.005f), Vector3.UnitZ, Vector3.UnitY, -Vector3.UnitX),
        Socket(OldLegL, ThighL, new(.133f, 1.2954f, .006f)),
        Socket(OldLegR, ThighR, new(-.133f, 1.2954f, .006f)),
        Socket(OldFootL, FootL, new(.158f, 1.2954f, 0f)),
        Socket(OldFootR, FootR, new(-.158f, 1.2954f, 0f)),
    ];

    /// <summary>Chains of cloth joints, top to bottom, with the tip that follows the last joint.</summary>
    public static ImmutableArray<HumanClothChain> ClothChains { get; } =
    [
        Chain("cloak", new(0f, .84f, -.29f), 60f, Cloak1, Cloak2, Cloak3, Cloak4),
        Chain("cloak-l", new(.33f, .84f, -.25f), 60f, Cloak1L, Cloak2L, Cloak3L, Cloak4L),
        Chain("cloak-r", new(-.33f, .84f, -.25f), 60f, Cloak1R, Cloak2R, Cloak3R, Cloak4R),
        Chain("skirt-front", new(0f, .68f, .25f), 50f, SkirtFront1, SkirtFront2),
        Chain("skirt-back", new(0f, .68f, -.25f), 50f, SkirtBack1, SkirtBack2),
        Chain("skirt-side-l", new(.34f, .68f, 0f), 50f, SkirtSide1L, SkirtSide2L),
        Chain("skirt-side-r", new(-.34f, .68f, 0f), 50f, SkirtSide1R, SkirtSide2R),
        Chain("wing-l", new(.62f, 2.38f, -.36f), 15f, Wing1L, Wing2L),
        Chain("wing-r", new(-.62f, 2.38f, -.36f), 15f, Wing1R, Wing2R),
    ];

    /// <summary>Capsules that keep simulated cloth out of the body, model space at rest.</summary>
    public static ImmutableArray<HumanCollider> Colliders { get; } =
    [
        Collider(Spine2, new(0f, 1.6f, 0f), new(0f, 1.98f, 0f), .22f),
        Collider(Pelvis, new(-.08f, 1.3f, 0f), new(.08f, 1.3f, 0f), .18f),
        Collider(ThighL, new(.125f, 1.3f, 0f), new(.142f, .735f, .012f), .14f),
        Collider(ThighR, new(-.125f, 1.3f, 0f), new(-.142f, .735f, .012f), .14f),
        Collider(ShinL, new(.142f, .735f, .012f), new(.155f, .165f, -.03f), .14f),
        Collider(ShinR, new(-.142f, .735f, .012f), new(-.155f, .165f, -.03f), .14f),
    ];

    // In the order of the bits of BodyRegions.
    private static readonly string[] RegionNames =
    [
        "scalp", "face", "neck", "chest", "belly", "hips",
        "shoulder-l", "upper-arm-l", "elbow-l", "forearm-upper-l", "forearm-lower-l", "hand-l", "thigh-l", "knee-l", "shin-l", "foot-l",
        "shoulder-r", "upper-arm-r", "elbow-r", "forearm-upper-r", "forearm-lower-r", "hand-r", "thigh-r", "knee-r", "shin-r", "foot-r",
    ];

    /// <summary>The palette index of a joint, or -1 when the name is unknown or null.</summary>
    public static int IndexOf(string joint) => Names.IndexOf(joint, 0, Names.Length, StringComparer.Ordinal);

    /// <summary>The index of a socket in <see cref="Sockets"/>, or -1 when the name is unknown or null.</summary>
    public static int SocketIndexOf(string socket)
    {
        for (int i = 0; i < Sockets.Length; i++)
        {
            if (string.Equals(Sockets[i].Name, socket, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    public static bool TryParseRegion(string name, out BodyRegions region)
    {
        int bit = Array.IndexOf(RegionNames, name);
        region = bit < 0 ? BodyRegions.None : (BodyRegions)(1u << bit);
        return bit >= 0;
    }

    private static HumanHalfJoint Half(string joint, string follows) => new(IndexOf(joint), IndexOf(follows));

    private static HumanSocket Socket(string name, string joint, Vector3 at) =>
        Socket(name, joint, at, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);

    private static HumanSocket Socket(string name, string joint, Vector3 at, Vector3 x, Vector3 y, Vector3 z)
    {
        int index = IndexOf(joint);
        Vector3 offset = at - RestPositions[index];
        return new(name, index, new Matrix4(new Vector4(x, 0f), new Vector4(y, 0f), new Vector4(z, 0f), new Vector4(offset, 1f)));
    }

    private static HumanClothChain Chain(string name, Vector3 tip, float swingDegrees, params string[] joints) =>
        new(name, [.. joints.Select(IndexOf)], tip, .02f, swingDegrees);

    private static HumanCollider Collider(string joint, Vector3 a, Vector3 b, float radius) => new(IndexOf(joint), a, b, radius);
}

/// <summary>Where the files of the new human figure lie and how large it is drawn.</summary>
public static class HumanFigure
{
    public const string PlayerModelPath = "players/human.glb";

    /// <summary>World units from feet to crown.</summary>
    public const float TargetWorldHeight = 1.2f;

    /// <summary>Model units from feet to crown.</summary>
    public const float RestHeight = 2.6805f;

    public static Vector3 BodyCenterToFootOffset => new(0f, -.5f, 0f);

    /// <summary>The model of a villager; an unknown or null key gives the vendor's.</summary>
    public static string VillagerModelPath(string? visualKey) => visualKey switch
    {
        "npc.smith" => "npcs/human-smith.glb",
        "npc.warden" => "npcs/human-warden.glb",
        _ => "npcs/human-vendor.glb",
    };
}

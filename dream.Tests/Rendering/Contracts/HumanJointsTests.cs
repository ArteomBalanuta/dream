using System.Linq;
using System.Reflection;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Models;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Contracts;

/// <summary>The C# rig against the figure design. The expected numbers are typed here from the design, not read from a rig file.</summary>
public class HumanJointsTests
{
    private const float Tolerance = 1e-5f;

    // Name, parent, rest position of every joint that is not a mirror image of another one.
    private static readonly (int Index, string Name, string? Parent, float X, float Y, float Z)[] LeftAndCentre =
    [
        (0, "root", null, 0f, 0f, 0f),
        (1, "pelvis", "root", 0f, 1.3f, 0f),
        (2, "spine1", "pelvis", 0f, 1.5f, 0f),
        (3, "spine2", "spine1", 0f, 1.72f, 0f),
        (4, "neck", "spine2", 0f, 2.12f, -.01f),
        (5, "head", "neck", 0f, 2.25f, .01f),
        (6, "clavicle-l", "spine2", .06f, 2.04f, 0f),
        (7, "shoulder-half-l", "clavicle-l", .275f, 2.02f, -.01f),
        (8, "upperarm-l", "clavicle-l", .275f, 2.02f, -.01f),
        (9, "elbow-half-l", "upperarm-l", .365f, 1.575f, -.03f),
        (10, "forearm-l", "upperarm-l", .365f, 1.575f, -.03f),
        (11, "hand-l", "forearm-l", .425f, 1.165f, .02f),
        (12, "fingers-l", "hand-l", .45f, .985f, .045f),
        (13, "hip-half-l", "pelvis", .125f, 1.3f, 0f),
        (14, "thigh-l", "pelvis", .125f, 1.3f, 0f),
        (15, "knee-half-l", "thigh-l", .142f, .735f, .012f),
        (16, "shin-l", "thigh-l", .142f, .735f, .012f),
        (17, "foot-l", "shin-l", .155f, .165f, -.03f),
        (18, "toe-l", "foot-l", .172f, .05f, .13f),
        (32, "cloak-1", "spine2", 0f, 2.02f, -.25f),
        (33, "cloak-2", "cloak-1", 0f, 1.72f, -.26f),
        (34, "cloak-3", "cloak-2", 0f, 1.42f, -.27f),
        (35, "cloak-4", "cloak-3", 0f, 1.12f, -.28f),
        (36, "skirt-front-1", "pelvis", 0f, 1.22f, .22f),
        (37, "skirt-front-2", "skirt-front-1", 0f, .95f, .24f),
        (38, "skirt-back-1", "pelvis", 0f, 1.22f, -.22f),
        (39, "skirt-back-2", "skirt-back-1", 0f, .95f, -.24f),
        (40, "cloak-1-l", "spine2", .24f, 2f, -.2f),
        (41, "cloak-2-l", "cloak-1-l", .27f, 1.72f, -.22f),
        (42, "cloak-3-l", "cloak-2-l", .29f, 1.42f, -.23f),
        (43, "cloak-4-l", "cloak-3-l", .31f, 1.12f, -.24f),
        (44, "skirt-side-1-l", "pelvis", .3f, 1.22f, 0f),
        (45, "skirt-side-2-l", "skirt-side-1-l", .32f, .95f, 0f),
        (46, "wing-1-l", "spine2", .1f, 1.95f, -.17f),
        (47, "wing-2-l", "wing-1-l", .33f, 2.15f, -.3f),
        (56, "wrist-half-l", "forearm-l", .425f, 1.165f, .02f),
    ];

    // Left index and the index of its mirror image.
    private static readonly (int Left, int Right)[] Mirrors =
    [
        .. Enumerable.Range(6, 13).Select(i => (i, i + 13)),
        .. Enumerable.Range(40, 8).Select(i => (i, i + 8)),
        (56, 57),
    ];

    private static readonly string[] RegionNames =
    [
        "scalp", "face", "neck", "chest", "belly", "hips",
        "shoulder-l", "upper-arm-l", "elbow-l", "forearm-upper-l", "forearm-lower-l", "hand-l", "thigh-l", "knee-l", "shin-l", "foot-l",
        "shoulder-r", "upper-arm-r", "elbow-r", "forearm-upper-r", "forearm-lower-r", "hand-r", "thigh-r", "knee-r", "shin-r", "foot-r",
    ];

    private static readonly string[] SocketNames =
    [
        "grip-l", "grip-r", "shield-l", "shield-r", "back", "companion", "old-head", "old-torso",
        "old-arm-l", "old-arm-r", "old-shield-l", "old-shield-r", "old-leg-l", "old-leg-r", "old-foot-l", "old-foot-r",
    ];

    [Fact]
    public void The_rig_has_version_1_and_58_joints_in_every_table()
    {
        Assert.Equal(1, HumanJoints.RigVersion);
        Assert.Equal(58, HumanJoints.Count);
        Assert.Equal(58, HumanJoints.Names.Length);
        Assert.Equal(58, HumanJoints.Parents.Length);
        Assert.Equal(58, HumanJoints.RestPositions.Length);
        Assert.Equal(58, LeftAndCentre.Length + Mirrors.Length);
    }

    [Fact]
    public void Joints_stand_in_palette_order_with_their_parent_and_rest_position()
    {
        Assert.Equal(HumanJoints.Count, HumanJoints.Names.Length);

        foreach ((int index, string name, string? parent, float x, float y, float z) in LeftAndCentre)
        {
            Assert.Equal(name, HumanJoints.Names[index]);
            int expectedParent = parent is null ? -1 : LeftAndCentre.Single(joint => joint.Name == parent).Index;
            Assert.True(expectedParent == HumanJoints.Parents[index], $"parent of {name}");
            AssertVector(new Vector3(x, y, z), HumanJoints.RestPositions[index], name);
        }
    }

    [Fact]
    public void Right_joints_mirror_the_left_ones()
    {
        Assert.Equal(HumanJoints.Count, HumanJoints.Names.Length);

        foreach ((int left, int right) in Mirrors)
        {
            string name = HumanJoints.Names[left];
            Assert.EndsWith("-l", name);
            Assert.Equal(name[..^1] + "r", HumanJoints.Names[right]);

            int parent = HumanJoints.Parents[left];
            int mirroredParent = Mirrors.Any(pair => pair.Left == parent) ? Mirrors.Single(pair => pair.Left == parent).Right : parent;
            Assert.True(mirroredParent == HumanJoints.Parents[right], $"parent of {HumanJoints.Names[right]}");

            Vector3 position = HumanJoints.RestPositions[left];
            AssertVector(new Vector3(-position.X, position.Y, position.Z), HumanJoints.RestPositions[right], HumanJoints.Names[right]);
        }
    }

    [Fact]
    public void Parents_come_before_their_children()
    {
        Assert.Equal(HumanJoints.Count, HumanJoints.Parents.Length);
        Assert.Equal(-1, HumanJoints.Parents[0]);
        for (int i = 1; i < HumanJoints.Parents.Length; i++)
        {
            Assert.InRange(HumanJoints.Parents[i], 0, i - 1);
        }
    }

    [Fact]
    public void Every_joint_and_socket_name_has_one_constant_named_after_it()
    {
        FieldInfo[] constants = typeof(HumanJoints).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .ToArray();

        foreach (FieldInfo constant in constants)
        {
            string name = (string)constant.GetRawConstantValue()!;
            string pascal = string.Concat(name.Split('-').Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
            Assert.Equal(pascal, constant.Name);
        }

        string[] expected = [.. HumanJoints.Names, .. HumanJoints.Sockets.Select(socket => socket.Name)];
        Assert.Equal(
            expected.Order(StringComparer.Ordinal),
            constants.Select(constant => (string)constant.GetRawConstantValue()!).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Half_joints_share_pivot_and_parent_with_the_joint_they_follow()
    {
        (string Half, string Follows)[] expected =
        [
            ("shoulder-half-l", "upperarm-l"), ("elbow-half-l", "forearm-l"), ("hip-half-l", "thigh-l"), ("knee-half-l", "shin-l"),
            ("shoulder-half-r", "upperarm-r"), ("elbow-half-r", "forearm-r"), ("hip-half-r", "thigh-r"), ("knee-half-r", "shin-r"),
            ("wrist-half-l", "hand-l"), ("wrist-half-r", "hand-r"),
        ];

        Assert.Equal(expected, HumanJoints.Halves.Select(half => (HumanJoints.Names[half.Joint], HumanJoints.Names[half.Follows])));
        foreach (HumanHalfJoint half in HumanJoints.Halves)
        {
            Assert.Equal(HumanJoints.Parents[half.Follows], HumanJoints.Parents[half.Joint]);
            AssertVector(HumanJoints.RestPositions[half.Follows], HumanJoints.RestPositions[half.Joint], HumanJoints.Names[half.Joint]);
        }
    }

    [Fact]
    public void Cloth_chains_run_from_their_anchor_to_their_tip()
    {
        (string Name, string Anchor, string[] Joints, Vector3 Tip, float Swing)[] expected =
        [
            ("cloak", "spine2", ["cloak-1", "cloak-2", "cloak-3", "cloak-4"], new(0f, .84f, -.29f), 60f),
            ("cloak-l", "spine2", ["cloak-1-l", "cloak-2-l", "cloak-3-l", "cloak-4-l"], new(.33f, .84f, -.25f), 60f),
            ("cloak-r", "spine2", ["cloak-1-r", "cloak-2-r", "cloak-3-r", "cloak-4-r"], new(-.33f, .84f, -.25f), 60f),
            ("skirt-front", "pelvis", ["skirt-front-1", "skirt-front-2"], new(0f, .68f, .25f), 50f),
            ("skirt-back", "pelvis", ["skirt-back-1", "skirt-back-2"], new(0f, .68f, -.25f), 50f),
            ("skirt-side-l", "pelvis", ["skirt-side-1-l", "skirt-side-2-l"], new(.34f, .68f, 0f), 50f),
            ("skirt-side-r", "pelvis", ["skirt-side-1-r", "skirt-side-2-r"], new(-.34f, .68f, 0f), 50f),
            ("wing-l", "spine2", ["wing-1-l", "wing-2-l"], new(.62f, 2.38f, -.36f), 15f),
            ("wing-r", "spine2", ["wing-1-r", "wing-2-r"], new(-.62f, 2.38f, -.36f), 15f),
        ];

        Assert.Equal(expected.Select(chain => chain.Name), HumanJoints.ClothChains.Select(chain => chain.Name));
        for (int i = 0; i < expected.Length; i++)
        {
            HumanClothChain chain = HumanJoints.ClothChains[i];
            Assert.Equal(expected[i].Joints, chain.Joints.Select(joint => HumanJoints.Names[joint]));
            Assert.Equal(expected[i].Anchor, HumanJoints.Names[HumanJoints.Parents[chain.Joints[0]]]);
            for (int link = 1; link < chain.Joints.Length; link++)
            {
                Assert.Equal(chain.Joints[link - 1], HumanJoints.Parents[chain.Joints[link]]);
            }

            AssertVector(expected[i].Tip, chain.Tip, chain.Name);
            Assert.Equal(.02f, chain.Radius, Tolerance);
            Assert.Equal(expected[i].Swing, chain.SwingDegrees, Tolerance);
        }

        Assert.Equal(24, HumanJoints.ClothChains.SelectMany(chain => chain.Joints).Distinct().Count());
    }

    [Fact]
    public void Colliders_cover_chest_hips_thighs_and_shins()
    {
        (string Joint, Vector3 A, Vector3 B, float Radius)[] expected =
        [
            ("spine2", new(0f, 1.6f, 0f), new(0f, 1.98f, 0f), .22f),
            ("pelvis", new(-.08f, 1.3f, 0f), new(.08f, 1.3f, 0f), .18f),
            ("thigh-l", new(.125f, 1.3f, 0f), new(.142f, .735f, .012f), .14f),
            ("thigh-r", new(-.125f, 1.3f, 0f), new(-.142f, .735f, .012f), .14f),
            ("shin-l", new(.142f, .735f, .012f), new(.155f, .165f, -.03f), .14f),
            ("shin-r", new(-.142f, .735f, .012f), new(-.155f, .165f, -.03f), .14f),
        ];

        Assert.Equal(expected.Length, HumanJoints.Colliders.Length);
        for (int i = 0; i < expected.Length; i++)
        {
            HumanCollider collider = HumanJoints.Colliders[i];
            Assert.Equal(expected[i].Joint, HumanJoints.Names[collider.Joint]);
            AssertVector(expected[i].A, collider.A, expected[i].Joint);
            AssertVector(expected[i].B, collider.B, expected[i].Joint);
            Assert.Equal(expected[i].Radius, collider.Radius, Tolerance);
        }
    }

    // Where the socket's origin stands at rest and where its own X, Y and Z axes point in model space.
    public static TheoryData<string, string, float[], float[], float[], float[]> SocketFrames()
    {
        float[] x = [1f, 0f, 0f], y = [0f, 1f, 0f], z = [0f, 0f, 1f];
        float[] down = [0f, -1f, 0f], right = [-1f, 0f, 0f], back = [0f, 0f, -1f];
        return new()
        {
            { "grip-l", "hand-l", [.43f, 1.005f, .05f], x, z, down },
            { "grip-r", "hand-r", [-.43f, 1.005f, .05f], x, z, down },
            { "shield-l", "hand-l", [.43f, 1.005f, .05f], y, z, x },
            { "shield-r", "hand-r", [-.43f, 1.005f, .05f], down, z, right },
            { "back", "spine2", [0f, 1.95f, -.16f], x, y, z },
            { "companion", "spine2", [.42f, 2.245f, -.1f], x, y, z },
            { "old-head", "head", [0f, 2.2607f, .0352f], x, y, z },
            { "old-torso", "spine2", [0f, 1.2954f, 0f], x, y, z },
            { "old-arm-l", "forearm-l", [.0909f, 2.0667f, -.0935f], [.9895f, .1448f, 0f], [-.1438f, .9823f, -.1198f], [-.0173f, .1185f, .9928f] },
            { "old-arm-r", "forearm-r", [-.0909f, 2.0667f, -.0935f], [.9895f, -.1448f, 0f], [.1438f, .9823f, -.1198f], [.0173f, .1185f, .9928f] },
            { "old-shield-l", "forearm-l", [.465f, 1.37f, -.005f], back, y, x },
            { "old-shield-r", "forearm-r", [-.465f, 1.37f, -.005f], z, y, right },
            { "old-leg-l", "thigh-l", [.133f, 1.2954f, .006f], x, y, z },
            { "old-leg-r", "thigh-r", [-.133f, 1.2954f, .006f], x, y, z },
            { "old-foot-l", "foot-l", [.158f, 1.2954f, 0f], x, y, z },
            { "old-foot-r", "foot-r", [-.158f, 1.2954f, 0f], x, y, z },
        };
    }

    [Theory]
    [MemberData(nameof(SocketFrames))]
    public void Socket_local_times_joint_world_gives_the_frame_of_the_design(string name, string joint, float[] at, float[] x, float[] y, float[] z)
    {
        HumanSocket socket = HumanJoints.Sockets.Single(candidate => candidate.Name == name);
        Assert.Equal(joint, HumanJoints.Names[socket.Joint]);

        // At rest a joint's world matrix is only the translation to its pivot.
        Matrix4 world = socket.Local * Matrix4.CreateTranslation(HumanJoints.RestPositions[socket.Joint]);

        AssertVector(new Vector3(at[0], at[1], at[2]), world.Row3.Xyz, $"{name} origin");
        AssertVector(new Vector3(x[0], x[1], x[2]), world.Row0.Xyz, $"{name} X axis", 2e-4f);
        AssertVector(new Vector3(y[0], y[1], y[2]), world.Row1.Xyz, $"{name} Y axis", 2e-4f);
        AssertVector(new Vector3(z[0], z[1], z[2]), world.Row2.Xyz, $"{name} Z axis", 2e-4f);
    }

    [Fact]
    public void Sockets_are_named_once_and_have_neither_scale_nor_reflection()
    {
        Assert.Equal(SocketNames, HumanJoints.Sockets.Select(socket => socket.Name));
        foreach (HumanSocket socket in HumanJoints.Sockets)
        {
            Matrix4 local = socket.Local;
            Vector3 x = local.Row0.Xyz, y = local.Row1.Xyz, z = local.Row2.Xyz;
            Assert.Equal(1f, x.Length, 2e-4f);
            Assert.Equal(1f, y.Length, 2e-4f);
            Assert.Equal(1f, z.Length, 2e-4f);
            Assert.Equal(0f, Vector3.Dot(x, y), 3e-4f);
            Assert.Equal(0f, Vector3.Dot(y, z), 3e-4f);
            Assert.Equal(0f, Vector3.Dot(z, x), 3e-4f);
            Assert.True(Vector3.Dot(Vector3.Cross(x, y), z) > .999f, $"{socket.Name} is mirrored");
            Assert.Equal(new Vector4(0f, 0f, 0f, 1f), new Vector4(local.Row0.W, local.Row1.W, local.Row2.W, local.Row3.W));
        }
    }

    [Theory]
    [InlineData("old-arm-l", "forearm-l", "hand-l")]
    [InlineData("old-arm-r", "forearm-r", "hand-r")]
    public void The_old_arm_frame_hangs_along_the_new_forearm(string socketName, string elbow, string wrist)
    {
        HumanSocket socket = HumanJoints.Sockets.Single(candidate => candidate.Name == socketName);
        Vector3 forearm = Vector3.Normalize(
            HumanJoints.RestPositions[HumanJoints.IndexOf(wrist)] - HumanJoints.RestPositions[HumanJoints.IndexOf(elbow)]);

        // Today's arm models hang down their own -Y.
        Vector3 down = Vector3.TransformNormal(-Vector3.UnitY, socket.Local);

        AssertVector(forearm, Vector3.Normalize(down), socketName, 2e-3f);
    }

    [Fact]
    public void Regions_are_bits_in_the_order_of_the_design()
    {
        BodyRegions[] values = Enum.GetValues<BodyRegions>().Where(value => value != BodyRegions.None).ToArray();

        Assert.Equal(26, values.Length);
        for (int i = 0; i < RegionNames.Length; i++)
        {
            string pascal = string.Concat(RegionNames[i].Split('-').Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
            Assert.Equal(1u << i, (uint)values[i]);
            Assert.Equal(pascal, values[i].ToString());
            Assert.True(HumanJoints.TryParseRegion(RegionNames[i], out BodyRegions parsed), RegionNames[i]);
            Assert.Equal(values[i], parsed);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("none")]
    [InlineData("Scalp")]
    [InlineData("hand")]
    [InlineData("face ")]
    [InlineData("root")]
    public void An_unknown_region_name_answers_false(string? name)
    {
        Assert.False(HumanJoints.TryParseRegion(name!, out BodyRegions region));
        Assert.Equal(BodyRegions.None, region);
    }

    [Fact]
    public void Names_are_found_at_their_own_index()
    {
        Assert.Equal(58, HumanJoints.Names.Length);
        for (int i = 0; i < HumanJoints.Names.Length; i++)
        {
            Assert.Equal(i, HumanJoints.IndexOf(HumanJoints.Names[i]));
        }

        for (int i = 0; i < SocketNames.Length; i++)
        {
            Assert.Equal(i, HumanJoints.SocketIndexOf(SocketNames[i]));
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Pelvis")]
    [InlineData("pelvis ")]
    [InlineData("tail")]
    public void An_unknown_joint_or_socket_name_answers_minus_one(string? name)
    {
        Assert.Equal(-1, HumanJoints.IndexOf(name!));
        Assert.Equal(-1, HumanJoints.SocketIndexOf(name!));
    }

    [Fact]
    public void A_joint_name_is_no_socket_name_and_the_other_way_round()
    {
        Assert.Equal(-1, HumanJoints.SocketIndexOf("hand-l"));
        Assert.Equal(-1, HumanJoints.IndexOf("grip-l"));
    }

    [Fact]
    public void Look_ups_and_tables_allocate_nothing_once_built()
    {
        ReadEverything();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            ReadEverything();
        }

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());

        static void ReadEverything()
        {
            _ = HumanJoints.IndexOf("wrist-half-r") + HumanJoints.SocketIndexOf("old-foot-r") + HumanJoints.IndexOf("tail");
            _ = HumanJoints.TryParseRegion("foot-r", out _);
            _ = HumanJoints.Names[57].Length + HumanJoints.Parents[57] + HumanJoints.Halves.Length + HumanJoints.Sockets.Length
                + HumanJoints.ClothChains.Length + HumanJoints.Colliders.Length;
            _ = HumanJoints.RestPositions[57].X + HumanFigure.BodyCenterToFootOffset.Y;
            _ = HumanFigure.VillagerModelPath("npc.smith").Length + HumanFigure.VillagerModelPath(null).Length;
        }
    }

    [Fact]
    public void The_figure_stands_as_high_and_as_low_as_the_player_of_today()
    {
        Assert.Equal(PlayerModelAssetDefinition.TargetWorldDimensions.Height, HumanFigure.TargetWorldHeight, Tolerance);
        Assert.Equal(PlayerModelAssetDefinition.BodyCenterToFootOffset, HumanFigure.BodyCenterToFootOffset);
        Assert.Equal(2.6805f, HumanFigure.RestHeight, Tolerance);
        Assert.Equal("players/human.glb", HumanFigure.PlayerModelPath);
    }

    [Theory]
    [InlineData(NpcVisualCatalog.VendorKey, "npcs/human-vendor.glb")]
    [InlineData(NpcVisualCatalog.SmithKey, "npcs/human-smith.glb")]
    [InlineData(NpcVisualCatalog.WardenKey, "npcs/human-warden.glb")]
    [InlineData(null, "npcs/human-vendor.glb")]
    [InlineData("", "npcs/human-vendor.glb")]
    [InlineData("npc.unknown", "npcs/human-vendor.glb")]
    [InlineData("NPC.SMITH", "npcs/human-vendor.glb")]
    public void A_villager_key_names_its_model_and_any_other_key_the_vendor(string? key, string path)
    {
        Assert.Equal(path, HumanFigure.VillagerModelPath(key));
    }

    private static void AssertVector(Vector3 expected, Vector3 actual, string what, float tolerance = Tolerance)
    {
        Assert.True(
            MathF.Abs(expected.X - actual.X) <= tolerance && MathF.Abs(expected.Y - actual.Y) <= tolerance && MathF.Abs(expected.Z - actual.Z) <= tolerance,
            $"{what}: expected {expected}, got {actual}");
    }
}

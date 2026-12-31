using OpenTK.Mathematics;
using Xunit;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Models;
using Dream.Rendering.Outfit;
using Dream.Rendering.World;
using Dream.Simulation.Inventory;
using Dream.Tests.Support.Figure;

namespace Dream.Tests.Rendering.Outfit;

using Mesh = (AnimatedModelData.Vertex[] Vertices, int[] Indices, DecodedTexture BaseColour, DecodedTexture Surface, DecodedTexture? Glow, bool Skinned);

// The stand-in of an item without a new model, and the mannequin of a body that cannot be loaded.
public class StandInTests
{
    private const float Tolerance = 1e-4f;

    // The 50 ids that are drawn today: every row of the tier table but the plain stick.
    private static readonly string[] Ids =
        [.. EquipmentTintCatalog.Tiers.Keys.Where(id => id != WeaponMeshCatalog.GenericVisualId).Order(StringComparer.Ordinal)];

    private static readonly string[] PlainForms =
    [
        "held.generic", "worn.head.leather-cap", "worn.body.leather-vest", "worn.hands.leather-gloves",
        "worn.legs.leather-leggings", "worn.feet.leather-boots", "worn.back.travel-cloak", "worn.companion.ember-wisp",
    ];

    [Fact]
    public void EveryShippedIdGivesAFiniteMeshBoundAsItsSlotSays()
    {
        Assert.Equal(50, Ids.Length);
        foreach (string id in Ids)
        {
            AssertSound(StandInBuilder.Build(Item(id)), IsHeld(id), id);
        }
    }

    [Fact]
    public void EveryPlainFormBuilds()
    {
        foreach (string id in PlainForms)
        {
            AssertSound(StandInBuilder.Build(Item(id, EquipmentForm.Generic)), IsHeld(id), id);
        }
    }

    [Fact]
    public void WornPartsStandWhereTheOldSocketsPutThemOnOneJointEach()
    {
        foreach (string id in Ids.Where(id => !IsHeld(id)))
        {
            Mesh mesh = StandInBuilder.Build(Item(id));
            List<Expected> expected = ExpectedWorn(ArmourMeshCatalog.Resolve(id)!);
            AssertMatches(mesh, expected, id);
        }
    }

    [Fact]
    public void HeldPartsStayInTheItemsOwnFrameAtTheirDrawnLength()
    {
        foreach (string id in Ids.Where(IsHeld))
        {
            AssertMatches(StandInBuilder.Build(Item(id)), ExpectedHeld(id, Vector3.Zero), id);
        }
    }

    [Fact]
    public void TheOffsetOfAHangingItemIsWorkedIn()
    {
        Vector3 offset = new(0f, -0.36f, 0f);
        EquipmentItem lantern = Item("held.tool.lantern", offset: offset);

        AssertMatches(StandInBuilder.Build(lantern), ExpectedHeld("held.tool.lantern", offset), lantern.VisualId);
    }

    [Fact]
    public void BothSidesAreMirroredAndKeepTheirFacesOutward()
    {
        foreach (string id in new[] { "worn.hands.plate-gauntlets", "worn.legs.plate-greaves", "worn.feet.plate-sabatons" })
        {
            Mesh mesh = StandInBuilder.Build(Item(id));
            AnimatedModelData.Vertex[] left = [.. mesh.Vertices.Where(v => JointName(v).EndsWith("-l", StringComparison.Ordinal))];
            AnimatedModelData.Vertex[] right = [.. mesh.Vertices.Where(v => JointName(v).EndsWith("-r", StringComparison.Ordinal))];

            Assert.NotEmpty(left);
            Assert.Equal(left.Length, right.Length);
            Assert.Equal(mesh.Vertices.Length, left.Length + right.Length);
            PointSet mirrored = new(right.Select(v => (v.Position, (int)v.Joints.X)));
            foreach (AnimatedModelData.Vertex v in left)
            {
                int twin = HumanJoints.IndexOf(JointName(v)[..^2] + "-r");
                Assert.True(mirrored.Take(new Vector3(-v.Position.X, v.Position.Y, v.Position.Z), twin), $"{id}: {v.Position}");
            }

            Assert.True(OutwardShare(mesh, "-l") > 0.98f, $"{id}: left faces look inwards");
            Assert.True(OutwardShare(mesh, "-r") > 0.98f, $"{id}: right faces look inwards");
        }
    }

    [Fact]
    public void AtKneeNinetyTheShinPartFollowsTheShin()
    {
        Mesh mesh = StandInBuilder.Build(Item("worn.legs.plate-greaves"));
        int shin = HumanJoints.IndexOf(HumanJoints.ShinL);
        Vector3 knee = HumanJoints.RestPositions[shin];
        Matrix4 bend = Matrix4.CreateTranslation(-knee) * Matrix4.CreateRotationX(MathHelper.PiOver2) *
            Matrix4.CreateTranslation(knee);

        AnimatedModelData.Vertex[] below = [.. mesh.Vertices.Where(v => (int)v.Joints.X == shin)];
        Assert.NotEmpty(below);
        Assert.Contains(mesh.Vertices, v => JointName(v) == HumanJoints.ThighL);
        foreach (AnimatedModelData.Vertex v in below)
        {
            Vector3 posed = Vector3.TransformPosition(v.Position, bend);
            // A quarter turn about the knee: what hung below it now reaches behind it.
            Assert.Equal(knee.Y - (v.Position.Z - knee.Z), posed.Y, Tolerance);
            Assert.Equal(knee.Z + (v.Position.Y - knee.Y), posed.Z, Tolerance);
        }
    }

    [Fact]
    public void GlowIsThereOnlyForAnItemThatGlows()
    {
        Assert.NotNull(StandInBuilder.Build(Item("held.tool.torch")).Glow);
        Assert.Null(StandInBuilder.Build(Item("held.weapon.sword")).Glow);
    }

    [Fact]
    public void AWornIdWithoutAPartModelGivesTheBoxOfItsSlot()
    {
        (EquipmentSlot Slot, string Joint)[] slots =
        [
            (EquipmentSlot.Head, "head"), (EquipmentSlot.Body, "spine2"), (EquipmentSlot.Hands, "hand-l"),
            (EquipmentSlot.Legs, "thigh-r"), (EquipmentSlot.Feet, "foot-l"), (EquipmentSlot.Back, "spine2"),
            (EquipmentSlot.Companion, "spine2"),
        ];
        foreach ((EquipmentSlot slot, string joint) in slots)
        {
            Mesh mesh = StandInBuilder.Build(StandInEquipmentCatalog.Item("worn.none.at-all", slot, EquipmentForm.Parts));

            AssertSound(mesh, held: false, slot.ToString());
            Assert.Contains(mesh.Vertices, v => JointName(v) == joint);
        }
    }

    [Fact]
    public void APartThatThrowsGivesTheBoxOfItsSlot()
    {
        static StaticWorldChunkMesh Broken(EquipmentShape shape) =>
            shape == EquipmentShape.Box ? EquipmentShapeLibrary.Build(shape) : throw new InvalidOperationException("broken");

        Mesh worn = StandInBuilder.Build(Item("worn.head.iron-helm"), Broken);
        Mesh held = StandInBuilder.Build(Item("held.weapon.sword"), Broken);

        AssertSound(worn, held: false, "helm");
        AssertSound(held, held: true, "sword");
        Assert.Equal(24, worn.Vertices.Length);
        Assert.Equal(24, held.Vertices.Length);
    }

    [Fact]
    public void TheMannequinStandsAsTallAsTheFigureOnItsJoints()
    {
        Mesh mesh = StandInBuilder.Mannequin();

        AssertSound(mesh, held: false, "mannequin");
        Assert.InRange(mesh.Vertices.Min(v => v.Position.Y), -0.02f, 0.05f);
        Assert.InRange(mesh.Vertices.Max(v => v.Position.Y), 2.55f, 2.75f);
        Assert.True(mesh.Vertices.Max(v => MathF.Abs(v.Position.X)) < 0.6f);
        HashSet<string> joints = [.. mesh.Vertices.Select(JointName)];
        foreach (string joint in new[]
        {
            "pelvis", "spine1", "spine2", "neck", "head", "upperarm-l", "forearm-l", "hand-l", "thigh-l", "shin-l", "foot-l",
            "upperarm-r", "forearm-r", "hand-r", "thigh-r", "shin-r", "foot-r",
        })
        {
            Assert.Contains(joint, joints);
        }

        foreach (AnimatedModelData.Vertex v in mesh.Vertices)
        {
            Assert.True((v.Position - HumanJoints.RestPositions[(int)v.Joints.X]).Length < 0.75f, $"{JointName(v)}: {v.Position}");
        }
    }

    private static bool IsHeld(string id) => id.StartsWith("held.", StringComparison.Ordinal);

    private static EquipmentItem Item(string id, EquipmentForm form = EquipmentForm.Parts, Vector3 offset = default)
    {
        EquipmentSlot slot = id.Split('.')[1] switch
        {
            "head" => EquipmentSlot.Head,
            "body" => EquipmentSlot.Body,
            "hands" => EquipmentSlot.Hands,
            "legs" => EquipmentSlot.Legs,
            "feet" => EquipmentSlot.Feet,
            "back" => EquipmentSlot.Back,
            "companion" => EquipmentSlot.Companion,
            "shield" => EquipmentSlot.OffHand,
            _ => EquipmentSlot.MainHand,
        };
        EquipmentItem item = StandInEquipmentCatalog.Item(id, slot, form);
        return offset == Vector3.Zero
            ? item
            : new EquipmentItem
            {
                Index = item.Index,
                VisualId = item.VisualId,
                Slot = item.Slot,
                Form = item.Form,
                PartsId = item.PartsId,
                Tier = item.Tier,
                Tint = item.Tint,
                Grip = item.Grip,
                PartsOffset = offset,
            };
    }

    private static string JointName(AnimatedModelData.Vertex v) => HumanJoints.Names[(int)v.Joints.X];

    private static void AssertSound(Mesh mesh, bool held, string name)
    {
        Assert.True(mesh.Vertices.Length > 0, $"{name}: empty");
        Assert.True(mesh.Indices.Length > 0 && mesh.Indices.Length % 3 == 0, $"{name}: indices");
        Assert.All(mesh.Indices, i => Assert.InRange(i, 0, mesh.Vertices.Length - 1));
        Assert.Equal(!held, mesh.Skinned);
        foreach (AnimatedModelData.Vertex v in mesh.Vertices)
        {
            Assert.True(float.IsFinite(v.Position.LengthSquared), $"{name}: position");
            Assert.InRange(v.Normal.Length, 0.999f, 1.001f);
            if (!held)
            {
                Assert.Equal(new Vector4(1f, 0f, 0f, 0f), v.Weights);
                Assert.Equal(MathF.Truncate(v.Joints.X), v.Joints.X);
                Assert.InRange(v.Joints.X, 0f, HumanJoints.Count - 1);
            }

            AssertOneColourAround(mesh.BaseColour, v.TexCoord0, name);
            AssertOneColourAround(mesh.Surface, v.TexCoord0, name);
            if (mesh.Glow is { } glow)
            {
                AssertOneColourAround(glow, v.TexCoord0, name);
            }
        }
    }

    // The four texels a linear filter reads at this place are the same one.
    private static void AssertOneColourAround(DecodedTexture texture, Vector2 uv, string name)
    {
        Assert.Equal(4 * texture.Width * texture.Height, texture.Rgba.Length);
        int x = (int)MathF.Floor((uv.X * texture.Width) - 0.5f);
        int y = (int)MathF.Floor((uv.Y * texture.Height) - 0.5f);
        Assert.InRange(x, 0, texture.Width - 2);
        Assert.InRange(y, 0, texture.Height - 2);
        int first = Texel(texture, x, y);
        Assert.True(
            first == Texel(texture, x + 1, y) && first == Texel(texture, x, y + 1) && first == Texel(texture, x + 1, y + 1),
            $"{name}: colours mix at {uv}");
    }

    private static int Texel(DecodedTexture texture, int x, int y) =>
        BitConverter.ToInt32(texture.Rgba, 4 * ((y * texture.Width) + x));

    private static int Sample(DecodedTexture texture, Vector2 uv) =>
        Texel(texture, (int)(uv.X * texture.Width), (int)(uv.Y * texture.Height));

    private static int Bytes(float r, float g, float b, float a)
    {
        static byte Byte(float value) => (byte)Math.Clamp(MathF.Round(value * 255f), 0f, 255f);
        return BitConverter.ToInt32([Byte(r), Byte(g), Byte(b), Byte(a)], 0);
    }

    // Every expected point is in the mesh once, on its joint and with the colours of its material.
    private static void AssertMatches(Mesh mesh, List<Expected> expected, string name)
    {
        Assert.Equal(expected.Count, mesh.Vertices.Length);
        PointSet points = new(expected.Select((e, i) => (e.Position, i)));
        foreach (AnimatedModelData.Vertex v in mesh.Vertices)
        {
            int surface = Sample(mesh.Surface, v.TexCoord0);
            int colour = Sample(mesh.BaseColour, v.TexCoord0);
            int glow = mesh.Glow is { } texture ? Sample(texture, v.TexCoord0) : Bytes(0f, 0f, 0f, 1f);
            Assert.True(
                points.Take(v.Position, i =>
                    (expected[i].Joint < 0 || expected[i].Joint == (int)v.Joints.X) &&
                    expected[i].Colour == colour && expected[i].Surface == surface && expected[i].Glow == glow),
                $"{name}: nothing expects {v.Position} on joint {v.Joints.X}");
        }
    }

    private static List<Expected> ExpectedHeld(string id, Vector3 offset)
    {
        List<Expected> expected = [];
        Matrix4 place = Matrix4.CreateScale(HeldItemScale.Resolve(id)) * Matrix4.CreateTranslation(offset);
        foreach (WeaponPart part in WeaponMeshCatalog.Resolve(id).Parts)
        {
            EquipmentSurface surface = EquipmentSurface.For(part.Material);
            Vector4 colour = WeaponMeshCatalog.BaseColor(part.Material);
            Vector3 glow = WeaponMeshCatalog.Emissive(part.Material);
            foreach (StaticWorldVertex v in EquipmentShapeLibrary.Build(part.Shape).Vertices)
            {
                expected.Add(new Expected(
                    Vector3.TransformPosition(v.Position, part.ToMatrix() * place),
                    -1,
                    Bytes(colour.X, colour.Y, colour.Z, 1f),
                    Bytes(1f, surface.Roughness, surface.Metallic, surface.AccentMix),
                    Bytes(glow.X, glow.Y, glow.Z, 1f)));
            }
        }

        return expected;
    }

    private static List<Expected> ExpectedWorn(ArmourModel model)
    {
        (string Socket, float Side, float Offset)[] sides = model.Mount switch
        {
            ArmourMount.Head => [(HumanJoints.OldHead, 1f, 0f)],
            ArmourMount.Arms => [(HumanJoints.OldArmL, 1f, 0.2f), (HumanJoints.OldArmR, -1f, 0.2f)],
            ArmourMount.Legs => [(HumanJoints.OldLegL, 1f, 0f), (HumanJoints.OldLegR, -1f, 0f)],
            ArmourMount.Feet => [(HumanJoints.OldFootL, 1f, 0f), (HumanJoints.OldFootR, -1f, 0f)],
            _ => [(HumanJoints.OldTorso, 1f, 0f)],
        };

        List<Expected> expected = [];
        foreach (ArmourPart part in model.Parts)
        {
            EquipmentSurface surface = EquipmentSurface.For(part.Material);
            Vector4 colour = ArmourMeshCatalog.BaseColor(part.Material);
            Vector3 glow = ArmourMeshCatalog.Emissive(part.Material);
            foreach ((string name, float side, float offset) in sides)
            {
                HumanSocket socket = HumanJoints.Sockets[HumanJoints.SocketIndexOf(name)];
                Matrix4 place = part.ToMatrix() * WornArmourRenderer.CreateSideAttach(side, offset) * socket.Local *
                    Matrix4.CreateTranslation(HumanJoints.RestPositions[socket.Joint]);
                int joint = HumanJoints.IndexOf(Bound(model.Mount, Vector3.TransformPosition(Vector3.Zero, place).Y, side));
                foreach (StaticWorldVertex v in EquipmentShapeLibrary.Build(part.Shape).Vertices)
                {
                    expected.Add(new Expected(
                        Vector3.TransformPosition(v.Position, place),
                        joint,
                        Bytes(colour.X, colour.Y, colour.Z, 1f),
                        Bytes(1f, surface.Roughness, surface.Metallic, surface.AccentMix),
                        Bytes(glow.X, glow.Y, glow.Z, 1f)));
                }
            }
        }

        return expected;
    }

    // The table of the design: which joint a part takes, by the height of its centre at rest.
    private static string Bound(ArmourMount mount, float height, float side)
    {
        string s = side > 0f ? "-l" : "-r";
        float Rest(string joint) => HumanJoints.RestPositions[HumanJoints.IndexOf(joint)].Y;
        return mount switch
        {
            ArmourMount.Head => "head",
            ArmourMount.Torso => height > 1.5f ? "spine2" : "pelvis",
            ArmourMount.Arms => height > Rest("forearm-l") ? "upperarm" + s : height >= Rest("hand-l") ? "forearm" + s : "hand" + s,
            ArmourMount.Legs => height > Rest("shin-l") ? "thigh" + s : "shin" + s,
            ArmourMount.Feet => height > Rest("foot-l") ? "shin" + s : "foot" + s,
            _ => "spine2",
        };
    }

    // The share of the triangles of one side whose winding agrees with their normals.
    private static float OutwardShare(Mesh mesh, string side)
    {
        int all = 0;
        int outward = 0;
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            AnimatedModelData.Vertex a = mesh.Vertices[mesh.Indices[i]];
            AnimatedModelData.Vertex b = mesh.Vertices[mesh.Indices[i + 1]];
            AnimatedModelData.Vertex c = mesh.Vertices[mesh.Indices[i + 2]];
            if (!JointName(a).EndsWith(side, StringComparison.Ordinal))
            {
                continue;
            }

            all++;
            if (Vector3.Dot(Vector3.Cross(b.Position - a.Position, c.Position - a.Position), a.Normal + b.Normal + c.Normal) >= 0f)
            {
                outward++;
            }
        }

        return all == 0 ? 0f : (float)outward / all;
    }

    private readonly record struct Expected(Vector3 Position, int Joint, int Colour, int Surface, int Glow);

    // Points to be found once each, within the tolerance.
    private sealed class PointSet
    {
        private readonly Dictionary<(int, int, int), List<(Vector3 Position, int Tag)>> _cells = [];

        public PointSet(IEnumerable<(Vector3 Position, int Tag)> points)
        {
            foreach ((Vector3 position, int tag) in points)
            {
                (int, int, int) cell = Cell(position);
                if (!_cells.TryGetValue(cell, out List<(Vector3, int)>? list))
                {
                    _cells[cell] = list = [];
                }

                list.Add((position, tag));
            }
        }

        public bool Take(Vector3 position, int tag) => Take(position, found => found == tag);

        public bool Take(Vector3 position, Func<int, bool> accepts)
        {
            (int x, int y, int z) = Cell(position);
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (!_cells.TryGetValue((x + dx, y + dy, z + dz), out List<(Vector3 Position, int Tag)>? list))
                        {
                            continue;
                        }

                        for (int i = 0; i < list.Count; i++)
                        {
                            if ((list[i].Position - position).Length <= Tolerance && accepts(list[i].Tag))
                            {
                                list.RemoveAt(i);
                                return true;
                            }
                        }
                    }
                }
            }

            return false;
        }

        private static (int, int, int) Cell(Vector3 p) =>
            ((int)MathF.Floor(p.X * 1000f), (int)MathF.Floor(p.Y * 1000f), (int)MathF.Floor(p.Z * 1000f));
    }
}

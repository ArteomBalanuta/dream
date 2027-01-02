using OpenTK.Mathematics;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Models;
using Dream.Rendering.World;
using Dream.Simulation.Inventory;

namespace Dream.Rendering.Outfit;

// Turns the part model of an item, or plain shapes for the body, into one mesh. No GL; any thread.
//
// A worn part is placed as the old renderer places it, inside the old body part's frame, which the old-* socket
// lays into the new rest pose, and is bound whole to the one joint its centre lies at. A held item stays in its
// own frame. Each material is a block of texels in the textures, and a part's UV is the middle of its block, so
// the item tint, the hit flash and the light reach a stand-in by the path of a new model.
internal static class StandInBuilder
{
    // Texels of one material's block along each side; textures are square and a power of two.
    private const int Block = 4;

    // Held items: scale of HeldItemScale and PartsOffset are worked in, so the socket is all the renderer adds.
    internal static (AnimatedModelData.Vertex[] Vertices, int[] Indices, DecodedTexture BaseColour, DecodedTexture Surface, DecodedTexture? Glow, bool Skinned) Build(EquipmentItem item) =>
        Build(item, EquipmentShapeLibrary.Build);

    // The shapes are a parameter so that a part that cannot be built can be tried.
    internal static (AnimatedModelData.Vertex[] Vertices, int[] Indices, DecodedTexture BaseColour, DecodedTexture Surface, DecodedTexture? Glow, bool Skinned) Build(
        EquipmentItem item, Func<EquipmentShape, StaticWorldChunkMesh> shapes) =>
        Build(item, shapes, out _);

    // fault is what kept the part model from being built, when the box of the slot is given for it.
    internal static (AnimatedModelData.Vertex[] Vertices, int[] Indices, DecodedTexture BaseColour, DecodedTexture Surface, DecodedTexture? Glow, bool Skinned) Build(
        EquipmentItem item, Func<EquipmentShape, StaticWorldChunkMesh> shapes, out Exception? fault)
    {
        fault = null;
        bool held = item.Slot is EquipmentSlot.MainHand or EquipmentSlot.OffHand;
        try
        {
            MeshBuilder mesh = new(shapes);
            if (held)
            {
                AppendHeld(mesh, item);
                return mesh.ToMesh(skinned: false);
            }

            if (ArmourMeshCatalog.Resolve(item.PartsId) is { } model)
            {
                foreach (ArmourPart part in model.Parts)
                {
                    AppendWorn(mesh, model.Mount, part);
                }

                return mesh.ToMesh(skinned: true);
            }
        }
        catch (Exception ex)
        {
            // Nothing is invisible: a part model that cannot be built gives the box of its slot.
            fault = ex;
        }

        return PlainBox(item, held);
    }

    // The body that stands in for a model that cannot be loaded: plain shapes between the joints at rest.
    internal static (AnimatedModelData.Vertex[] Vertices, int[] Indices, DecodedTexture BaseColour, DecodedTexture Surface, DecodedTexture? Glow, bool Skinned) Mannequin()
    {
        MeshBuilder mesh = new(EquipmentShapeLibrary.Build);
        Paint paint = new(new Vector4(0.17f, 0.162f, 0.145f, 1f), Vector3.Zero, new EquipmentSurface(0f, 0.9f, 0f, 0f));

        Limb(HumanJoints.Pelvis, HumanJoints.Spine1, 0.34f, 0.22f);
        Limb(HumanJoints.Spine1, HumanJoints.Spine2, 0.34f, 0.22f);
        Limb(HumanJoints.Spine2, HumanJoints.Neck, 0.46f, 0.26f);
        Limb(HumanJoints.Neck, HumanJoints.Head, 0.14f, 0.14f);
        Blob(HumanJoints.Head, Rest(HumanJoints.Head) + new Vector3(0f, 0.2f, 0f), new Vector3(0.34f, 0.44f, 0.34f));

        foreach (string side in new[] { "-l", "-r" })
        {
            Limb("upperarm" + side, "forearm" + side, 0.15f, 0.15f);
            Limb("forearm" + side, "hand" + side, 0.12f, 0.12f);
            Limb("hand" + side, "fingers" + side, 0.1f, 0.1f);
            Limb("thigh" + side, "shin" + side, 0.2f, 0.2f);
            Limb("shin" + side, "foot" + side, 0.15f, 0.15f);

            // The sole lies on the ground, from the heel to past the toe joint.
            Vector3 ankle = Rest("foot" + side);
            Vector3 toe = Rest("toe" + side);
            Blob("foot" + side, new Vector3((ankle.X + toe.X) * 0.5f, 0.085f, 0.06f), new Vector3(0.17f, 0.17f, 0.34f));
        }

        return mesh.ToMesh(skinned: true);

        static Vector3 Rest(string joint) => HumanJoints.RestPositions[HumanJoints.IndexOf(joint)];

        // A column from one joint to the next, moved by the first.
        void Limb(string from, string to, float width, float depth)
        {
            Vector3 a = Rest(from);
            Vector3 b = Rest(to);
            Vector3 along = b - a;
            Matrix4 place = Matrix4.CreateScale(width, along.Length, depth) *
                Matrix4.CreateFromQuaternion(Turn(Vector3.UnitY, Vector3.Normalize(along))) *
                Matrix4.CreateTranslation((a + b) * 0.5f);
            mesh.Append(EquipmentShape.Shaft, place, HumanJoints.IndexOf(from), paint);
        }

        void Blob(string joint, Vector3 centre, Vector3 size) =>
            mesh.Append(
                EquipmentShape.BevelBox, Matrix4.CreateScale(size) * Matrix4.CreateTranslation(centre), HumanJoints.IndexOf(joint), paint);
    }

    // The shortest turn that takes one unit direction to another.
    private static Quaternion Turn(Vector3 from, Vector3 to)
    {
        float cos = Vector3.Dot(from, to);
        Vector3 axis = Vector3.Cross(from, to);
        if (axis.LengthSquared < 1e-12f)
        {
            return cos > 0f ? Quaternion.Identity : Quaternion.FromAxisAngle(Vector3.UnitX, MathHelper.Pi);
        }

        return Quaternion.FromAxisAngle(Vector3.Normalize(axis), MathF.Acos(Math.Clamp(cos, -1f, 1f)));
    }

    private static void AppendHeld(MeshBuilder mesh, EquipmentItem item)
    {
        Matrix4 place = Matrix4.CreateScale(HeldItemScale.Resolve(item.PartsId)) * Matrix4.CreateTranslation(item.PartsOffset);
        foreach (WeaponPart part in WeaponMeshCatalog.Resolve(item.PartsId).Parts)
        {
            Paint paint = new(
                WeaponMeshCatalog.BaseColor(part.Material),
                WeaponMeshCatalog.Emissive(part.Material),
                EquipmentSurface.For(part.Material));
            mesh.Append(part.Shape, part.ToMatrix() * place, joint: -1, paint);
        }
    }

    // One part, or the part and its mirror image for what is worn on both sides.
    private static void AppendWorn(MeshBuilder mesh, ArmourMount mount, ArmourPart part)
    {
        Paint paint = new(
            ArmourMeshCatalog.BaseColor(part.Material),
            ArmourMeshCatalog.Emissive(part.Material),
            EquipmentSurface.For(part.Material));

        switch (mount)
        {
            case ArmourMount.Arms:
                Side(HumanJoints.OldArmL, 1f, WornArmourRenderer.ArmOffsetX);
                Side(HumanJoints.OldArmR, -1f, WornArmourRenderer.ArmOffsetX);
                break;
            case ArmourMount.Legs:
                Side(HumanJoints.OldLegL, 1f, 0f);
                Side(HumanJoints.OldLegR, -1f, 0f);
                break;
            case ArmourMount.Feet:
                Side(HumanJoints.OldFootL, 1f, 0f);
                Side(HumanJoints.OldFootR, -1f, 0f);
                break;
            case ArmourMount.Head:
                Side(HumanJoints.OldHead, 1f, 0f);
                break;
            default:
                Side(HumanJoints.OldTorso, 1f, 0f);
                break;
        }

        void Side(string socketName, float side, float offsetX)
        {
            HumanSocket socket = HumanJoints.Sockets[HumanJoints.SocketIndexOf(socketName)];
            Matrix4 place = part.ToMatrix() * WornArmourRenderer.CreateSideAttach(side, offsetX) * socket.Local *
                Matrix4.CreateTranslation(HumanJoints.RestPositions[socket.Joint]);
            float height = Vector3.TransformPosition(Vector3.Zero, place).Y;
            mesh.Append(part.Shape, place, HumanJoints.IndexOf(JointFor(mount, height, side > 0f ? "-l" : "-r")), paint);
        }
    }

    // The joint a part is bound to, by the height of its centre at rest.
    private static string JointFor(ArmourMount mount, float height, string side)
    {
        static float Rest(string joint) => HumanJoints.RestPositions[HumanJoints.IndexOf(joint)].Y;

        return mount switch
        {
            ArmourMount.Head => HumanJoints.Head,
            ArmourMount.Torso => height > 1.5f ? HumanJoints.Spine2 : HumanJoints.Pelvis,
            ArmourMount.Arms => height > Rest(HumanJoints.ForearmL) ? "upperarm" + side
                : height >= Rest(HumanJoints.HandL) ? "forearm" + side
                : "hand" + side,
            ArmourMount.Legs => height > Rest(HumanJoints.ShinL) ? "thigh" + side : "shin" + side,
            ArmourMount.Feet => height > Rest(HumanJoints.FootL) ? "shin" + side : "foot" + side,
            _ => HumanJoints.Spine2,
        };
    }

    // A leather box about the size of what belongs in the slot, from constants alone.
    private static (AnimatedModelData.Vertex[], int[], DecodedTexture, DecodedTexture, DecodedTexture?, bool) PlainBox(
        EquipmentItem item, bool held)
    {
        MeshBuilder mesh = new(EquipmentShapeLibrary.Build);
        ArmourMaterial material = ArmourMaterial.Leather;
        if (held)
        {
            Paint paint = new(ArmourMeshCatalog.BaseColor(material), Vector3.Zero, EquipmentSurface.For(material));
            Matrix4 place = Matrix4.CreateScale(0.1f, 0.8f, 0.1f) * Matrix4.CreateTranslation(new Vector3(0f, 0.3f, 0f) + item.PartsOffset);
            mesh.Append(EquipmentShape.Box, place, joint: -1, paint);
            return mesh.ToMesh(skinned: false);
        }

        // Centre and size in the frame of the old body part.
        (ArmourMount mount, Vector3 centre, Vector3 size) = item.Slot switch
        {
            EquipmentSlot.Head => (ArmourMount.Head, new Vector3(0f, 0.22f, 0f), new Vector3(0.32f, 0.44f, 0.32f)),
            EquipmentSlot.Hands => (ArmourMount.Arms, new Vector3(0f, -0.95f, 0f), new Vector3(0.16f, 0.22f, 0.16f)),
            EquipmentSlot.Legs => (ArmourMount.Legs, new Vector3(0f, -0.3f, 0f), new Vector3(0.22f, 0.5f, 0.22f)),
            EquipmentSlot.Feet => (ArmourMount.Feet, new Vector3(0f, -1.2f, 0.04f), new Vector3(0.22f, 0.18f, 0.32f)),
            EquipmentSlot.Back => (ArmourMount.Back, new Vector3(0f, 0.4f, -0.2f), new Vector3(0.5f, 0.8f, 0.06f)),
            EquipmentSlot.Companion => (ArmourMount.Companion, new Vector3(0.42f, 0.95f, -0.1f), new Vector3(0.14f, 0.14f, 0.14f)),
            _ => (ArmourMount.Torso, new Vector3(0f, 0.55f, 0f), new Vector3(0.46f, 0.6f, 0.3f)),
        };
        AppendWorn(mesh, mount, new ArmourPart(centre, size, material));
        return mesh.ToMesh(skinned: true);
    }

    // What a material puts into the textures.
    private readonly record struct Paint(Vector4 Colour, Vector3 Glow, EquipmentSurface Surface);

    private sealed class MeshBuilder(Func<EquipmentShape, StaticWorldChunkMesh> shapes)
    {
        private readonly List<AnimatedModelData.Vertex> _vertices = [];
        private readonly List<int> _indices = [];
        private readonly List<Paint> _paints = [];

        // The index into _paints of each vertex; UVs are known only when all materials are.
        private readonly List<int> _paintOfVertex = [];

        // A joint below zero leaves the vertex unbound.
        public void Append(EquipmentShape shape, Matrix4 place, int joint, Paint paint)
        {
            int index = _paints.IndexOf(paint);
            if (index < 0)
            {
                index = _paints.Count;
                _paints.Add(paint);
            }

            StaticWorldChunkMesh source = shapes(shape);
            int first = _vertices.Count;
            Matrix3 linear = new(place);
            Matrix3 normals = Matrix3.Transpose(linear.Inverted());
            foreach (StaticWorldVertex vertex in source.Vertices)
            {
                _vertices.Add(new AnimatedModelData.Vertex
                {
                    Position = Vector3.TransformPosition(vertex.Position, place),
                    Normal = Vector3.Normalize(vertex.Normal * normals),
                    Joints = joint < 0 ? Vector4.Zero : new Vector4(joint, 0f, 0f, 0f),
                    Weights = joint < 0 ? Vector4.Zero : new Vector4(1f, 0f, 0f, 0f),
                });
                _paintOfVertex.Add(index);
            }

            // A mirrored part turns its triangles round, so they still face outward.
            bool mirrored = linear.Determinant < 0f;
            IReadOnlyList<uint> indices = source.Indices;
            for (int i = 0; i < indices.Count; i += 3)
            {
                _indices.Add(first + (int)indices[i]);
                _indices.Add(first + (int)indices[mirrored ? i + 2 : i + 1]);
                _indices.Add(first + (int)indices[mirrored ? i + 1 : i + 2]);
            }
        }

        public (AnimatedModelData.Vertex[], int[], DecodedTexture, DecodedTexture, DecodedTexture?, bool) ToMesh(bool skinned)
        {
            int blocks = 1;
            while (blocks * blocks < _paints.Count)
            {
                blocks *= 2;
            }

            AnimatedModelData.Vertex[] vertices = [.. _vertices];
            for (int i = 0; i < vertices.Length; i++)
            {
                int paint = _paintOfVertex[i];
                vertices[i].TexCoord0 = new Vector2((paint % blocks) + 0.5f, (paint / blocks) + 0.5f) / blocks;
            }

            DecodedTexture colour = Texture(blocks, paint => paint.Colour);
            DecodedTexture surface = Texture(
                blocks, paint => new Vector4(1f, paint.Surface.Roughness, paint.Surface.Metallic, paint.Surface.AccentMix));
            DecodedTexture? glow = _paints.Exists(paint => paint.Glow != Vector3.Zero)
                ? Texture(blocks, paint => new Vector4(paint.Glow, 1f))
                : null;
            return (vertices, [.. _indices], colour, surface, glow, skinned);
        }

        private DecodedTexture Texture(int blocks, Func<Paint, Vector4> value)
        {
            int size = blocks * Block;
            byte[] rgba = new byte[4 * size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int paint = ((y / Block) * blocks) + (x / Block);
                    if (paint >= _paints.Count)
                    {
                        continue;
                    }

                    Vector4 texel = value(_paints[paint]);
                    int at = 4 * ((y * size) + x);
                    for (int channel = 0; channel < 4; channel++)
                    {
                        rgba[at + channel] = (byte)Math.Clamp(MathF.Round(texel[channel] * 255f), 0f, 255f);
                    }
                }
            }

            return new DecodedTexture(size, size, rgba);
        }
    }
}

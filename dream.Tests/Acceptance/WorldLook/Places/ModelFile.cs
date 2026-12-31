using System.Numerics;
using SharpGLTF.Schema2;
using SixLabors.ImageSharp.PixelFormats;

namespace Dream.Tests.Acceptance.WorldLook.Places;

// The triangles of a shipped model with their painted colour, read from the file without a graphics context.
internal static class ModelFile
{
    // Corners in the model's own space; Colour takes the weights of B and C and gives the paint at that point.
    internal sealed record Triangle(Vector3 A, Vector3 B, Vector3 C, Func<float, float, Vector3> Colour)
    {
        public float Area => Vector3.Cross(B - A, C - A).Length() * 0.5f;

        // Zero for a triangle without area.
        public Vector3 Normal
        {
            get
            {
                Vector3 cross = Vector3.Cross(B - A, C - A);
                float length = cross.Length();
                return length < 1e-9f ? Vector3.Zero : cross / length;
            }
        }

        public Vector3 At(float u, float v) => A + ((B - A) * u) + ((C - A) * v);
    }

    public static List<Triangle> Load(string path)
    {
        ModelRoot model = ModelRoot.Load(path);
        Dictionary<int, SixLabors.ImageSharp.Image<Rgba32>> images = [];
        List<Triangle> triangles = [];
        foreach (Node node in model.LogicalNodes)
        {
            if (node.Mesh == null)
            {
                continue;
            }

            Matrix4x4 world = node.WorldMatrix;
            foreach (MeshPrimitive primitive in node.Mesh.Primitives)
            {
                IList<Vector3> positions = primitive.GetVertexAccessor("POSITION").AsVector3Array();
                IList<Vector2>? uvs = primitive.GetVertexAccessor("TEXCOORD_0")?.AsVector2Array();
                IList<Vector4>? colours = primitive.GetVertexAccessor("COLOR_0")?.AsColorArray();
                MaterialChannel? channel = primitive.Material?.FindChannel("BaseColor");
                Vector4 factor = channel?.Color ?? Vector4.One;
                SixLabors.ImageSharp.Image<Rgba32>? image = null;
                if (channel?.Texture?.PrimaryImage is { } source && uvs != null
                    && !images.TryGetValue(source.LogicalIndex, out image))
                {
                    image = SixLabors.ImageSharp.Image.Load<Rgba32>(source.Content.Content.ToArray());
                    images[source.LogicalIndex] = image;
                }

                foreach ((int a, int b, int c) in primitive.GetTriangleIndices())
                {
                    SixLabors.ImageSharp.Image<Rgba32>? paint = channel?.Texture == null ? null : image;
                    triangles.Add(new Triangle(
                        Vector3.Transform(positions[a], world),
                        Vector3.Transform(positions[b], world),
                        Vector3.Transform(positions[c], world),
                        (u, v) =>
                        {
                            Vector4 colour = factor;
                            if (colours != null)
                            {
                                colour *= colours[a] + ((colours[b] - colours[a]) * u) + ((colours[c] - colours[a]) * v);
                            }

                            if (paint != null)
                            {
                                Vector2 uv = uvs![a] + ((uvs[b] - uvs[a]) * u) + ((uvs[c] - uvs[a]) * v);
                                int x = Math.Clamp((int)((uv.X - MathF.Floor(uv.X)) * paint.Width), 0, paint.Width - 1);
                                int y = Math.Clamp((int)((uv.Y - MathF.Floor(uv.Y)) * paint.Height), 0, paint.Height - 1);
                                Rgba32 texel = paint[x, y];
                                colour *= new Vector4(texel.R, texel.G, texel.B, texel.A) / 255f;
                            }

                            return new Vector3(colour.X, colour.Y, colour.Z);
                        }));
                }
            }
        }

        return triangles;
    }

    // The paint of the whole surface, each part by its area.
    public static Vector3 MeanColour(IEnumerable<Triangle> triangles)
    {
        Vector3 sum = Vector3.Zero;
        float area = 0f;
        foreach (Triangle t in triangles)
        {
            Vector3 colour = (t.Colour(1f / 3f, 1f / 3f) + t.Colour(0.6f, 0.2f) + t.Colour(0.2f, 0.6f) + t.Colour(0.2f, 0.2f)) / 4f;
            sum += colour * t.Area;
            area += t.Area;
        }

        return area > 0f ? sum / area : Vector3.Zero;
    }
}

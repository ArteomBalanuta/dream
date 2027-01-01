using System.Numerics;
using SharpGLTF.Schema2;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;
using Image = SixLabors.ImageSharp.Image;

namespace Dream.Tests.Acceptance.WorldLook.Models;

// A surface as the game samples it: the base colour texture (texel bytes are linear albedo here, as the models are
// encoded), the material's factor and whether alpha below the cutoff is discarded. Texels is null without a texture.
internal sealed record ModelSurface(int Width, int Height, Rgba32[]? Texels, Vector3 Factor, bool Cutout, float Cutoff)
{
    public static ModelSurface Flat(int size = 256) => Painted(size, (_, _) => new Rgba32(120, 100, 80, 255), cutout: false);

    public static ModelSurface Painted(int size, Func<int, int, Rgba32> texel, bool cutout, float factor = 1f)
    {
        var texels = new Rgba32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                texels[(y * size) + x] = texel(x, y);
            }
        }

        return new ModelSurface(size, size, texels, new Vector3(factor), cutout, 0.5f);
    }

    public Rgba32 Sample(Vector2 uv)
    {
        if (Texels == null)
        {
            return new Rgba32(255, 255, 255, 255);
        }

        int x = Math.Clamp((int)((uv.X - MathF.Floor(uv.X)) * Width), 0, Width - 1);
        int y = Math.Clamp((int)((uv.Y - MathF.Floor(uv.Y)) * Height), 0, Height - 1);
        return Texels[(y * Width) + x];
    }
}

// One triangle in model space (metres, +y up, a house's front is +z). Normal is the outward unit normal.
internal readonly record struct ModelFace(
    Vector3 A, Vector3 B, Vector3 C, Vector2 UvA, Vector2 UvB, Vector2 UvC, Vector3 Normal, ModelSurface Surface)
{
    public float Area => Vector3.Cross(B - A, C - A).Length() / 2f;

    public Vector3 Centre => (A + B + C) / 3f;
}

// A model as a list of triangles: read from a shipped file, or built in a test as a good or bad example.
internal sealed class ModelSoup(string name)
{
    public string Name { get; } = name;

    public List<ModelFace> Faces { get; } = [];

    public static ModelSoup Load(string path)
    {
        var soup = new ModelSoup(Path.GetFileNameWithoutExtension(path));
        ModelRoot root = ModelRoot.Load(path);
        var surfaces = new Dictionary<int, ModelSurface>();
        foreach (Node node in root.LogicalNodes.Where(n => n.Mesh != null))
        {
            Matrix4x4 world = node.WorldMatrix;
            foreach (MeshPrimitive primitive in node.Mesh.Primitives)
            {
                var positions = primitive.GetVertexAccessor("POSITION").AsVector3Array();
                var normals = primitive.GetVertexAccessor("NORMAL")?.AsVector3Array();
                var uvs = primitive.GetVertexAccessor("TEXCOORD_0")?.AsVector2Array();
                ModelSurface surface = SurfaceOf(primitive.Material, surfaces);
                foreach ((int a, int b, int c) in primitive.GetTriangleIndices())
                {
                    Vector3 pa = Vector3.Transform(positions[a], world);
                    Vector3 pb = Vector3.Transform(positions[b], world);
                    Vector3 pc = Vector3.Transform(positions[c], world);
                    Vector3 normal = normals == null
                        ? Vector3.Cross(pb - pa, pc - pa)
                        : Vector3.TransformNormal(normals[a] + normals[b] + normals[c], world);
                    soup.Faces.Add(new ModelFace(
                        pa, pb, pc, uvs?[a] ?? default, uvs?[b] ?? default, uvs?[c] ?? default, Unit(normal), surface));
                }
            }
        }

        return soup;
    }

    // A box standing where it is put, its six sides unwrapped with the given texels per metre along u and v.
    public ModelSoup Box(Vector3 min, Vector3 max, ModelSurface? surface = null, float texelsU = 64f, float texelsV = 64f)
    {
        surface ??= ModelSurface.Flat();
        Vector3 s = max - min;
        Side(new(min.X, min.Y, max.Z), new(s.X, 0, 0), new(0, s.Y, 0), surface, texelsU, texelsV);
        Side(new(max.X, min.Y, min.Z), new(-s.X, 0, 0), new(0, s.Y, 0), surface, texelsU, texelsV);
        Side(new(max.X, min.Y, max.Z), new(0, 0, -s.Z), new(0, s.Y, 0), surface, texelsU, texelsV);
        Side(new(min.X, min.Y, min.Z), new(0, 0, s.Z), new(0, s.Y, 0), surface, texelsU, texelsV);
        Side(new(min.X, max.Y, max.Z), new(s.X, 0, 0), new(0, 0, -s.Z), surface, texelsU, texelsV);
        Side(new(min.X, min.Y, min.Z), new(s.X, 0, 0), new(0, 0, s.Z), surface, texelsU, texelsV);
        return this;
    }

    // A rectangle from a corner along two edges; its normal is right x up. The texels per metre hold along each edge.
    public ModelSoup Side(Vector3 corner, Vector3 right, Vector3 up, ModelSurface surface, float texelsU = 64f, float texelsV = 64f)
    {
        float u = right.Length() * texelsU / surface.Width;
        float v = up.Length() * texelsV / surface.Height;
        Vector3 normal = Unit(Vector3.Cross(right, up));
        Faces.Add(new ModelFace(corner, corner + right, corner + right + up, new(0, v), new(u, v), new(u, 0), normal, surface));
        Faces.Add(new ModelFace(corner, corner + right + up, corner + up, new(0, v), new(u, 0), new(0, 0), normal, surface));
        return this;
    }

    private static Vector3 Unit(Vector3 v) => v.LengthSquared() > 0 ? Vector3.Normalize(v) : Vector3.UnitY;

    private static ModelSurface SurfaceOf(Material? material, Dictionary<int, ModelSurface> cache)
    {
        if (material == null)
        {
            return new ModelSurface(1, 1, null, Vector3.One, false, 0f);
        }

        if (cache.TryGetValue(material.LogicalIndex, out ModelSurface? known))
        {
            return known;
        }

        MaterialChannel? channel = material.FindChannel("BaseColor");
        Vector4 colour = channel?.Color ?? Vector4.One;
        var factor = new Vector3(colour.X, colour.Y, colour.Z);
        bool cutout = material.Alpha != SharpGLTF.Schema2.AlphaMode.OPAQUE;
        float cutoff = material.AlphaCutoff;
        Texture? texture = channel?.Texture;
        ModelSurface surface;
        if (texture?.PrimaryImage == null)
        {
            surface = new ModelSurface(1, 1, null, factor, cutout, cutoff);
        }
        else
        {
            using var image = Image.Load<Rgba32>(texture.PrimaryImage.Content.Content.ToArray());
            var texels = new Rgba32[image.Width * image.Height];
            image.CopyPixelDataTo(texels);
            surface = new ModelSurface(image.Width, image.Height, texels, factor, cutout, cutoff);
        }

        cache[material.LogicalIndex] = surface;
        return surface;
    }
}

// The models that ship, by folder under dream/animations.
internal static class ShippedModels
{
    public static readonly string[] Houses = ["cottage", "hovel", "inn"];

    // The props built of wood throughout.
    public static readonly string[] TimberProps = ["fence", "fence_broken", "cart", "crates", "woodpile", "signpost"];

    public static List<ModelSoup> Load(string id, string folder, IEnumerable<string>? names = null)
    {
        string root = Path.Combine([Dream.Tests.Integration.RepoRoot.Find(), "dream", "animations", .. folder.Split('/')]);
        Assert.True(Directory.Exists(root), $"{id}: looked for the folder dream/animations/{folder}, found none");
        string[] files = names == null
            ? Directory.GetFiles(root, "*.glb")
            : names.Select(n => Path.Combine(root, n + ".glb")).ToArray();
        Assert.True(files.Length > 0, $"{id}: looked for models in dream/animations/{folder}, found 0");
        foreach (string file in files)
        {
            Assert.True(File.Exists(file), $"{id}: looked for the model {Path.GetFileName(file)} in dream/animations/{folder}, found none");
        }

        List<ModelSoup> models = files.Order(StringComparer.Ordinal).Select(ModelSoup.Load).ToList();
        foreach (ModelSoup model in models)
        {
            Assert.True(model.Faces.Count > 0, $"{id}: looked for triangles in {model.Name}, found 0");
        }

        return models;
    }
}

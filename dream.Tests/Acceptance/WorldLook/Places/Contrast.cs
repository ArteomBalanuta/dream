using Dream.Rendering.Lighting;
using Dream.Rendering.Look;
using Dream.Rendering.World;
using Dream.Simulation.World.Geometry;
using OpenTK.Mathematics;
using SixLabors.ImageSharp.PixelFormats;

namespace Dream.Tests.Acceptance.WorldLook.Places;

// Can a figure be told from the ground: the ratio of the brighter to the darker of the two.
internal static class Contrast
{
    // "A contrast of at least 1.2": the requirements (REQ-007, R015). Read as the plain ratio of brightness, the more
    // lenient reading beside the ratio with a flare term.
    public const float Bar = 1.2f;

    public static float Ratio(float a, float b) => MathF.Max(a, b) / MathF.Max(MathF.Min(a, b), 1e-4f);

    public static bool Tells(float figure, float ground) => Ratio(figure, ground) >= Bar;

    // The brightness of level ground of this material: its shipped tile under the frame's light (the terms of
    // dream/shaders/lighting.glsl).
    public static float Ground(FrameLighting light, GeometryMaterialId material)
    {
        string path = StaticTerrainMaterialCatalog.Resolve(material, StaticTerrainMaterialRole.Top).TexturePath;
        using SixLabors.ImageSharp.Image<Rgb24> image = SixLabors.ImageSharp.Image.Load<Rgb24>(path);
        Vector3 sum = Vector3.Zero;
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                Rgb24 p = image[x, y];
                sum += new Vector3(p.R, p.G, p.B) / 255f;
            }
        }

        Vector3 albedo = sum / (image.Width * image.Height);
        Vector3 lit = albedo * (Ambient(light, Vector3.UnitY) + Direct(light, Vector3.UnitY)) * light.Params.X;
        return Shot.Luma(lit);
    }

    // The brightness of an upright figure as the camera sees it: its two facing sides and its top, each by how much of
    // it the camera sees. Ambient scale, 0.75 of the direct light and the floor are those of enemyFragment.glsl; the
    // figure's own light is the shipped one, added to the direct light as pointLights.glsl does.
    public static float Figure(FrameLighting light, Vector3 albedo, Vector3 towardCamera)
    {
        Vector3 sum = Vector3.Zero;
        float weight = 0f;
        Vector3 own = FigureLight.For(albedo) * light.Params.W;
        foreach (Vector3 normal in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
        {
            float seen = MathF.Max(Vector3.Dot(normal, towardCamera), 0f);
            Vector3 lit = albedo * ((Ambient(light, normal) * light.Params.Z) + ((Direct(light, normal) + (own * FigureLight.FromAbove(normal))) * 0.75f));
            sum += Vector3.ComponentMax(lit, albedo * light.Params.Y) * seen;
            weight += seen;
        }

        return Shot.Luma(sum / weight * light.Params.X);
    }

    private static Vector3 Ambient(FrameLighting light, Vector3 n) =>
        Vector3.Lerp(light.AmbientGround.Xyz, light.AmbientSky.Xyz, (n.Y * 0.5f) + 0.5f);

    private static Vector3 Direct(FrameLighting light, Vector3 n) =>
        (light.SunColor.Xyz * (MathF.Max(Vector3.Dot(n, light.SunDirection.Xyz), 0f) * light.SunDirection.W))
        + (light.MoonColor.Xyz * (MathF.Max(Vector3.Dot(n, light.MoonDirection.Xyz), 0f) * light.MoonDirection.W));

    // Paint of a model, tinted as the enemy of this look is.
    public static Vector3 Paint(string modelPath, Vector3 tint)
    {
        System.Numerics.Vector3 mean = ModelFile.MeanColour(ModelFile.Load(modelPath));
        return new Vector3(mean.X, mean.Y, mean.Z) * Vector3.ComponentMax(Vector3.One + tint, Vector3.Zero);
    }
}

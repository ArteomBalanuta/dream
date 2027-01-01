using Dream.Rendering.Lighting;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.WorldLook.Sun;

// The light a surface gets from a frame's lighting, as albedo 1 would show it: dreamAmbient and dreamDirect of
// lighting.glsl, and for a figure the actor terms of enemyFragment.glsl. Point lights, clouds and shadows are left out.
internal static class SurfaceLight
{
    // ActorDirectScale of enemyFragment.glsl at the base. That file is not one a slice of this system changes.
    private const float ActorDirectScale = 0.75f;

    public static float Luma(Vector3 rgb) => Shot.Luma(rgb);

    public static Vector3 Ambient(in FrameLighting light, Vector3 normal) =>
        Vector3.Lerp(light.AmbientGround.Xyz, light.AmbientSky.Xyz, (normal.Y * 0.5f) + 0.5f);

    public static Vector3 Sunlight(in FrameLighting light, Vector3 normal) =>
        MathF.Max(Vector3.Dot(normal, light.SunDirection.Xyz), 0f) * light.SunDirection.W * light.SunColor.Xyz;

    public static Vector3 Moonlight(in FrameLighting light, Vector3 normal) =>
        MathF.Max(Vector3.Dot(normal, light.MoonDirection.Xyz), 0f) * light.MoonDirection.W * light.MoonColor.Xyz;

    // Ground, walls and other parts of the world.
    public static Vector3 World(in FrameLighting light, Vector3 normal) =>
        (Ambient(light, normal) + Sunlight(light, normal) + Moonlight(light, normal)) * light.Params.X;

    // Players and enemies: scaled ambient and direct light, never below the floor.
    public static Vector3 Figure(in FrameLighting light, Vector3 normal) =>
        Figure(light, normal, Sunlight(light, normal) + Moonlight(light, normal));

    // What the sun adds to what the frame shows on a figure: nothing while the floor still holds it up.
    public static Vector3 SunOnFigure(in FrameLighting light, Vector3 normal) =>
        Figure(light, normal) - Figure(light, normal, Moonlight(light, normal));

    public static Vector3 SunOnWorld(in FrameLighting light, Vector3 normal) => Sunlight(light, normal) * light.Params.X;

    private static Vector3 Figure(in FrameLighting light, Vector3 normal, Vector3 direct)
    {
        Vector3 lit = (Ambient(light, normal) * light.Params.Z) + (direct * ActorDirectScale);
        return Vector3.ComponentMax(lit, new Vector3(light.Params.Y)) * light.Params.X;
    }

    // What one point light adds to a surface, as dreamPointLights of pointLights.glsl does, at its steady strength.
    public static Vector3 FromPoint(in PointLight light, Vector3 point, Vector3 normal)
    {
        Vector3 toLight = light.Position - point;
        float s = toLight.LengthSquared / (light.Radius * light.Radius);
        float window = Math.Clamp(1f - (s * s), 0f, 1f);
        float falloff = 1.27f * window * window / (1f + (8f * s));
        float lambert = MathF.Max(Vector3.Dot(normal, toLight.Normalized()), 0f);
        return light.Color / light.Flicker * (falloff * (0.25f + (0.75f * lambert)));
    }

    // The directional light that is the stronger one: where "the light comes from" and what colour it has.
    public static Vector3 Direction(in FrameLighting light) =>
        light.SunDirection.W * Luma(light.SunColor.Xyz) >= light.MoonDirection.W * Luma(light.MoonColor.Xyz)
            ? light.SunDirection.Xyz
            : light.MoonDirection.Xyz;

    // A made-up lighting for the examples: a white sun or moon from one side and a grey ambient.
    public static FrameLighting Example(Vector3 toSun, float sun, float ambient = 0.2f, Vector3? sunColor = null, float moon = 0f,
        Vector3? toMoon = null) => new()
    {
        SunDirection = new Vector4(toSun.Normalized(), sun),
        SunColor = new Vector4(sunColor ?? Vector3.One, 0f),
        MoonDirection = new Vector4((toMoon ?? -toSun).Normalized(), moon),
        MoonColor = new Vector4(Vector3.One, 0f),
        AmbientSky = new Vector4(new Vector3(ambient), 0f),
        AmbientGround = new Vector4(new Vector3(ambient), 0f),
        Params = new Vector4(1f, 0f, 1f, 0f),
    };
}

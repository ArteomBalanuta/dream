using Dream.Client.Presentation;
using Dream.Rendering.Lighting;
using Dream.Rendering.Sky;
using OpenTK.Mathematics;

namespace Dream.Rendering.Look;

// How much light of its own a figure gets by day, so that its paint does not sink into the ground. A figure as dark
// as that paint under the noon light is lifted above every ground; one that is already darker or brighter than every
// ground gets nothing. The share of the light by hour is FrameLighting.Params.W, applied in pointLights.glsl.
public static class FigureLight
{
    // Noon brightness outside these two is told from every shipped ground without help.
    // The lower one is .184 rounded down, so that 1.2 times it stays below the shipped grass (.22052).
    public const float DarkerThanEveryGround = 0.1837f;
    public const float BrighterThanEveryGround = 0.38f;

    // The light falls mostly from above: a face that does not look up gets this share, and the share of the others
    // grows with this power of the normal's height. pointLights.glsl holds the same two numbers.
    public const float FloorShare = 0.1f;
    public const float AbovePower = 3f;

    // ActorDirectScale of enemyFragment.glsl, which scales this light with the rest of the direct light.
    private const float ActorDirectScale = 0.75f;

    private static readonly Vector3 Hue =
        SkyModelKeyframes.DayAmbientSky / SkyModelKeyframes.Luminance(SkyModelKeyframes.DayAmbientSky);

    // How much the play camera sees of the faces +X, +Y and +Z of an upright figure; the three add up to 1.
    private static readonly Vector3 Seen = ComputeSeen();

    // The share of the light over those three faces, so that the computed brightness lands on the upper bound.
    private static readonly float MeanShare =
        (Seen.X * FromAbove(Vector3.UnitX)) + (Seen.Y * FromAbove(Vector3.UnitY)) + (Seen.Z * FromAbove(Vector3.UnitZ));

    // The brightness of an upright figure of this paint under the noon light, without its own light.
    public static float NoonBrightness(Vector3 paint)
    {
        FrameLighting noon = SkyModelKeyframes.Noon;
        Vector3 lit = (Seen.X * Face(in noon, paint, Vector3.UnitX))
            + (Seen.Y * Face(in noon, paint, Vector3.UnitY))
            + (Seen.Z * Face(in noon, paint, Vector3.UnitZ));
        return SkyModelKeyframes.Luminance(lit * noon.Params.X);
    }

    // The light for a figure whose mean paint, with its own tint, is this one.
    public static Vector3 For(Vector3 meanPaint)
    {
        if (!float.IsFinite(meanPaint.X) || !float.IsFinite(meanPaint.Y) || !float.IsFinite(meanPaint.Z))
        {
            return Vector3.Zero;
        }

        float brightness = NoonBrightness(meanPaint);
        if (brightness < DarkerThanEveryGround || brightness >= BrighterThanEveryGround)
        {
            return Vector3.Zero;
        }

        float perUnit = SkyModelKeyframes.Luminance(meanPaint * Hue) * MeanShare * ActorDirectScale * SkyModelKeyframes.DayExposure;
        return Hue * ((BrighterThanEveryGround - brightness) / perUnit);
    }

    // The share of the light a face with this world normal gets.
    public static float FromAbove(Vector3 normal) =>
        FloorShare + ((1f - FloorShare) * MathF.Pow(MathF.Max(normal.Y, 0f), AbovePower));

    // One face as enemyFragment.glsl lights it: the ambient light scaled for actors, the direct light, and the floor.
    private static Vector3 Face(in FrameLighting light, Vector3 paint, Vector3 normal)
    {
        Vector3 ambient = Vector3.Lerp(light.AmbientGround.Xyz, light.AmbientSky.Xyz, (normal.Y * 0.5f) + 0.5f);
        Vector3 direct =
            (light.SunColor.Xyz * (MathF.Max(Vector3.Dot(normal, light.SunDirection.Xyz), 0f) * light.SunDirection.W))
            + (light.MoonColor.Xyz * (MathF.Max(Vector3.Dot(normal, light.MoonDirection.Xyz), 0f) * light.MoonDirection.W));
        Vector3 lit = paint * ((ambient * light.Params.Z) + (direct * ActorDirectScale));
        return Vector3.ComponentMax(lit, paint * light.Params.Y);
    }

    private static Vector3 ComputeSeen()
    {
        Vector3 toCamera = Vector3.ComponentMax(IsometricView.FocusToCamera.Normalized(), Vector3.Zero);
        return toCamera / (toCamera.X + toCamera.Y + toCamera.Z);
    }
}

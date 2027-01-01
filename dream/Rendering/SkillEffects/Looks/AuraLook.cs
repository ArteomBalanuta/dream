using Dream.Rendering.Effects;
using Dream.Rendering.SkillContracts;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects.Looks;

// The look of the aura of a strengthening: a flat ring at the feet that breathes, and three embers that circle
// upwards around the figure. Both are drawn from the clock; under Still the clock does not move for them.
public static class AuraLook
{
    private const float RingRadius = 0.45f;
    private const float RingLow = 0.27f, RingRange = 0.11f;
    private const double BreathsPerSecond = 0.8;
    private const float RingCover = 0.20f;

    private const int Embers = 3;
    private const double RisesPerSecond = 0.42, TurnsPerSecond = 0.55;
    private const double StillAt = 0.4;                         // a moment at which all three show
    private const float EmberBias = 0.1f;
    private static readonly Vector3 EmberColour = new(0.90f, 0.60f, 0.26f);

    private const float LightRadius = 3.2f, LightStrength = 0.35f, LightHeight = 0.6f;

    // strength: how much of the aura is shown, 0..1.
    internal static void Write(in Strengthening held, float strength, Vector3 feet, in SkillFxFrame frame, HeldQuads into)
    {
        if (!(strength > 0f))
        {
            return;
        }

        double seconds = frame.Still ? StillAt : frame.ClockSeconds;
        float breath = frame.Still
            ? 0.5f
            : 0.5f + (0.5f * (float)Math.Sin(Math.Tau * Turned(seconds * BreathsPerSecond)));
        float before = into.Strength;
        into.Strength = before * MathF.Min(strength, 1f);
        GroundFigures.AddRing(
            into, feet, RingRadius, SkillColours.BloodGold * (RingLow + (RingRange * breath)),
            RingCover * (1f - frame.Night));

        for (int i = 0; i < Embers; i++)
        {
            float risen = Turned((seconds * RisesPerSecond) + ((double)i / Embers));
            (float sin, float cos) = MathF.SinCos(
                MathF.Tau * Turned((seconds * TurnsPerSecond) + ((double)i / Embers)));
            float distance = 0.36f - (0.06f * risen);
            Vector3 colour = EmberColour * MathF.Pow(MathF.Max(0f, MathF.Sin(MathF.PI * risen)), 0.6f);
            into.TryAdd(new FxInstance
            {
                Position = feet + new Vector3(cos * distance, 0.10f + (1.05f * risen), sin * distance),
                HalfSize = (0.055f * (1f - (0.4f * risen))) + 0.015f,
                Color = FxInstance.PackColor(colour.X, colour.Y, colour.Z, 0f),
                Rotation = MathF.Tau * Turned(seconds / Math.PI),
                Frame = (float)FxFrame.Ember0 + i,
                DepthBias = EmberBias
            });
        }

        into.Strength = before;
    }

    // Steady, and no flash.
    internal static bool TryLight(in Strengthening held, float strength, Vector3 feet, in SkillFxFrame frame, out LookLight light)
    {
        light = default;
        if (!(strength > 0f))
        {
            return false;
        }

        light = new LookLight(
            feet + new Vector3(0f, LightHeight, 0f), LightRadius,
            SkillColours.BloodGold * (LightStrength * MathF.Min(strength, 1f)));
        return true;
    }

    // The part of a turn, taken in double: the clock of a long session is too large for a float.
    private static float Turned(double turns) => (float)(turns - Math.Floor(turns));
}

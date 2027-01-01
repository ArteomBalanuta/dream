using Dream.Rendering.Effects;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects.Looks;

// The look of War Cry: two soft rings from the feet, a crown of short flames around the body and rising embers.
// Only the caster is strengthened, so nothing reaches further out than a step. It all goes with the body.
public static class WarCryLook
{
    private const int Shout = 0;                                // of the marks

    private const float FeetBelowBody = 0.5f;
    private const float RingFrom = 0.35f, RingTo = 1.3f;
    private const float RingSeconds = 0.5f, RingDelay = 0.15f;
    private const float RingCover = 0.24f;
    private const int Beads = 8;

    // By day and at night: the ground around the figure must not become as bright as the figure.
    private static readonly (float Day, float Night)[] RingStrength = [(0.62f, 0.34f), (0.44f, 0.24f)];

    private const int Flames = 9, HalfFlames = 6;
    private const float FlameSeconds = 0.62f;
    private const float FlameHalf = 0.11f, FlamePaint = 0.72f;
    private static readonly Vector3 FlameColour = new(0.67f, 0.44f, 0.19f);

    private const int Embers = 16;
    private static readonly Vector3 EmberColour = new(0.90f, 0.60f, 0.26f);

    private const float LightRise = 0.15f, LightSeconds = 0.6f;

    internal static int MarksNeeded() => Shout + 1;

    // The shout as it starts, and its arrival with the embers.
    internal static int CueCount() => 2;

    internal static float CueSeconds(int cue, in LookFrame frame) => cue == 0 ? 0f : frame.Mark(Shout);

    internal static void Cue(int cue, in LookFrame frame, ISkillFxStage stage)
    {
        stage.Sound(cue == 0 ? SkillSound.WarCryCast : SkillSound.WarCryArrive, frame.Body, 1f, frame.Pitch);
        if (cue == 0 || !frame.HasBody)
        {
            return;
        }

        FxRandom random = frame.Random(cue);
        Vector3 feet = Feet(in frame);
        for (int i = 0; i < Embers; i++)
        {
            (float sin, float cos) = MathF.SinCos(random.Range(0f, MathF.Tau));
            float distance = random.Range(0.11f, 0.55f);
            Vector3 place = feet + new Vector3(cos * distance, random.Range(0.02f, 0.2f), sin * distance);
            Vector3 velocity = new(cos * 0.35f, random.Range(1f, 2.2f), sin * 0.35f);
            float life = random.Range(0.6f, 1f);
            float half = random.Range(0.036f, 0.062f) * 1.15f;
            float phase = random.Range(0f, 6f);
            if (frame.Takes(i))
            {
                stage.Emit(GroundFigures.Ember(place, velocity, half, life, EmberColour, phase));
            }
        }
    }

    // The rings; where there is no room, beads on the edge of the outermost.
    internal static void WriteCore(in LookFrame frame, HeldQuads into)
    {
        float since = frame.Age - frame.Mark(Shout);
        if (!frame.HasBody)
        {
            return;
        }

        Vector3 feet = Feet(in frame);
        for (int i = 0; i < RingStrength.Length; i++)
        {
            float share = (since - (i * RingDelay)) / RingSeconds;
            if (!(share >= 0f && share < 1f))
            {
                continue;
            }

            float left = 1f - share;
            float radius = RingFrom + ((RingTo - RingFrom) * (1f - (left * left)));
            (float day, float night) = RingStrength[i];
            Vector3 colour = SkillColours.BloodGold * ((day + ((night - day) * frame.Night)) * MathF.Pow(left, 1.1f));
            if (frame.Room == LookRoom.Least)
            {
                GroundFigures.AddBeads(into, feet, radius, Beads, 0f, colour);
                return;
            }

            GroundFigures.AddRing(into, feet, radius, colour, RingCover * (1f - frame.Night) * left);
        }
    }

    // The crown of flames, behind and in front of the body.
    internal static void WriteExtras(in LookFrame frame, HeldQuads into)
    {
        float since = frame.Age - frame.Mark(Shout);
        if (frame.Detail == LookDetail.Core || frame.Room == LookRoom.Least || !frame.HasBody ||
            !(since >= 0f && since < FlameSeconds))
        {
            return;
        }

        float strength = since < 0.5f
            ? MathF.Sin(MathF.PI * MathF.Min(1f, (since / FlameSeconds * 1.15f) + 0.12f))
            : (1f - Math.Clamp((since - 0.5f) / 0.12f, 0f, 1f)) * 0.4f;
        Vector3 colour = FlameColour * MathF.Max(strength, 0f);
        float distance = 0.50f + (0.38f * Math.Clamp(since / 0.4f, 0f, 1f));
        float height = 0.62f * (1f - (0.35f * Math.Clamp(since / 0.6f, 0f, 1f)));
        Vector3 ahead = frame.Cast.Direction;
        float aim = MathF.Atan2(ahead.Z, ahead.X);
        int flames = frame.Detail == LookDetail.Full ? Flames : HalfFlames;
        Vector3 feet = Feet(in frame);
        for (int i = 0; i < flames; i++)
        {
            (float sin, float cos) = MathF.SinCos(aim + (i * MathF.Tau / flames));
            Vector3 up = new Vector3(cos * 0.45f, 1f, sin * 0.45f).Normalized();
            Vector3 place = feet + new Vector3(cos * distance, 0.10f, sin * distance) +
                (up * ((height * 0.5f) + (0.35f * since)));
            float x = Vector3.Dot(up, frame.Basis.Right) * height * 0.5f;
            float y = Vector3.Dot(up, frame.Basis.Up) * height * 0.5f;
            float seen = MathF.Sqrt((x * x) + (y * y));
            into.TryAdd(new FxInstance
            {
                Position = place,
                HalfSize = FlameHalf,
                Color = FxInstance.PackColor(colour.X, colour.Y, colour.Z, 0f),
                Rotation = seen > 1e-6f ? MathF.Atan2(y, x) : 0f,
                Frame = (float)FxFrame.Spark0 + (i & 3),
                Stretch = MathF.Max(1f, seen / (FlameHalf * FlamePaint))
            });
        }
    }

    // A glow that swells with the shout; no flash. The light of the aura is not the shout's.
    internal static bool TryLight(in LookFrame frame, out LookLight light)
    {
        light = default;
        float since = frame.Age - frame.Mark(Shout);
        float strength = Math.Clamp(since / LightRise, 0f, 1f) *
            (1f - Math.Clamp((since - LightRise) / (LightSeconds - LightRise), 0f, 1f));
        if (!(strength > 0f) || !frame.HasBody)
        {
            return false;
        }

        light = new LookLight(Feet(in frame) + new Vector3(0f, 0.8f, 0f), 4.2f, SkillColours.BloodGold * strength);
        return true;
    }

    private static Vector3 Feet(in LookFrame frame) => frame.Body - new Vector3(0f, FeetBelowBody, 0f);
}

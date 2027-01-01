using Dream.Rendering.Effects;
using Dream.Simulation.SkillContracts;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects.Looks;

// The look of Whirlwind: a circle of cuts on the hit radius that light up one after the other as the blade passes,
// fainter cuts and a trail behind the blade, dust torn off along the way and sparks at both strikes. All of it
// lies around the feet of the body as it walks. The blade turns to the caster's left and passes the aim at both
// strikes.
public static class WhirlwindLook
{
    private const int First = 0, Second = 1, Spun = 2;      // of the marks: both strikes and the end of the spin

    private const float FeetBelowBody = 0.5f;
    private const float Lead = 0.1f;                        // of a turn: the blade is on its way before the first strike
    private const float Turns = 2f;
    private const float EdgeFade = 0.06f;                   // the circle before the first strike and after the spin
    private const float Standing = 0.10f, Glow = 0.62f, GlowSeconds = 0.086f;

    private const int WindCuts = 4;
    private const int TrailPieces = 8;
    private const float TrailRadius = 1.13f;
    private const float TrailHeight = 0.76f, TrailDip = 0.16f;
    private const float TrailStep = 0.0125f;

    private const int StartDust = 4, TornDust = 16, StrikeSparks = 8;
    private const float TornSeconds = 0.04f;
    private const float SparkSeconds = 0.35f / 64f;        // one spark after the other
    private const int FirstTorn = 1, FirstSpark = FirstTorn + TornDust;

    // Shares of the hit radius: where the faint cuts and the torn dust lie, and how long the cuts are.
    private static readonly float[] WindRadius = [0.467f, 0.563f, 0.663f, 0.763f];
    private static readonly float[] WindHalf = [0.207f, 0.25f, 0.293f, 0.34f];
    private const float DustRadius = 0.783f, SparkRadius = 0.95f;

    internal static int MarksNeeded() => Spun + 1;

    // The sound and the first dust, the torn dust and the sparks of both strikes.
    internal static int CueCount() => FirstSpark + (2 * StrikeSparks);

    internal static float CueSeconds(int cue, in LookFrame frame)
    {
        if (cue == 0)
        {
            return 0f;
        }

        if (cue < FirstSpark)
        {
            return Begin(in frame) + ((cue - FirstTorn) * TornSeconds);
        }

        int spark = cue - FirstSpark;
        return frame.Mark(spark < StrikeSparks ? First : Second) + ((spark % StrikeSparks) * SparkSeconds);
    }

    internal static void Cue(int cue, in LookFrame frame, ISkillFxStage stage)
    {
        if (cue == 0)
        {
            stage.Sound(SkillSound.WhirlwindCast, frame.Body, 1f, frame.Pitch);
        }

        if (!frame.HasBody)
        {
            return;
        }

        FxRandom random = frame.Random(cue);
        Vector3 feet = Feet(in frame);
        float radius = SkillShapes.HitRadius(frame.Skill);
        if (cue == 0)
        {
            for (int i = 0; i < StartDust; i++)
            {
                LeapSlamLook.Puff(
                    in frame, stage, ref random, i, feet, random.Range(0f, MathF.Tau), 0.8f, 1f, 0.13f);
            }
        }
        else if (cue < FirstSpark)
        {
            int torn = cue - FirstTorn;
            float angle = BladeAngle(in frame, CueSeconds(cue, in frame));
            Vector3 place = At(feet, angle, (radius * DustRadius) + random.Range(-0.35f, 0.35f), 0f);
            LeapSlamLook.Puff(in frame, stage, ref random, StartDust + torn, place, angle - 1.2f, 1.2f, 0.5f, 0.15f);
        }
        else
        {
            int spark = cue - FirstSpark;
            float angle = Aim(in frame) - 0.9f + ((spark % StrikeSparks) * 0.25f);
            (float sin, float cos) = MathF.SinCos(angle);
            LeapSlamLook.Spark(
                in frame, stage, ref random, StartDust + TornDust + spark, At(feet, angle, radius * SparkRadius, 0f),
                SkillColours.Steel * 0.9f, new Vector3(sin, 0.1f, -cos), 0.4f, 0.25f);
        }
    }

    // The circle: cuts that stand still, and beads where there is no room or only the core.
    internal static void WriteCore(in LookFrame frame, HeldQuads into)
    {
        float strength = CircleStrength(in frame);
        if (!(strength > 0f) || !frame.HasBody)
        {
            return;
        }

        float radius = SkillShapes.HitRadius(frame.Skill);
        Vector3 feet = Feet(in frame);
        float aim = Aim(in frame);
        bool beads = frame.Room == LookRoom.Least || frame.Detail == LookDetail.Core;
        int count = beads || frame.Detail == LookDetail.Half ? 8 : 12;
        if (beads)
        {
            for (int i = 0; i < count; i++)
            {
                float angle = aim + (i * MathF.Tau / count);
                GroundFigures.AddBeads(into, feet, radius, 1, angle, Lit(in frame, angle) * strength);
            }

            return;
        }

        Span<FxInstance> cuts = stackalloc FxInstance[count];
        int written = GroundFigures.CutRing(feet, radius, count, aim, count == 12 ? 1.06f : 0.95f, cuts);
        for (int i = 0; i < written; i++)
        {
            Vector3 colour = Lit(in frame, aim + (i * MathF.Tau / count)) * strength;
            cuts[i].Color = FxInstance.PackColor(colour.X, colour.Y, colour.Z, 0f);
            into.TryAdd(in cuts[i]);
        }
    }

    // The faint cuts between blade and circle, and the trail at the height of the blade.
    internal static void WriteExtras(in LookFrame frame, HeldQuads into)
    {
        if (frame.Detail == LookDetail.Core || !frame.HasBody || !(frame.Age >= 0f))
        {
            return;
        }

        Vector3 feet = Feet(in frame);
        float radius = SkillShapes.HitRadius(frame.Skill);
        if (frame.Detail == LookDetail.Full)
        {
            for (int i = 0; i < WindCuts; i++)
            {
                float at = frame.Age - 0.017f - (i * 0.027f);
                if (!Swings(in frame, at))
                {
                    continue;
                }

                float angle = BladeAngle(in frame, at);
                float half = radius * WindHalf[i];
                Vector3 colour = SkillColours.Steel * (0.34f * (1f - (0.2f * i)));
                FxInstance quad = LeapSlamLook.Flat(
                    At(feet, angle, (radius * WindRadius[i]) - (SlashCellShape.CentreInset * half), GroundFigures.Lift),
                    half, GroundFigures.SlashCell, colour, 0f);
                quad.Rotation = angle + (MathF.PI / 2f);
                into.TryAdd(in quad);
            }
        }

        int pieces = frame.Detail == LookDetail.Full ? TrailPieces : TrailPieces / 2;
        for (int i = 0; i < pieces; i++)
        {
            float from = frame.Age - (i * TrailStep), to = from - TrailStep;
            if (Swings(in frame, from) && Swings(in frame, to))
            {
                GroundFigures.AddLine(
                    into, Blade(in frame, feet, from), Blade(in frame, feet, to), 0.085f * (1f - (i / 11f)),
                    (float)FxFrame.Trail,
                    SkillColours.Steel * (0.62f * MathF.Pow(1f - (i / (float)TrailPieces), 1.3f)), frame.Basis);
            }
        }
    }

    // A steady light at the body: up to the first strike, and down from the second to the end of the spin.
    internal static bool TryLight(in LookFrame frame, out LookLight light)
    {
        light = default;
        float first = frame.Mark(First), second = frame.Mark(Second), spun = frame.Mark(Spun);
        float strength = Math.Clamp(frame.Age / first, 0f, 1f) *
            (1f - Math.Clamp((frame.Age - second) / (spun - second), 0f, 1f));
        if (!(strength > 0f) || !frame.HasBody)
        {
            return false;
        }

        light = new LookLight(
            Feet(in frame) + new Vector3(0f, 0.7f, 0f), 3.4f, SkillColours.Steel * (0.5f * strength));
        return true;
    }

    private static Vector3 Feet(in LookFrame frame) => frame.Body - new Vector3(0f, FeetBelowBody, 0f);

    // The angle of the aim on the ground; +Z without one.
    private static float Aim(in LookFrame frame)
    {
        Vector3 ahead = frame.Cast.Direction;
        return ahead.X == 0f && ahead.Z == 0f ? MathF.PI / 2f : MathF.Atan2(ahead.Z, ahead.X);
    }

    // One turn lasts from one strike to the next.
    private static float Period(in LookFrame frame) => frame.Mark(Second) - frame.Mark(First);

    private static float Begin(in LookFrame frame) => frame.Mark(First) - (Lead * Period(in frame));

    private static float End(in LookFrame frame) => Begin(in frame) + (Turns * Period(in frame));

    private static bool Swings(in LookFrame frame, float seconds) =>
        seconds >= Begin(in frame) && seconds <= End(in frame);

    // On the aim at the first strike, and falling angles are to the left.
    private static float BladeAngle(in LookFrame frame, float seconds) =>
        Aim(in frame) - (MathF.Tau * (seconds - frame.Mark(First)) / Period(in frame));

    private static Vector3 Blade(in LookFrame frame, Vector3 feet, float seconds)
    {
        float angle = BladeAngle(in frame, seconds);
        return At(feet, angle, TrailRadius, TrailHeight - (TrailDip * MathF.Cos(angle - Aim(in frame))));
    }

    private static Vector3 At(Vector3 feet, float angle, float distance, float height)
    {
        (float sin, float cos) = MathF.SinCos(angle);
        return feet + new Vector3(cos * distance, height, sin * distance);
    }

    private static float CircleStrength(in LookFrame frame)
    {
        float rise = Math.Clamp(((frame.Age - frame.Mark(First)) / EdgeFade) + 1f, 0f, 1f);
        float fall = 1f - Math.Clamp(((frame.Age - frame.Mark(Spun)) / (2f * EdgeFade)) + 0.5f, 0f, 1f);
        return frame.Age >= 0f ? rise * fall : 0f;
    }

    // The colour of the circle at an angle: faint, and bright just after the blade has passed.
    private static Vector3 Lit(in LookFrame frame, float angle)
    {
        float period = Period(in frame);
        float blade = MathF.Min(frame.Age, End(in frame));
        float turns = (angle - BladeAngle(in frame, blade)) / MathF.Tau;
        float since = ((turns - MathF.Floor(turns + 0.001f)) * period) + (frame.Age - blade);
        float glow = frame.Age - since >= Begin(in frame) ? MathF.Exp(-MathF.Max(since, 0f) / GlowSeconds) : 0f;
        return SkillColours.Steel * (Standing + (Glow * glow));
    }
}

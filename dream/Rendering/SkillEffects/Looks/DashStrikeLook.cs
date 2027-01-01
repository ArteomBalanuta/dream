using Dream.Rendering.Effects;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects.Looks;

// The look of Dash Strike: dust at the departure, on the way and at the stop, thin steel lines behind the body
// along the way it really made, the bright edge of the blade swinging from right to left, torn cuts beside the way
// and the skid of the stop. A cast without a direction strikes nothing and is only heard.
public static class DashStrikeLook
{
    private const int Depart = 0, Hold = 2, Arrive = 3;     // of the marks: Depart, HoldEnd and Arrive

    private const float FeetBelowBody = 0.5f;
    private const float EyeAboveFeet = 0.85f;
    private const float LineHalf = 0.095f;
    private const float LineFade = 0.16f;                   // the lines and the light after the stop
    private const float PlaceSeconds = 2f / 64f;            // between two remembered places of the body
    private const float LightRise = 0.1f;

    private const int EdgePieces = 11;
    private const float EdgeStep = 0.012f;
    private const float EdgeFrom = 125f, EdgeTo = -85f;     // degrees from the aim, positive to the right

    private const int CutsPerSide = 3;
    private const float CutAside = 0.95f;
    private const float CutOverlap = 0.14f;
    private const float CutSeconds = 0.22f;

    private const int StartDust = 6, WayDust = 6, StopDust = 4;
    private const int StopCue = 1 + WayDust;
    private const float CrackLength = 0.62f, CrackAside = 0.13f, CrackBeforeStop = 1.2f, CrackSeconds = 3f;

    private static readonly Vector3 LineColour = new(0.71f, 0.82f, 0.90f);

    // Height above the feet, aside to the right, how long a way it covers, and its strength.
    private static readonly (float Height, float Aside, float Seconds, float Strength)[] Lines =
    [
        (0.95f, -0.10f, 0.14f, 0.36f),
        (0.66f, 0.16f, 0.20f, 0.30f),
        (0.40f, -0.20f, 0.11f, 0.28f),
        (0.18f, 0.10f, 0.16f, 0.24f),
        (0.80f, 0.02f, 0.08f, 0.46f)
    ];

    internal static int MarksNeeded() => Arrive + 1;

    // The departure, the dust on the way and the stop.
    internal static int CueCount() => StopCue + 1;

    internal static float CueSeconds(int cue, in LookFrame frame)
    {
        if (cue == 0 || cue == StopCue)
        {
            return frame.Mark(cue == 0 ? Depart : Arrive);
        }

        float from = frame.Mark(Depart);
        return from + ((frame.Mark(Arrive) - from) * cue / StopCue);
    }

    internal static void Cue(int cue, in LookFrame frame, ISkillFxStage stage)
    {
        if (cue == 0)
        {
            stage.Sound(SkillSound.DashStrikeCast, frame.Body, 1f, frame.Pitch);
        }

        if (!frame.HasBody || !TryAim(in frame, out Vector3 ahead))
        {
            return;
        }

        FxRandom random = frame.Random(cue);
        float aim = MathF.Atan2(ahead.Z, ahead.X);
        if (cue == 0)
        {
            Vector3 feet = LeapSlamLook.Feet(frame.ReleaseEye);
            for (int i = 0; i < StartDust; i++)
            {
                LeapSlamLook.Puff(
                    in frame, stage, ref random, i, feet, aim + MathF.PI + ((i - 2.5f) * 0.22f), 1.3f, 0.6f, 0.17f);
            }
        }
        else if (cue < StopCue)
        {
            LeapSlamLook.Puff(
                in frame, stage, ref random, StartDust + cue - 1, Feet(in frame),
                aim + MathF.PI + random.Range(-0.5f, 0.5f), 0.7f, 0.5f, 0.12f);
        }
        else
        {
            Stop(in frame, stage, ref random, ahead, aim);
        }
    }

    // The lines. At the levels below full and at the least room only three of them.
    internal static void WriteCore(in LookFrame frame, HeldQuads into)
    {
        float arrive = frame.Mark(Arrive);
        float age = frame.BodyAge;
        float strength = 1f - Math.Clamp((age - arrive) / LineFade, 0f, 1f);
        if (!frame.HasBody || !TryAim(in frame, out Vector3 ahead) || !(age >= frame.Mark(Depart) && strength > 0f))
        {
            return;
        }

        bool few = frame.Detail != LookDetail.Full || frame.Room == LookRoom.Least;
        Vector3 right = new(-ahead.Z, 0f, ahead.X);
        into.Strength = frame.BodyFade;
        for (int i = 0; i < Lines.Length; i++)
        {
            // The three strongest.
            if (few && i is 2 or 3)
            {
                continue;
            }

            (float height, float aside, float seconds, float share) = Lines[i];
            Vector3 head = frame.Body;
            Vector3 tail = PlaceAgo(in frame, seconds);
            if (!((head - tail).LengthSquared >= 0.05f * 0.05f))
            {
                continue;
            }

            Vector3 offset = (right * aside) + new Vector3(0f, height - FeetBelowBody, 0f);
            GroundFigures.AddLine(
                into, tail + offset, head + offset, LineHalf, (float)FxFrame.Bolt0 + (i & 1),
                LineColour * (share * strength), frame.Basis);
        }

        into.Strength = frame.Fade;
    }

    // The edge of the blade and the cuts beside the way.
    internal static void WriteExtras(in LookFrame frame, HeldQuads into)
    {
        if (frame.Detail == LookDetail.Core || !frame.HasBody || !TryAim(in frame, out Vector3 ahead) ||
            !(frame.Age >= frame.Mark(Depart)))
        {
            return;
        }

        WriteEdge(in frame, into, ahead);
        WriteCuts(in frame, into, ahead);
    }

    internal static bool TryLight(in LookFrame frame, out LookLight light)
    {
        light = default;
        float strength = Math.Clamp((frame.Age - frame.Mark(Depart)) / LightRise, 0f, 1f) *
            (1f - Math.Clamp((frame.Age - frame.Mark(Arrive)) / LineFade, 0f, 1f));
        if (!(strength > 0f) || !frame.HasBody || !TryAim(in frame, out _))
        {
            return false;
        }

        light = new LookLight(
            Feet(in frame) + new Vector3(0f, 0.6f, 0f), 3.4f, SkillColours.Steel * (0.6f * strength));
        return true;
    }

    private static Vector3 Feet(in LookFrame frame) => frame.Body - new Vector3(0f, FeetBelowBody, 0f);

    private static bool TryAim(in LookFrame frame, out Vector3 ahead)
    {
        Vector3 direction = frame.Cast.Direction;
        float length = MathF.Sqrt((direction.X * direction.X) + (direction.Z * direction.Z));
        ahead = length > 0.01f ? new Vector3(direction.X / length, 0f, direction.Z / length) : default;
        return length > 0.01f;
    }

    // Where the body was this long ago, as near as the remembered places tell.
    private static Vector3 PlaceAgo(in LookFrame frame, float seconds)
    {
        if (frame.Memory.PlaceCount == 0)
        {
            return frame.Body;
        }

        float places = seconds / PlaceSeconds;
        int before = (int)places;
        Vector3 newer = frame.Memory.PlaceBefore(before);
        return newer + ((frame.Memory.PlaceBefore(before + 1) - newer) * (places - before));
    }

    // Dust and a skid of two cracks where the dash ends.
    private static void Stop(
        in LookFrame frame, ISkillFxStage stage, ref FxRandom random, Vector3 ahead, float aim)
    {
        Vector3 ground = LeapSlamLook.Feet(frame.LandingEye);
        int number = StartDust + WayDust;
        for (int i = 0; i < StopDust; i++)
        {
            LeapSlamLook.Puff(
                in frame, stage, ref random, number++, ground, aim + ((i - 1.5f) * 0.5f), 1.2f, 0.6f, 0.17f);
        }

        Vector3 right = new(-ahead.Z, 0f, ahead.X);
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1f : 1f;
            Vector3 start = ground - (ahead * CrackBeforeStop) + (right * (side * CrackAside));
            if (!frame.Takes(number++))
            {
                continue;
            }

            if (!frame.Memory.TryHeight(i, start + new Vector3(0f, EyeAboveFeet, 0f), out float y))
            {
                y = ground.Y;
            }

            stage.Emit(GroundFigures.Crack(
                new Vector3(start.X, y, start.Z), aim + (side * 0.05f), CrackLength, CrackSeconds, i, frame.Night));
        }
    }

    private static void WriteEdge(in LookFrame frame, HeldQuads into, Vector3 ahead)
    {
        float from = frame.Mark(Hold), to = frame.Mark(Arrive);
        float aim = MathF.Atan2(ahead.Z, ahead.X);
        Vector3 feet = Feet(in frame);
        int pieces = frame.Detail == LookDetail.Full ? EdgePieces : 5;
        for (int i = 0; i < pieces; i++)
        {
            float start = frame.Age - (i * EdgeStep), end = start - EdgeStep;
            if (!(end >= from && start <= to))
            {
                continue;
            }

            GroundFigures.AddLine(
                into, Blade(feet, aim, (start - from) / (to - from)), Blade(feet, aim, (end - from) / (to - from)),
                0.066f * (1f - (i / 15f)), (float)FxFrame.Trail,
                SkillColours.Steel * (0.80f * MathF.Pow(1f - (i / (float)EdgePieces), 1.1f)), frame.Basis);
        }
    }

    // A place of the blade's tip, through its swing from 0 to 1.
    private static Vector3 Blade(Vector3 feet, float aim, float swing)
    {
        float angle = aim + ((EdgeFrom + ((EdgeTo - EdgeFrom) * swing)) * MathF.PI / 180f);
        float bulge = MathF.Sin(swing * MathF.PI);
        float reach = 0.7f + (0.45f * bulge);
        (float sin, float cos) = MathF.SinCos(angle);
        return feet + new Vector3(cos * reach, 0.55f + (0.2f * bulge), sin * reach);
    }

    // Each lies over a third of the way, is torn open as the body passes and is gone soon after.
    private static void WriteCuts(in LookFrame frame, HeldQuads into, Vector3 ahead)
    {
        Vector3 origin = frame.Cast.Feet;
        Vector3 way = frame.Body - origin;
        float along = (way.X * ahead.X) + (way.Z * ahead.Z);
        float depart = frame.Mark(Depart), arrive = frame.Mark(Arrive);
        float share = frame.Skill.Range / CutsPerSide;
        Vector3 right = new(-ahead.Z, 0f, ahead.X);
        for (int i = 0; i < CutsPerSide; i++)
        {
            // At half the middle pair is left out.
            if (frame.Detail != LookDetail.Full && i == 1)
            {
                continue;
            }

            float begin = i * share;
            float passed = depart + ((arrive - depart) * (i + 1) / CutsPerSide);
            float strength = 1f - Math.Clamp((frame.Age - passed) / CutSeconds, 0f, 1f);
            if (!(along > begin + 0.3f && strength > 0.02f))
            {
                continue;
            }

            Vector3 from = origin + (ahead * (begin - CutOverlap));
            Vector3 to = origin + (ahead * MathF.Min(begin + share + CutOverlap, along));
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 aside = right * (side * CutAside);

                // Its bow away from the way.
                GroundFigures.AddCut(into, from + aside, to + aside, side > 0, SkillColours.Steel * (0.30f * strength));
            }
        }
    }
}

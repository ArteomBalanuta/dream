using Dream.Rendering.Effects;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects.Looks;

// The look of Multishot: a glint that grows at the hand, then one streak per bolt of the fan. Its head is where the
// hit is at this age, and a fainter line joins it to the hand until the line's tail has caught up. At the release
// five short scores on the ground and dust behind the caster; sparks where a streak meets a wall. A cast without a
// direction strikes nothing and is only heard.
public static class MultishotLook
{
    private const int Release = 0;                              // of the marks
    private const int WallCue = 1;                              // one for each streak, after the release

    private const float EyeAboveFeet = 0.85f;
    private const int TicksPerSecond = SimulationClock.AuthoritativeTicksPerSecond;

    // The hand at the release, from the caster's feet: along the aim, to the right, up.
    private static readonly Vector3 BowHand = new(0.40f, 0.90f, 0.24f);
    private static readonly Vector3 BareHand = new(0.45f, 0.80f, 0f);

    // A thrown dart is thicker and shorter than an arrow, and its line lets go of the hand sooner.
    private readonly record struct Form(
        float HeadHalf, float HeadLength, float LineHalf, float LineStrength, float Leaves, float Gone);

    private static readonly Form Arrow = new(0.075f, 0.95f, 0.055f, 0.40f, 0.08f, 0.19f);
    private static readonly Form Dart = new(0.125f, 0.75f, 0.10f, 0.46f, 0.02f, 0.16f);

    // The head: its share of the quad that the cell paints, and the quad's bias towards the camera.
    private const float HeadPaint = 0.72f, HeadBias = 0.35f;
    private const float HeadStays = 0.5f / 64f;                 // after the flight

    private const float LineFadeFrom = 6f / 64f, LineFadeSeconds = 14f / 64f;
    private const float ScoreSeconds = 0.08f, ScoreAhead = 1.25f, ScoreHalf = 0.85f, ScoreLift = 0.05f;
    private const float GlintSeconds = 0.03f, GlintBias = 0.4f, GlintTurn = 0.3f;
    private const float LightSeconds = 0.2f, LightAhead = 0.6f;

    private const int ReleaseDust = 4, WallSparks = 4;

    // The sparks at targets are numbered after those at walls, and jittered apart from the cues.
    private const int TargetSparks = 4, Targets = 6, FirstTargetSpark = 24, TargetCue = 16;

    // Clearly under the length at which a line is cut in two.
    private const float OnePiece = GroundFigures.MaxPiece - 0.2f;

    internal static int MarksNeeded() => Release + 1;

    internal static int CueCount() => WallCue + SkillShapes.MaxBolts;

    // The release, and for each streak the moment its head meets a wall.
    internal static float CueSeconds(int cue, in LookFrame frame)
    {
        float release = frame.Mark(Release);
        if (cue == 0)
        {
            return release;
        }

        Span<Vector3> directions = stackalloc Vector3[SkillShapes.MaxBolts];
        int line = cue - WallCue;
        if (!(frame.Age >= release) || line >= Directions(in frame, directions))
        {
            return float.PositiveInfinity;
        }

        float range = frame.Skill.Range;
        float free = Free(in frame, line, directions[line]);
        return free < range
            ? release + (frame.Skill.FlightTicks / (float)TicksPerSecond * (free / range))
            : float.PositiveInfinity;
    }

    internal static void Cue(int cue, in LookFrame frame, ISkillFxStage stage)
    {
        Span<Vector3> directions = stackalloc Vector3[SkillShapes.MaxBolts];
        int bolts = Directions(in frame, directions);
        FxRandom random = frame.Random(cue);
        if (cue == 0)
        {
            stage.Sound(
                frame.HoldsBow ? SkillSound.VolleyCast : SkillSound.MultishotCast, frame.Body, 1f, frame.Pitch);
            if (bolts == 0 || !frame.HasBody)
            {
                return;
            }

            float back = MathF.Atan2(-frame.Cast.Direction.Z, -frame.Cast.Direction.X);
            Vector3 feet = LeapSlamLook.Feet(frame.ReleaseEye);
            for (int i = 0; i < ReleaseDust; i++)
            {
                LeapSlamLook.Puff(in frame, stage, ref random, i, feet, back + ((i - 1.5f) * 0.5f), 0.8f, 0.4f, 0.12f);
            }

            return;
        }

        int line = cue - WallCue;
        if (line >= bolts)
        {
            return;
        }

        Vector3 along = directions[line];
        Vector3 wall = Place(in frame, along, Free(in frame, line, along));
        for (int i = 0; i < WallSparks; i++)
        {
            LeapSlamLook.Spark(
                in frame, stage, ref random, ReleaseDust + (line * WallSparks) + i, wall - new Vector3(0f, 0.15f, 0f),
                SkillColours.Steel * 0.95f, -along, 0.6f, 0.4f);
        }
    }

    // The heads. Each ends where the hit is now, or at the wall before it.
    internal static void WriteCore(in LookFrame frame, HeldQuads into)
    {
        float release = frame.Mark(Release);
        float flight = frame.Skill.FlightTicks / (float)TicksPerSecond;
        float flown = SkillShapes.BoltDistance(frame.Skill, frame.Ticks);
        if (!(frame.Age >= release && frame.Age <= release + flight + HeadStays && flown > 0f))
        {
            return;
        }

        Span<Vector3> directions = stackalloc Vector3[SkillShapes.MaxBolts];
        int bolts = Directions(in frame, directions);
        Form form = frame.HoldsBow ? Arrow : Dart;
        for (int i = 0; i < bolts; i++)
        {
            float tip = MathF.Min(flown, Free(in frame, i, directions[i]));
            Vector3 head = Place(in frame, directions[i], tip);
            Vector3 back = Place(in frame, directions[i], MathF.Max(0f, tip - form.HeadLength));
            AddHead(
                into, back, head, form.HeadHalf, (float)FxFrame.Bolt0 + (i & 1), SkillColours.Steel * 0.92f,
                frame.Basis);
        }
    }

    // The glint at the hand, the lines behind the heads and the scores on the ground.
    internal static void WriteExtras(in LookFrame frame, HeldQuads into)
    {
        if (frame.Detail == LookDetail.Core || frame.Room == LookRoom.Least || !(frame.Age >= 0f))
        {
            return;
        }

        Span<Vector3> directions = stackalloc Vector3[SkillShapes.MaxBolts];
        int bolts = Directions(in frame, directions);
        if (bolts == 0)
        {
            return;
        }

        bool full = frame.Detail == LookDetail.Full;
        float since = frame.Age - frame.Mark(Release);
        if (full)
        {
            WriteGlint(in frame, into, since);
        }

        if (!(since >= 0f))
        {
            return;
        }

        WriteLines(in frame, into, directions[..bolts], since, full);
        if (full)
        {
            WriteScores(in frame, into, directions[..bolts], since);
        }
    }

    // A flash at the release.
    internal static bool TryLight(in LookFrame frame, out LookLight light)
    {
        light = default;
        float since = frame.Age - frame.Mark(Release);
        Span<Vector3> directions = stackalloc Vector3[SkillShapes.MaxBolts];
        if (!(since >= 0f && since < LightSeconds && frame.Flashes > 0f) || Directions(in frame, directions) == 0)
        {
            return false;
        }

        light = new LookLight(
            frame.ReleaseEye + (frame.Cast.Direction * LightAhead), 3.8f,
            SkillColours.Steel * (0.8f * (1f - (since / LightSeconds)) * frame.Flashes));
        return true;
    }

    // An arrow has hit its target; target counts the targets of the cast, 0 to 5.
    internal static void Struck(in LookFrame frame, Vector3 place, int target, ISkillFxStage stage)
    {
        if ((uint)target >= Targets)
        {
            return;
        }

        FxRandom random = frame.Random(TargetCue + target);
        for (int i = 0; i < TargetSparks; i++)
        {
            LeapSlamLook.Spark(
                in frame, stage, ref random, FirstTargetSpark + (target * TargetSparks) + i,
                place - new Vector3(0f, 0.15f, 0f), SkillColours.Steel * 0.95f, -frame.Cast.Direction, 0.6f, 0.4f);
        }
    }

    private static int Directions(in LookFrame frame, Span<Vector3> into) =>
        SkillShapes.BoltDirections(frame.Skill, frame.Cast.Direction, into);

    // The way of the hit starts at the eye, where it was at the release; only to be asked from then on.
    private static float Free(in LookFrame frame, int line, Vector3 along) =>
        frame.Memory.FreeLength(line, frame.ReleaseEye, along, frame.Skill.Range);

    // The picture starts at the hand and lies on the way of the hit from where the head is one tick after the
    // release.
    private static Vector3 Place(in LookFrame frame, Vector3 along, float distance)
    {
        float blend = MathF.Max(0f, 1f - (distance * frame.Skill.FlightTicks / frame.Skill.Range));
        return frame.ReleaseEye + (along * distance) + ((Hand(in frame) - frame.ReleaseEye) * blend);
    }

    private static Vector3 Hand(in LookFrame frame)
    {
        Vector3 aim = frame.Cast.Direction;
        Vector3 hand = frame.HoldsBow ? BowHand : BareHand;
        return LeapSlamLook.Feet(frame.ReleaseEye) + (aim * hand.X) + new Vector3(-aim.Z * hand.Z, hand.Y, aim.X * hand.Z);
    }

    // A quad that faces the camera, from its back to its tip.
    private static void AddHead(
        HeldQuads into, Vector3 back, Vector3 tip, float half, float cell, Vector3 colour, in FxViewBasis basis)
    {
        Vector3 reach = (tip - back) * 0.5f;
        float x = Vector3.Dot(reach, basis.Right), y = Vector3.Dot(reach, basis.Up);
        float seen = MathF.Sqrt((x * x) + (y * y));
        into.TryAdd(new FxInstance
        {
            Position = back + reach,
            HalfSize = half,
            Color = FxInstance.PackColor(colour.X, colour.Y, colour.Z, 0f),
            Rotation = seen > 1e-6f ? MathF.Atan2(y, x) : 0f,
            Frame = cell,
            DepthBias = HeadBias,
            Stretch = MathF.Max(1f, seen / (half * HeadPaint))
        });
    }

    private static void WriteGlint(in LookFrame frame, HeldQuads into, float since)
    {
        float release = frame.Mark(Release);
        float grown = Math.Clamp(frame.Age / release, 0f, 1f);
        float strength = grown * grown * (1f - Math.Clamp(since / GlintSeconds, 0f, 1f));
        float shown = strength * frame.Flashes;
        if (!(shown > 0f) || !frame.HasBody)
        {
            return;
        }

        FxInstance glint = LeapSlamLook.Flat(
            Hand(in frame), 0.10f + (0.14f * strength), GroundFigures.StarCell, SkillColours.Steel * (0.85f * shown),
            GlintBias);
        glint.Rotation = GlintTurn;
        glint.Stretch = 0f;
        into.TryAdd(in glint);
    }

    // In full from the hand to the head, in pieces; else one piece behind the head.
    private static void WriteLines(
        in LookFrame frame, HeldQuads into, ReadOnlySpan<Vector3> directions, float since, bool full)
    {
        Form form = frame.HoldsBow ? Arrow : Dart;
        if (!(since < form.Gone))
        {
            return;
        }

        float range = frame.Skill.Range;
        float flown = SkillShapes.BoltDistance(frame.Skill, frame.Ticks);
        float left = range * Math.Clamp((since - form.Leaves) / (form.Gone - form.Leaves), 0f, 1f);
        float fade = 1f - Math.Clamp((since - LineFadeFrom) / LineFadeSeconds, 0f, 1f);
        Vector3 colour = SkillColours.Steel * (form.LineStrength * fade);
        for (int i = 0; i < directions.Length; i++)
        {
            float head = MathF.Min(flown, Free(in frame, i, directions[i]));
            float tail = full ? left : MathF.Max(left, head - OnePiece);
            if (head - tail > 0.1f)
            {
                GroundFigures.AddLine(
                    into, Place(in frame, directions[i], tail), Place(in frame, directions[i], head), form.LineHalf,
                    (float)FxFrame.Trail, colour, frame.Basis);
            }
        }
    }

    // Short scores on the ground, so that the fan reads after the shot is gone.
    private static void WriteScores(in LookFrame frame, HeldQuads into, ReadOnlySpan<Vector3> directions, float since)
    {
        if (!(since < ScoreSeconds))
        {
            return;
        }

        Vector3 colour = SkillColours.Steel * (0.26f * MathF.Pow(1f - (since / ScoreSeconds), 1.5f));
        Vector3 feet = LeapSlamLook.Feet(frame.ReleaseEye);
        for (int i = 0; i < directions.Length; i++)
        {
            if (Free(in frame, i, directions[i]) < ScoreAhead)
            {
                continue;
            }

            FxInstance score = LeapSlamLook.Flat(
                feet + (directions[i] * ScoreAhead) + new Vector3(0f, ScoreLift, 0f), ScoreHalf,
                (float)FxFrame.Bolt0, colour, 0f);
            score.Rotation = MathF.Atan2(directions[i].Z, directions[i].X);
            into.TryAdd(in score);
        }
    }
}

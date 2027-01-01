using Dream.Rendering.Effects;
using Dream.Simulation.SkillContracts;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects.Looks;

// The look of Falling Star: a mark on the target from the cast to the impact, whose second ring closes exactly
// then; a burning stone that falls from 6 m after the release; and at the impact a ring of cuts, a flash, flames,
// sparks, dust, clods and dark cracks. A cast without a target strikes nothing and is only heard.
public static class FallingStarLook
{
    private const int Release = 0, Impact = 1;        // of the marks

    private const float EyeAboveFeet = 0.85f;
    private const float Height = 6f;
    private const float AboveGround = 0.25f;          // the star's middle over the ground at the end
    private const float RingSeconds = 0.46f;
    private const float FlashSeconds = 0.16f;
    private const float FlameSeconds = 0.30f;
    private const float LightSeconds = 0.30f;
    private const float FarthestPush = 15f;
    private const float EmberShare = 9f / 24f, SecondEmberShare = 16f / 24f;

    private static readonly Vector3 ClosingColour = new(0.86f, 0.37f, 0.10f);
    private static readonly Vector3 TailColour = new(0.62f, 0.27f, 0.09f);
    private static readonly Vector3 CoreColour = new(0.88f, 0.61f, 0.33f);
    private static readonly Vector3 StoneColour = new(0.55f, 0.24f, 0.12f);
    private static readonly Vector3 FlameColour = new(0.90f, 0.72f, 0.60f);
    private static readonly Vector3 FlashColour = new(0.90f, 0.66f, 0.40f);
    private static readonly Vector3 BurstColour = new(0.88f, 0.70f, 0.58f);
    private static readonly Vector3 SparkColour = new(0.90f, 0.58f, 0.28f);
    private static readonly Vector3 EmberColour = new(0.90f, 0.60f, 0.26f);

    // The three flames behind the stone: aside, up, and their turn.
    private static readonly (float X, float Y, float Z, float Turn)[] Flames =
        [(-0.035f, 0.24f, 0.035f, 0.05f), (0.045f, 0.46f, -0.045f, -0.06f), (0f, 0.68f, 0f, 0f)];

    internal static int MarksNeeded() => Impact + 1;

    // The sound at the start, the impact, and two embers that the star leaves behind.
    internal static int CueCount() => 4;

    internal static float CueSeconds(int cue, in LookFrame frame) => cue switch
    {
        0 => 0f,
        1 => frame.Mark(Impact),
        _ => frame.Mark(Release) +
            ((frame.Mark(Impact) - frame.Mark(Release)) * (cue == 2 ? EmberShare : SecondEmberShare))
    };

    internal static void Cue(int cue, in LookFrame frame, ISkillFxStage stage)
    {
        if (cue == 0)
        {
            stage.Sound(SkillSound.FallingStarCast, frame.Body, 1f, frame.Pitch);
            return;
        }

        if (frame.Cast.Target is not { } target)
        {
            if (cue == 1)
            {
                stage.Sound(SkillSound.FallingStarImpact, frame.Body, 1f, frame.Pitch);
            }

            return;
        }

        FxRandom random = frame.Random(cue);
        if (cue > 1)
        {
            float u = cue == 2 ? EmberShare : SecondEmberShare;
            Ember(in frame, stage, ref random, cue - 2, Star(target, u) + new Vector3(0f, 0.15f, 0f),
                0.12f, 0f, 0.5f, 0.4f, 0.7f, 0.3f);
            return;
        }

        stage.Sound(SkillSound.FallingStarImpact, target, 1f, frame.Pitch);
        Push(in frame, stage, target);
        for (int i = 0; i < 6; i++)
        {
            Ember(in frame, stage, ref random, 2 + i, target, 1.2f, 1.2f, 2.6f, 0.5f, 0.95f, 1.2f);
        }

        LeapSlamLook.Debris(in frame, stage, ref random, target, 16, 8, SparkColour);
    }

    // The mark, and after the impact the ring of the blow.
    internal static void WriteCore(in LookFrame frame, HeldQuads into)
    {
        if (frame.Cast.Target is not { } target || !(frame.Age >= 0f))
        {
            return;
        }

        float radius = SkillShapes.HitRadius(frame.Skill);
        Vector3 centre = LeapSlamLook.OnGround(in frame, target, radius);
        float impact = frame.Mark(Impact);
        if (frame.Age < impact)
        {
            Mark(in frame, into, centre, radius);
            return;
        }

        float since = frame.Age - impact;
        if (since >= RingSeconds)
        {
            return;
        }

        float open = 1f - MathF.Pow(1f - Math.Clamp(since / 0.12f, 0f, 1f), 2f);
        float fade = MathF.Pow(1f - Math.Clamp((since - 0.10f) / 0.36f, 0f, 1f), 1.3f);
        Vector3 white = SkillColours.Star * new Vector3(1f, 1.05f, 1.2f);
        LeapSlamLook.AddBlowRing(
            in frame, into, centre, 1f + ((radius - 1f) * open), 0.1f, white * (0.92f * fade));
    }

    // The star and its glow; then the flash, the glow and the flames of the impact.
    internal static void WriteExtras(in LookFrame frame, HeldQuads into)
    {
        if (frame.Cast.Target is not { } target || !(frame.Age >= frame.Mark(Release)))
        {
            return;
        }

        float impact = frame.Mark(Impact);
        bool falling = frame.Age < impact;
        float since = frame.Age - impact;
        if (!falling && since >= RingSeconds)
        {
            return;
        }

        Vector3 centre = LeapSlamLook.OnGround(in frame, target, SkillShapes.HitRadius(frame.Skill));
        if (falling)
        {
            Fall(in frame, into, centre);
        }
        else
        {
            Burst(in frame, into, centre, since);
        }
    }

    // With the star, growing; at the impact a flash.
    internal static bool TryLight(in LookFrame frame, out LookLight light)
    {
        light = default;
        if (frame.Cast.Target is not { } target || !(frame.Age >= frame.Mark(Release)))
        {
            return false;
        }

        float since = frame.Age - frame.Mark(Impact);
        bool falling = since < 0f;
        if (!falling && !(since < LightSeconds && frame.Flashes > 0f))
        {
            return false;
        }

        Vector3 ground = LeapSlamLook.OnGround(in frame, target, SkillShapes.HitRadius(frame.Skill));
        if (falling)
        {
            float u = Fallen(in frame);
            light = new LookLight(Star(ground, u), 5.4f, SkillColours.Star * (2f * (0.15f + (0.85f * u))));
        }
        else
        {
            light = new LookLight(
                ground + new Vector3(0f, 0.8f, 0f), 5.4f,
                SkillColours.Star * (2.6f * (1f - (since / LightSeconds)) * frame.Flashes));
        }

        return true;
    }

    // Eight cuts on the hit radius and a ring of six that closes; fewer quads where room or detail is short.
    private static void Mark(in LookFrame frame, HeldQuads into, Vector3 centre, float radius)
    {
        float near = Fallen(in frame);
        float impact = frame.Mark(Impact);
        Vector3 edge = SkillColours.Star * (0.46f + (0.20f * near));
        Vector3 closing = ClosingColour * (0.34f + (0.30f * near));
        float inner = MathF.Max(radius * (1f - (frame.Age / impact)), 0.1f);
        float turn = frame.Ticks * 0.02f;
        const float EdgeTurn = MathF.PI / 8f;

        if (frame.Room == LookRoom.Least)
        {
            GroundFigures.AddBeads(into, centre, radius, 8, EdgeTurn, edge);
        }
        else if (frame.Room == LookRoom.Enough && frame.Detail == LookDetail.Core)
        {
            GroundFigures.AddRing(into, centre, radius, edge, 0f);
        }
        else
        {
            GroundFigures.AddCutRing(into, centre, radius, 8, EdgeTurn, 0.96f, edge);
        }

        if (frame.Room != LookRoom.Enough)
        {
            GroundFigures.AddBeads(into, centre, inner, 6, turn, closing);
        }
        else if (frame.Detail == LookDetail.Full)
        {
            GroundFigures.AddCutRing(into, centre, inner, 6, turn, 0.80f, closing);
        }
        else
        {
            GroundFigures.AddRing(into, centre, inner, closing, 0f);
        }
    }

    private static void Fall(in LookFrame frame, HeldQuads into, Vector3 ground)
    {
        float u = Fallen(in frame);
        Vector3 place = Star(ground, u);
        bool full = frame.Detail == LookDetail.Full;
        if (frame.Detail != LookDetail.Core)
        {
            into.TryAdd(LeapSlamLook.Flat(
                ground + new Vector3(0f, 0.05f, 0f), 1.2f + (1.9f * u), (float)FxFrame.Halo,
                SkillColours.Star * (0.05f + (0.38f * u * u)), 0f));
            GroundFigures.AddLine(
                into, place, place + new Vector3(0f, 0.5f + (2.4f * u), 0f), 0.075f + (0.05f * u),
                (float)FxFrame.Trail, TailColour, frame.Basis);
        }

        into.TryAdd(Upright(place, 0.62f + (0.25f * u), (float)FxFrame.Halo, SkillColours.Star * (0.34f + (0.22f * u))));

        int flames = full ? Flames.Length : frame.Detail == LookDetail.Half ? 1 : 0;
        float cover = 0.55f * (1f - frame.Night);
        for (int i = 0; i < flames; i++)
        {
            (float x, float y, float z, float turn) = Flames[i];
            FxInstance flame = Upright(
                place + new Vector3(x, y, z), 0.36f - (0.05f * i),
                (float)FxFrame.Flame0 + ((i + ((int)frame.Ticks / 4)) % 4), FlameColour * (1f - (0.16f * i)), cover);
            flame.Rotation = turn;
            into.TryAdd(in flame);
        }

        if (full)
        {
            FxInstance stone = Upright(place, 0.15f, SkillCells.Clod(1, frame.Night).Frame, StoneColour, 0.85f);
            stone.Rotation = frame.Ticks * 0.13f;
            stone.DepthBias = 0.1f;
            into.TryAdd(in stone);
        }

        FxInstance core = Upright(place - new Vector3(0f, 0.07f, 0f), 0.27f, (float)FxFrame.HaloCore, CoreColour);
        core.DepthBias = 0.15f;
        into.TryAdd(in core);
    }

    private static void Burst(in LookFrame frame, HeldQuads into, Vector3 ground, float since)
    {
        if (frame.Detail == LookDetail.Core)
        {
            return;
        }

        into.TryAdd(LeapSlamLook.Flat(
            ground + new Vector3(0f, 0.05f, 0f), 2.9f, (float)FxFrame.Halo,
            SkillColours.Star * (0.55f * MathF.Pow(1f - (since / RingSeconds), 1.6f)), 0f));
        if (since < FlashSeconds && frame.Flashes > 0f)
        {
            into.TryAdd(LeapSlamLook.Flat(
                ground + new Vector3(0f, 0.07f, 0f), 1.9f, GroundFigures.StarCell,
                FlashColour * ((1f - (since / FlashSeconds)) * frame.Flashes), 0.3f));
        }

        if (frame.Detail != LookDetail.Full || since >= FlameSeconds)
        {
            return;
        }

        float u = since / FlameSeconds;
        float left = 1f - u;
        for (int i = 0; i < 5; i++)
        {
            (float sin, float cos) = MathF.SinCos((i * MathF.Tau / 5f) + 0.3f);
            float reach = 0.35f + (1.15f * u);
            FxInstance flame = Upright(
                ground + new Vector3(cos * reach, 0.28f, sin * reach), 0.34f * (1f - (0.4f * u)),
                (float)FxFrame.Flame0 + (i % 4), BurstColour * left, 0.45f * (1f - frame.Night) * left);
            flame.Rotation = 0.35f * cos;
            into.TryAdd(in flame);
        }
    }

    // Away from the impact, for the caster only, and only if it falls near enough.
    private static void Push(in LookFrame frame, ISkillFxStage stage, Vector3 target)
    {
        Vector3 away = (frame.Body - target) with { Y = 0f };
        if (!frame.Cast.IsLocal || !(away.Length <= FarthestPush))
        {
            return;
        }

        if (away.LengthSquared < 0.0001f)
        {
            away = frame.Cast.Direction == Vector3.Zero ? Vector3.UnitY : -frame.Cast.Direction;
        }

        stage.Kick(away.Normalized(), 0.80f, 0.24f);
    }

    private static void Ember(
        in LookFrame frame, ISkillFxStage stage, ref FxRandom random, int number, Vector3 around, float spread,
        float slowest, float fastest, float shortest, float longest, float drift)
    {
        (float sin, float cos) = MathF.SinCos(random.Range(0f, MathF.Tau));
        float reach = random.Range(0.2f, 1f) * spread;
        Vector3 place = around + new Vector3(cos * reach, random.Range(0.02f, 0.2f), sin * reach);
        Vector3 velocity = new(cos * drift, random.Range(slowest, fastest), sin * drift);
        float life = random.Range(shortest, longest);
        float half = random.Range(0.04f, 0.068f);
        float phase = random.Range(0f, 6f);
        if (frame.Takes(number))
        {
            stage.Emit(GroundFigures.Ember(place, velocity, half, life, EmberColour, phase));
        }
    }

    // 0 at the release, 1 at the impact.
    private static float Fallen(in LookFrame frame)
    {
        float release = frame.Mark(Release);
        return Math.Clamp((frame.Age - release) / (frame.Mark(Impact) - release), 0f, 1f);
    }

    // The star's middle: faster and faster.
    private static Vector3 Star(Vector3 ground, float fallen) =>
        ground + new Vector3(0f, (Height * (1f - (fallen * fallen))) + AboveGround, 0f);

    private static FxInstance Upright(Vector3 place, float half, float cell, Vector3 colour, float cover = 0f) => new()
    {
        Position = place,
        HalfSize = half,
        Color = FxInstance.PackColor(colour.X, colour.Y, colour.Z, cover),
        Frame = cell
    };
}

using Dream.Rendering.Effects;
using Dream.Simulation.SkillContracts;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects.Looks;

// The look of Frost Nova: pale motes drawn in to the body, then one ring of cuts that is the hit itself, ice that
// stands up in two rows where the ring has passed, sparks outwards and a faint film of frost that stays. All of it
// but the motes lies around the place of the burst.
public static class FrostNovaLook
{
    private const int Burst = 0, Full = 1, Over = 2;            // of the marks: the strike, the full ring and the end
    private const int FirstFilm = 2;                            // of the cues

    private const float RingTurn = 0.2f, RingStrength = 0.74f;
    private const float RingFade = 14f / 64f;
    private const float SmallestRing = 0.25f;

    private const float DesignRadius = 5f;                      // the hit radius the rows and the film are laid out for
    private const int Shards = 12;
    private const int FirstShardPlace = 9;                      // after those of the ring
    private const float ShardLean = 0.42f;
    private const float ShardBias = 0.1f;
    private const float ShardRise = 2.6f / 64f, ShardShown = 1.2f / 64f;
    private const float ShardFadeAfter = 6f / 64f;

    // The two rows, outer and inner: how far out, and how large.
    private static readonly float[] RowRadius = [4.62f, 3.15f];
    private static readonly float[] RowHalf = [0.345f, 0.27f];

    private const int Motes = 10, Sparks = 10;
    private const float FilmSeconds = 1.5f, FilmLift = 0.035f;
    private const float LightSeconds = 0.35f;

    internal static int MarksNeeded() => Over + 1;

    // The motes, the burst and one for each piece of the film.
    internal static int CueCount() => FirstFilm + SkillCells.FilmPieces.Length;

    internal static float CueSeconds(int cue, in LookFrame frame)
    {
        if (cue == 0)
        {
            return 0f;
        }

        float burst = frame.Mark(Burst);
        return cue < FirstFilm
            ? burst
            : burst + ((frame.Mark(Full) - burst) * SkillCells.FilmPieces[cue - FirstFilm].Share);
    }

    internal static void Cue(int cue, in LookFrame frame, ISkillFxStage stage)
    {
        FxRandom random = frame.Random(cue);
        if (cue == 0)
        {
            stage.Sound(SkillSound.FrostNovaCast, frame.Body, 1f, frame.Pitch);
            DrawIn(in frame, stage, ref random);
            return;
        }

        Vector3 feet = LeapSlamLook.Feet(frame.ReleaseEye);
        if (cue < FirstFilm)
        {
            stage.Sound(SkillSound.FrostNovaImpact, feet, 1f, frame.Pitch);
            for (int i = 0; i < Sparks; i++)
            {
                float angle = (i * MathF.Tau / Sparks) + random.Range(-0.2f, 0.2f);
                (float sin, float cos) = MathF.SinCos(angle);
                Vector3 outwards = new(cos, 0f, sin);
                LeapSlamLook.Spark(
                    in frame, stage, ref random, Motes + i, feet + (outwards * 0.5f), SkillColours.Frost * 0.95f,
                    outwards, 0.15f, 0.12f);
            }

            return;
        }

        int piece = cue - FirstFilm;
        if (frame.Takes(Motes + Sparks + piece))
        {
            stage.Emit(Film(in frame, feet, piece));
        }
    }

    // The ring, where the hit is at this moment.
    internal static void WriteCore(in LookFrame frame, HeldQuads into)
    {
        float radius = SkillShapes.RingRadius(frame.Skill, frame.Ticks);
        float fade = 1f - Math.Clamp((frame.Age - frame.Mark(Full)) / RingFade, 0f, 1f);
        if (!(radius > SmallestRing && fade > 0f))
        {
            return;
        }

        Vector3 centre = LeapSlamLook.OnGround(in frame, LeapSlamLook.Feet(frame.ReleaseEye), frame.Skill.Radius);
        LeapSlamLook.AddBlowRing(
            in frame, into, centre, radius, RingTurn,
            SkillColours.Frost * (RingStrength * MathF.Pow(fade, 1.6f)));
    }

    // The ice. Six shards at half.
    internal static void WriteExtras(in LookFrame frame, HeldQuads into)
    {
        if (frame.Detail == LookDetail.Core || frame.Room == LookRoom.Least)
        {
            return;
        }

        float burst = frame.Mark(Burst), full = frame.Mark(Full), over = frame.Mark(Over);
        float from = full + ShardFadeAfter;
        float strength = MathF.Pow(1f - Math.Clamp((frame.Age - from) / (over - from), 0f, 1f), 1.2f);
        if (!(frame.Age >= burst && strength > 0f))
        {
            return;
        }

        float reach = frame.Skill.Radius / DesignRadius;
        Vector3 feet = LeapSlamLook.Feet(frame.ReleaseEye);
        FxRandom random = frame.Random(CueCount());
        for (int i = 0; i < Shards; i++)
        {
            int row = i % 2;
            float angle = 0.46f + (i * MathF.Tau / Shards) + random.Range(-0.11f, 0.11f);
            float distance = (RowRadius[row] * reach) + random.Range(-0.175f, 0.175f);
            float size = RowHalf[row] * random.Range(0.86f, 1f);

            // At half every second pair, so that both rows stay.
            if (frame.Detail != LookDetail.Full && i % 4 >= 2)
            {
                continue;
            }

            float passed = burst + ((full - burst) * RowRadius[row] / DesignRadius);
            float since = frame.Age - passed;
            if (!(since >= 0f))
            {
                continue;
            }

            (float sin, float cos) = MathF.SinCos(angle);
            Vector3 place = feet + new Vector3(cos * distance, 0f, sin * distance);
            if (!frame.Memory.TryHeight(FirstShardPlace + i, place + new Vector3(0f, 0.85f, 0f), out float y))
            {
                continue;
            }

            float half = size * MathF.Min(1f, (since + ShardShown) / ShardRise);
            Vector3 up = new Vector3(cos * ShardLean, 1f, sin * ShardLean).Normalized();
            into.TryAdd(Shard(
                new Vector3(place.X, y, place.Z) + (up * (half * 0.8f)), up, half, i, strength, in frame));
        }
    }

    // A flash at the burst.
    internal static bool TryLight(in LookFrame frame, out LookLight light)
    {
        light = default;
        float since = frame.Age - frame.Mark(Burst);
        if (!(since >= 0f && since < LightSeconds && frame.Flashes > 0f))
        {
            return false;
        }

        light = new LookLight(
            LeapSlamLook.Feet(frame.ReleaseEye) + new Vector3(0f, 0.5f, 0f), 4.4f,
            SkillColours.Frost * (1.4f * (1f - (since / LightSeconds)) * frame.Flashes));
        return true;
    }

    private static FxInstance Shard(
        Vector3 place, Vector3 up, float half, int variant, float strength, in LookFrame frame)
    {
        SkillCell cell = SkillCells.Shard(variant, frame.Night);
        Vector3 colour = cell.Colour * strength;
        float x = Vector3.Dot(up, frame.Basis.Right), y = Vector3.Dot(up, frame.Basis.Up);
        return new FxInstance
        {
            Position = place,
            HalfSize = half,
            Color = FxInstance.PackColor(colour.X, colour.Y, colour.Z, cell.Cover * strength),
            Rotation = MathF.Atan2(y, x) - (MathF.PI / 2f) + cell.Turn,
            Frame = cell.Frame,
            DepthBias = ShardBias
        };
    }

    // Pale motes around the body that reach it as it bursts.
    private static void DrawIn(in LookFrame frame, ISkillFxStage stage, ref FxRandom random)
    {
        float seconds = frame.Mark(Burst) - frame.Age;
        if (!frame.HasBody || !(seconds > 0f))
        {
            return;
        }

        Vector3 feet = LeapSlamLook.Feet(frame.Eye);
        for (int i = 0; i < Motes; i++)
        {
            (float sin, float cos) = MathF.SinCos(random.Range(0f, MathF.Tau));
            float distance = random.Range(1f, 1.6f);
            Vector3 place = feet + new Vector3(cos * distance, random.Range(0.2f, 0.9f), sin * distance);
            float speed = distance * 0.9f / seconds;
            if (frame.Takes(i))
            {
                stage.Emit(GroundFigures.Ember(
                    place, new Vector3(-cos * speed, 0f, -sin * speed), 0.05f, seconds, SkillColours.Frost * 0.8f,
                    0f) with
                {
                    Frame = (float)FxFrame.Dust0 + (i & 3),
                    EndHalfSize = 0.03f,
                    Gravity = 0f,
                    Drag = 0f,
                    Sway = 0f
                });
            }
        }
    }

    // A flat particle that lies where its cells say.
    private static FxParticle Film(in LookFrame frame, Vector3 feet, int piece)
    {
        FilmPiece laid = SkillCells.FilmPieces[piece];
        SkillCell cell = SkillCells.Film(piece, frame.Night);
        float reach = frame.Skill.Radius / DesignRadius;
        (float sin, float cos) = MathF.SinCos(laid.Angle);
        float ground = LeapSlamLook.OnGround(in frame, feet, frame.Skill.Radius).Y;
        return new FxParticle
        {
            Kind = FxParticleKind.Ring,
            Position = new Vector3(
                feet.X + (cos * laid.Distance * reach), ground + FilmLift, feet.Z + (sin * laid.Distance * reach)),
            Life = FilmSeconds,
            StartHalfSize = laid.Half * reach,
            EndHalfSize = laid.Half * reach,
            Rotation = laid.Angle + cell.Turn,
            Frame = cell.Frame,
            Color = new OpenTK.Mathematics.Vector4(cell.Colour, SkillCells.FlatCover(cell.Cover, frame.Night))
        };
    }
}

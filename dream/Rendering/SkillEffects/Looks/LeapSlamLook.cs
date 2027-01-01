using Dream.Rendering.Effects;
using Dream.Simulation.SkillContracts;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects.Looks;

// The look of Leap Slam: dust at the take-off, an earth coloured ribbon behind the body, and where it comes down
// a ring of cuts out to the hit radius, a flash, sparks, dust, clods and a star of cracks. It also holds what the
// other blows into the ground share with it: the debris of a blow and the height of a ring.
public static class LeapSlamLook
{
    private const int TakeOff = 0, Landing = 3;       // of the marks: Depart and Arrive

    private const float EyeAboveFeet = 0.85f;
    private const float RingSeconds = 0.42f;
    private const float OpenSeconds = 0.13f;
    private const float RingStart = 0.7f;
    private const float RingTurn = 0.13f;
    private const float FlashSeconds = 0.12f;
    private const float LightSeconds = 0.25f;
    private const float RibbonSeconds = 12f / 64f;
    private const float RibbonAboveBody = 0.05f;     // 0.55 m above the feet
    private const float CrackRadius = 2.5f;          // the hit radius at which cracks have their lengths
    private const int CrackPlaces = 9;               // after those of the ring

    private static readonly Vector3 RibbonColour = new(0.26f, 0.22f, 0.18f);

    internal static int MarksNeeded() => Landing + 1;

    internal static int CueCount() => 2;

    internal static float CueSeconds(int cue, in LookFrame frame) => frame.Mark(cue == 0 ? TakeOff : Landing);

    internal static void Cue(int cue, in LookFrame frame, ISkillFxStage stage)
    {
        FxRandom random = frame.Random(cue);
        Vector3 ahead = frame.Cast.Direction == Vector3.Zero ? Vector3.UnitZ : frame.Cast.Direction;
        if (cue == 0)
        {
            Vector3 feet = Feet(frame.ReleaseEye);
            stage.Sound(SkillSound.LeapSlamCast, frame.Body, 1f, frame.Pitch);

            // Six puffs against the direction, and two clods.
            float back = MathF.Atan2(-ahead.Z, -ahead.X);
            for (int i = 0; i < 6; i++)
            {
                Puff(in frame, stage, ref random, i, feet, back + ((i - 2.5f) * 0.35f), 1f, 0.6f, 0.17f);
            }

            for (int i = 0; i < 2; i++)
            {
                Vector3 velocity = new(
                    random.Range(-1f, 1f) - (ahead.X * 1.5f), random.Range(1.5f, 2.4f),
                    random.Range(-1f, 1f) - (ahead.Z * 1.5f));
                if (frame.Takes(6 + i))
                {
                    stage.Emit(GroundFigures.Clod(feet + new Vector3(0f, 0.1f, 0f), velocity, 0.07f, 0.55f, frame.Night, i));
                }
            }

            return;
        }

        Vector3 ground = Feet(frame.LandingEye);
        stage.Sound(SkillSound.LeapSlamImpact, ground, 1f, frame.Pitch);
        if (frame.Cast.IsLocal)
        {
            stage.Kick(-Vector3.UnitY, 0.70f, 0.22f);
        }

        Debris(in frame, stage, ref random, ground, 12, 12, SkillColours.Dawn);
    }

    internal static void WriteCore(in LookFrame frame, HeldQuads into)
    {
        float since = frame.Age - frame.Mark(Landing);
        if (!(since >= 0f && since < RingSeconds))
        {
            return;
        }

        float full = SkillShapes.HitRadius(frame.Skill);
        float open = 1f - MathF.Pow(1f - Math.Clamp(since / OpenSeconds, 0f, 1f), 2f);
        float radius = RingStart + ((full - RingStart) * open);
        float fade = MathF.Pow(1f - Math.Clamp((since - 0.10f) / 0.32f, 0f, 1f), 1.2f);
        Vector3 centre = OnGround(in frame, Feet(frame.LandingEye), full);
        AddBlowRing(in frame, into, centre, radius, RingTurn, SkillColours.Dawn * (0.72f * fade));
    }

    internal static void WriteExtras(in LookFrame frame, HeldQuads into)
    {
        if (frame.Detail == LookDetail.Core)
        {
            return;
        }

        WriteRibbon(in frame, into);

        float since = frame.Age - frame.Mark(Landing);
        if (since >= 0f && since < FlashSeconds && frame.Flashes > 0f)
        {
            Vector3 centre = OnGround(in frame, Feet(frame.LandingEye), SkillShapes.HitRadius(frame.Skill));
            into.TryAdd(Flat(
                centre + new Vector3(0f, 0.06f, 0f), 1.15f, GroundFigures.StarCell,
                SkillColours.Dawn * (0.85f * (1f - (since / FlashSeconds)) * frame.Flashes), 0.5f));
        }
    }

    internal static bool TryLight(in LookFrame frame, out LookLight light)
    {
        light = default;
        float since = frame.Age - frame.Mark(Landing);
        if (!(since >= 0f && since < LightSeconds && frame.Flashes > 0f))
        {
            return false;
        }

        Vector3 centre = OnGround(in frame, Feet(frame.LandingEye), SkillShapes.HitRadius(frame.Skill));
        light = new LookLight(
            centre + new Vector3(0f, 0.6f, 0f), 5.2f,
            SkillColours.Dawn * (1.6f * (1f - (since / LightSeconds)) * frame.Flashes));
        return true;
    }

    // A place of a flat ring: the height of the ring there once it is probed, until then that of its middle, and
    // without that the one given.
    internal static Vector3 OnGround(in LookFrame frame, Vector3 feet, float radius)
    {
        Vector3 near = feet + new Vector3(0f, EyeAboveFeet, 0f);
        if (!frame.Memory.TryRingHeight(near, radius, out float y) && !frame.Memory.TryHeight(0, near, out y))
        {
            y = feet.Y;
        }

        return new Vector3(feet.X, y, feet.Z);
    }

    internal static Vector3 Feet(Vector3 eye) => eye - new Vector3(0f, EyeAboveFeet, 0f);

    // The ring of a blow: twelve cuts in full, eight at half, and beads where there is no room or only the core.
    internal static void AddBlowRing(
        in LookFrame frame, HeldQuads into, Vector3 centre, float radius, float turn, Vector3 colour)
    {
        if (frame.Room == LookRoom.Least || frame.Detail == LookDetail.Core)
        {
            GroundFigures.AddBeads(into, centre, radius, 8, turn, colour);
        }
        else
        {
            GroundFigures.AddCutRing(
                into, centre, radius, frame.Detail == LookDetail.Full ? 12 : 8, turn, 1.06f, colour);
        }
    }

    // A quad that lies on the ground and only adds light.
    internal static FxInstance Flat(Vector3 place, float half, float cell, Vector3 colour, float bias) => new()
    {
        Position = place,
        HalfSize = half,
        Color = FxInstance.PackColor(colour.X, colour.Y, colour.Z, 0f),
        Frame = cell,
        DepthBias = bias,
        Stretch = FxInstance.GroundAligned
    };

    // What a blow into the ground throws up around its middle: sparks, dust outwards, 8 clods and 8 cracks, as the
    // particles from number 8 on.
    internal static void Debris(
        in LookFrame frame, ISkillFxStage stage, ref FxRandom random, Vector3 ground, int sparks, int puffs,
        Vector3 sparkColour)
    {
        int number = 8;
        for (int i = 0; i < sparks; i++)
        {
            Spark(in frame, stage, ref random, number++, ground, sparkColour, Vector3.Zero, 1f, 0.45f);
        }

        for (int i = 0; i < puffs; i++)
        {
            float angle = (i * MathF.Tau / puffs) + random.Range(-0.2f, 0.2f);
            Puff(in frame, stage, ref random, number++, ground, angle, 1.6f, 0.9f, 0.20f);
        }

        for (int i = 0; i < 8; i++)
        {
            float angle = (i * MathF.Tau / 8f) + random.Range(-0.25f, 0.25f);
            (float sin, float cos) = MathF.SinCos(angle);
            float speed = random.Range(1.4f, 2.6f);
            Vector3 velocity = new(cos * speed, random.Range(2f, 3.6f), sin * speed);
            float life = random.Range(0.45f, 0.65f);
            if (frame.Takes(number++))
            {
                stage.Emit(GroundFigures.Clod(
                    ground + new Vector3(cos * 0.35f, 0.1f, sin * 0.35f), velocity, 0.125f, life, frame.Night, i));
            }
        }

        // A star of cracks from the middle, longer for a wider blow.
        float reach = MathF.Sqrt(SkillShapes.HitRadius(frame.Skill) / CrackRadius);
        for (int i = 0; i < 8; i++)
        {
            float angle = (i * MathF.Tau / 8f) + random.Range(-0.22f, 0.22f);
            float length = random.Range(0.8f, 1.3f) * reach;
            (float sin, float cos) = MathF.SinCos(angle);
            Vector3 middle = ground + new Vector3(cos * length * 0.62f, EyeAboveFeet, sin * length * 0.62f);
            if (!frame.Takes(number++))
            {
                continue;
            }

            if (!frame.Memory.TryHeight(CrackPlaces + i, middle, out float y) &&
                !frame.Memory.TryHeight(0, ground + new Vector3(0f, EyeAboveFeet, 0f), out y))
            {
                y = ground.Y;
            }

            stage.Emit(GroundFigures.Crack(new Vector3(ground.X, y, ground.Z), angle, length, 6f, i, frame.Night));
        }
    }

    internal static void Spark(
        in LookFrame frame, ISkillFxStage stage, ref FxRandom random, int number, Vector3 ground, Vector3 colour,
        Vector3 along, float cone, float rise)
    {
        (float sin, float cos) = MathF.SinCos(random.Range(0f, MathF.Tau));
        Vector3 way = new Vector3(cos * cone, random.Range(0.2f, 1f) * rise * 2f, sin * cone) + (along * 1.3f);
        Vector3 velocity = way.Normalized() * random.Range(3.5f, 7f);
        float life = random.Range(0.22f, 0.45f);
        Vector3 own = colour * random.Range(0.75f, 0.95f);
        if (frame.Takes(number))
        {
            stage.Emit(GroundFigures.Spark(ground + new Vector3(0f, 0.15f, 0f), velocity, 0.094f, life, own));
        }
    }

    // A puff of dust thrown low along an angle on the ground.
    internal static void Puff(
        in LookFrame frame, ISkillFxStage stage, ref FxRandom random, int number, Vector3 ground, float angle,
        float spread, float rise, float half)
    {
        (float sin, float cos) = MathF.SinCos(angle);
        float speed = random.Range(0.8f, 1.8f) * spread;
        Vector3 place = ground + new Vector3(cos * 0.12f, 0.10f + random.Range(0f, 0.08f), sin * 0.12f);
        Vector3 velocity = new(cos * speed, random.Range(0.3f, 1f) * rise, sin * speed);
        float life = random.Range(0.45f, 0.78f);
        float size = half * random.Range(0.75f, 1f);
        if (frame.Takes(number))
        {
            stage.Emit(GroundFigures.Puff(place, velocity, size, life, frame.Night, number));
        }
    }

    // Through the last places of the body, as long as it flies and a little after.
    private static void WriteRibbon(in LookFrame frame, HeldQuads into)
    {
        float age = frame.BodyAge;
        float landing = frame.Mark(Landing);
        if (!frame.HasBody || !(age >= frame.Mark(TakeOff) && age < landing + RibbonSeconds))
        {
            return;
        }

        float fade = 1f - Math.Clamp((age - landing) / RibbonSeconds, 0f, 1f);
        int pieces = Math.Min(frame.Detail == LookDetail.Full ? 8 : 4, frame.Memory.PlaceCount);
        Vector3 lift = new(0f, RibbonAboveBody, 0f);
        into.Strength = frame.BodyFade;
        Vector3 from = frame.Body;
        for (int i = 0; i < pieces; i++)
        {
            Vector3 to = frame.Memory.PlaceBefore(i);
            if ((from - to).LengthSquared >= 0.02f * 0.02f)
            {
                GroundFigures.AddLine(
                    into, from + lift, to + lift, 0.20f * (1f - (i / 12f)), (float)FxFrame.Trail,
                    RibbonColour * (MathF.Pow(1f - (i / 8f), 1.2f) * fade), frame.Basis);
            }

            from = to;
        }

        into.Strength = frame.Fade;
    }
}

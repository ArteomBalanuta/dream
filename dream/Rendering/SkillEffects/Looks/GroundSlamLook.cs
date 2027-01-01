using Dream.Rendering.Effects;
using Dream.Simulation.SkillContracts;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects.Looks;

// The look of Ground Slam: a flash where the weapon lands, and a wave down the lane. A bowed edge runs with the
// front of the hit, the sides of the lane glow behind it, clods rise and sink in its twelve pieces, and one torn
// seam of cracks stays. Every piece stands on the ground found for it; a piece without ground is left out. A cast
// without a direction strikes nothing and is only heard.
public static class GroundSlamLook
{
    private const int Blow = 0, WaveEnd = 1;          // of the marks: Strike and WaveEnd

    private const int Pieces = 12;
    private const int SeamPlaces = 12;                // after those of the clods
    private const int SeamStream = 100;
    private const float EyeAboveFeet = 0.85f;
    private const float WeaponEnd = 1f;               // metres ahead at which the weapon lands
    private const float EdgeSeconds = 12f / 64f;      // it fades for this long after the wave has ended
    private const float EchoSeconds = 0.027f;
    private const float ClodSeconds = 0.35f;
    private const float FlashSeconds = 0.10f;
    private const float LightFadeSeconds = 8f / 64f;
    private const float DesignRange = 8f, DesignWidth = 2.4f;    // the lane the offsets below are for

    // Of the clods to the sides, and of the echoes and clods their strength and size.
    private static readonly float[] Stagger = [-0.62f, 0.42f, -0.10f, 0.74f, -0.80f, 0.18f];
    private static readonly float[] ClodHalf = [0.21f, 0.15f, 0.18f];
    private static readonly float[] EdgeStrength = [0.74f, 0.30f, 0.14f];

    internal static int MarksNeeded() => WaveEnd + 1;

    // The sound at the start, the blow, and one for each piece of the lane.
    internal static int CueCount() => 2 + Pieces;

    internal static float CueSeconds(int cue, in LookFrame frame) => cue switch
    {
        0 => 0f,
        1 => frame.Mark(Blow),
        _ => Reached(in frame, Distance(in frame, cue - 2, 0.5f))
    };

    internal static void Cue(int cue, in LookFrame frame, ISkillFxStage stage)
    {
        Vector3 aim = frame.Cast.Direction;
        if (cue == 0)
        {
            stage.Sound(SkillSound.GroundSlamCast, frame.Body, 1f, frame.Pitch);
            return;
        }

        if (cue == 1)
        {
            stage.Sound(SkillSound.GroundSlamImpact, At(in frame, WeaponEnd, 0f), 1f, frame.Pitch);
        }

        if (aim == Vector3.Zero)
        {
            return;
        }

        FxRandom random = frame.Random(cue);
        if (cue > 1)
        {
            Piece(cue - 2, in frame, stage, ref random);
            return;
        }

        if (frame.Cast.IsLocal)
        {
            stage.Kick(aim, 0.60f, 0.20f);
        }

        if (!TrySeamHeight(in frame, PieceAt(in frame, WeaponEnd), out float y))
        {
            return;
        }

        Vector3 head = At(in frame, WeaponEnd, 0f) with { Y = y };
        for (int i = 0; i < 10; i++)
        {
            LeapSlamLook.Spark(in frame, stage, ref random, i, head, SkillColours.Dawn, aim, 0.7f, 0.4f);
        }

        for (int i = 0; i < 6; i++)
        {
            LeapSlamLook.Puff(
                in frame, stage, ref random, 10 + i, head, random.Range(0f, MathF.Tau), 1.2f, 0.6f, 0.17f);
        }
    }

    // The running edge.
    internal static void WriteCore(in LookFrame frame, HeldQuads into)
    {
        if (!TryWave(in frame, out float fade))
        {
            return;
        }

        if (frame.Room == LookRoom.Least)
        {
            Beads(in frame, into, SkillColours.Dawn * (EdgeStrength[0] * fade));
            return;
        }

        float half = frame.Skill.Width / 1.48f;
        float turn = Heading(frame.Cast.Direction) + (MathF.PI / 2f);
        int edges = frame.Detail == LookDetail.Full ? EdgeStrength.Length : 1;
        for (int i = 0; i < edges; i++)
        {
            float age = frame.Age - (i * EchoSeconds);
            float front = Front(in frame, age);
            if (age < frame.Mark(Blow) || !TrySeamHeight(in frame, PieceAt(in frame, front), out float y))
            {
                continue;
            }

            // The middle of the bow lies on the front.
            Vector3 place = At(in frame, front - (SlashCellShape.MiddleDrop * half), 0f) with { Y = y + 0.06f };
            FxInstance edge = LeapSlamLook.Flat(
                place, half, GroundFigures.SlashCell, SkillColours.Dawn * (EdgeStrength[i] * fade), 0f);
            edge.Rotation = turn;
            into.TryAdd(in edge);
        }
    }

    // The borders of the lane, the clods and the flash.
    internal static void WriteExtras(in LookFrame frame, HeldQuads into)
    {
        if (frame.Cast.Direction == Vector3.Zero || !(frame.Age >= frame.Mark(Blow)))
        {
            return;
        }

        if (TryWave(in frame, out float fade) && frame.Detail != LookDetail.Core)
        {
            Borders(in frame, into, fade);
        }

        Clods(in frame, into);

        float since = frame.Age - frame.Mark(Blow);
        if (frame.Detail != LookDetail.Core && since < FlashSeconds && frame.Flashes > 0f &&
            TrySeamHeight(in frame, PieceAt(in frame, WeaponEnd), out float y))
        {
            into.TryAdd(LeapSlamLook.Flat(
                At(in frame, WeaponEnd, 0f) with { Y = y + 0.07f }, 0.80f, GroundFigures.StarCell,
                SkillColours.Dawn * (0.85f * (1f - (since / FlashSeconds)) * frame.Flashes), 0.4f));
        }
    }

    // With the blow, and then along with the front.
    internal static bool TryLight(in LookFrame frame, out LookLight light)
    {
        light = default;
        float blow = frame.Mark(Blow), end = frame.Mark(WaveEnd);
        if (frame.Cast.Direction == Vector3.Zero || !(frame.Age >= blow && frame.Age < end + LightFadeSeconds) ||
            !(frame.Flashes > 0f))
        {
            return false;
        }

        float distance = MathF.Max(Front(in frame, frame.Age), WeaponEnd);
        if (!TrySeamHeight(in frame, PieceAt(in frame, distance), out float y))
        {
            return false;
        }

        float travelled = Math.Clamp((frame.Age - blow) / (end - blow), 0f, 1f);
        float after = Math.Clamp((frame.Age - end) / LightFadeSeconds, 0f, 1f);
        light = new LookLight(
            At(in frame, distance, 0f) with { Y = y + 0.55f }, 4.6f,
            SkillColours.Dawn * (1.2f * (1f - (0.55f * travelled)) * (1f - after) * frame.Flashes));
        return true;
    }

    // One piece as the front reaches it: its crack of the seam, dust, and a thrown clod in every second piece.
    private static void Piece(int piece, in LookFrame frame, ISkillFxStage stage, ref FxRandom random)
    {
        Vector3 start = Seam(in frame, piece, out float angle);
        if (!TrySeamHeight(in frame, piece, out float y))
        {
            return;
        }

        float step = 0.62f * frame.Skill.Range / DesignRange;
        (float sin, float cos) = MathF.SinCos(angle);
        if (frame.Takes(34 + piece))
        {
            stage.Emit(GroundFigures.Crack(
                new Vector3(start.X - (cos * 0.02f), y, start.Z - (sin * 0.02f)), angle, step * 1.12f, 6f, piece,
                frame.Night));
        }

        float distance = Distance(in frame, piece, 0.5f);
        float wide = frame.Skill.Width / DesignWidth;
        float heading = Heading(frame.Cast.Direction);
        Vector3 place = At(in frame, distance, random.Range(-1f, 1f) * wide) with { Y = y };
        LeapSlamLook.Puff(
            in frame, stage, ref random, 16 + piece, place, heading + random.Range(-1.5f, 1.5f), 1f, 0.9f, 0.19f);

        if (piece % 2 != 0)
        {
            return;
        }

        Vector3 aim = frame.Cast.Direction;
        Vector3 from = At(in frame, distance, random.Range(-0.7f, 0.7f) * wide) with { Y = y + 0.1f };
        Vector3 velocity = new(
            (aim.X * 1.2f) + random.Range(-0.8f, 0.8f), random.Range(1.8f, 3f),
            (aim.Z * 1.2f) + random.Range(-0.8f, 0.8f));
        float life = random.Range(0.45f, 0.6f);
        if (frame.Takes(28 + (piece / 2)))
        {
            stage.Emit(GroundFigures.Clod(from, velocity, 0.115f, life, frame.Night, piece));
        }
    }

    // Where the crack of a piece begins: each where the one before ended, turned left and right in turn.
    private static Vector3 Seam(in LookFrame frame, int piece, out float angle)
    {
        FxRandom random = frame.Random(SeamStream);
        float step = 0.62f * frame.Skill.Range / DesignRange;
        float heading = Heading(frame.Cast.Direction);
        Vector3 at = At(in frame, 0.75f, 0f);
        angle = heading;
        for (int i = 0; i <= piece; i++)
        {
            float turn = random.Range(12f, 29f) * (MathF.PI / 180f);
            angle = heading + (i % 2 == 0 ? -turn : turn);
            if (i < piece)
            {
                (float sin, float cos) = MathF.SinCos(angle);
                at += new Vector3(cos * step, 0f, sin * step);
            }
        }

        return at;
    }

    // The ground of a piece of the lane, found where its crack begins.
    private static bool TrySeamHeight(in LookFrame frame, int piece, out float y)
    {
        Vector3 near = Seam(in frame, piece, out _) + new Vector3(0f, EyeAboveFeet, 0f);
        return frame.Memory.TryHeight(SeamPlaces + piece, near, out y);
    }

    private static void Borders(in LookFrame frame, HeldQuads into, float fade)
    {
        float front = Front(in frame, frame.Age);
        float length = frame.Skill.Range * (1.95f / DesignRange);
        float side = (frame.Skill.Width * 0.5f) - 0.02f;
        for (int i = 0; i < 4; i++)
        {
            // Half the detail: the second and the last.
            if (frame.Detail != LookDetail.Full && i % 2 == 0)
            {
                continue;
            }

            float from = (frame.Skill.Range * (0.3f / DesignRange)) + (i * length);
            float to = from + length;

            // Lit as the edge passes, gone when it is 4.8 m further.
            float lit = Math.Clamp(front - from, 0f, 1f) *
                (1f - Math.Clamp((front - to - 1.2f) / 3.6f, 0f, 1f)) * fade;
            if (!(lit > 0.02f) || !TrySeamHeight(in frame, PieceAt(in frame, (from + to) * 0.5f), out float y))
            {
                continue;
            }

            float reached = MathF.Min(to, MathF.Max(front, from + 0.6f));
            for (int hand = -1; hand <= 1; hand += 2)
            {
                GroundFigures.AddCut(
                    into, At(in frame, from, hand * side) with { Y = y }, At(in frame, reached, hand * side) with { Y = y },
                    hand > 0, SkillColours.Dawn * (0.30f * lit));
            }
        }
    }

    private static void Clods(in LookFrame frame, HeldQuads into)
    {
        float wide = frame.Skill.Width / DesignWidth;
        for (int i = 0; i < Pieces; i++)
        {
            // Below full detail six, left and right in turn.
            if (frame.Detail != LookDetail.Full && i % 4 is 1 or 2)
            {
                continue;
            }

            float distance = Distance(in frame, i, 0.6f);
            float u = (frame.Age - Reached(in frame, distance)) / ClodSeconds;
            if (!(u >= 0f && u < 1f))
            {
                continue;
            }

            Vector3 place = At(in frame, distance, Stagger[i % Stagger.Length] * wide);
            if (!frame.Memory.TryHeight(i, place + new Vector3(0f, EyeAboveFeet, 0f), out float y))
            {
                continue;
            }

            float rise = (2f * MathF.Min((u * 1.15f) + 0.16f, 1f)) - 1f;
            float height = 0.5f * (1f - (rise * rise));
            SkillCell cell = SkillCells.Clod(i, frame.Night);
            float left = 1f - (u * u * u);
            into.TryAdd(new FxInstance
            {
                Position = place with { Y = y + height - 0.05f },
                HalfSize = ClodHalf[i % ClodHalf.Length] + (0.05f * MathF.Min(1f, u * 3f)),
                Color = FxInstance.PackColor(
                    cell.Colour.X * left, cell.Colour.Y * left, cell.Colour.Z * left, cell.Cover * left),
                Rotation = cell.Turn + (i * 1.7f),
                Frame = cell.Frame,
                DepthBias = 0.2f
            });
        }
    }

    // Eight beads on the edge, where there is hardly any room.
    private static void Beads(in LookFrame frame, HeldQuads into, Vector3 colour)
    {
        float front = Front(in frame, frame.Age);
        if (!TrySeamHeight(in frame, PieceAt(in frame, front), out float y))
        {
            return;
        }

        float bow = (SlashCellShape.MiddleDrop - SlashCellShape.TipDrop) * frame.Skill.Width / 1.48f;
        for (int i = 0; i < 8; i++)
        {
            float across = (i / 3.5f) - 1f;          // -1 .. 1
            Vector3 place = At(in frame, front - (bow * across * across), across * frame.Skill.Width * 0.45f);
            into.TryAdd(LeapSlamLook.Flat(place with { Y = y + 0.05f }, 0.25f, (float)FxFrame.HaloCore, colour, 0f));
        }
    }

    // From the blow until the edge has faded.
    private static bool TryWave(in LookFrame frame, out float fade)
    {
        fade = 1f - Math.Clamp((frame.Age - frame.Mark(WaveEnd)) / EdgeSeconds, 0f, 1f);
        return frame.Cast.Direction != Vector3.Zero && frame.Age >= frame.Mark(Blow) && fade > 0f;
    }

    private static float Front(in LookFrame frame, float age) =>
        SkillShapes.WaveFront(frame.Skill, age * 64f);

    private static float Distance(in LookFrame frame, int piece, float within) =>
        (piece + within) * frame.Skill.Range / Pieces;

    private static int PieceAt(in LookFrame frame, float distance) =>
        Math.Clamp((int)(distance * Pieces / frame.Skill.Range), 0, Pieces - 1);

    // When the front gets there: it starts half the width ahead and ends at the range.
    private static float Reached(in LookFrame frame, float distance)
    {
        float start = MathF.Min(frame.Skill.Width * 0.5f, frame.Skill.Range);
        float share = Math.Clamp((distance - start) / MathF.Max(frame.Skill.Range - start, 0.001f), 0f, 1f);
        float blow = frame.Mark(Blow);
        return blow + ((frame.Mark(WaveEnd) - blow) * share);
    }

    // So far down the lane from the feet at the blow, and so far to its right.
    private static Vector3 At(in LookFrame frame, float distance, float aside)
    {
        Vector3 aim = frame.Cast.Direction;
        Vector3 right = new(-aim.Z, 0f, aim.X);
        return LeapSlamLook.Feet(frame.ReleaseEye) + (aim * distance) + (right * aside);
    }

    private static float Heading(Vector3 direction) => MathF.Atan2(direction.Z, direction.X);
}

using Dream.Rendering.Effects;
using OpenTK.Mathematics;

namespace Dream.Rendering.SkillEffects;

// The ring cell: a band whose bright line lies inside the edge at which it has fallen to a fifth.
internal static class SkillRing
{
    public const float OuterFraction = 21f / 32f;
}

// The slash cell as painted, in halves of the quad: a bow towards local -Y.
internal static class SlashCellShape
{
    public const float HalfChord = 0.75f;       // the tips lie this far either side of the middle along local X
    public const float TipDrop = 0.5f / 32f;    // how far below the centre the bright line is at the tips
    public const float MiddleDrop = 3.5f / 32f; // and in the middle of the bow
    public const float CentreInset = 0.155f;    // a quad of a ring lies this far inside the radius
}

// Figures on the ground that several looks share. Pure functions. Angles are those of the flat quads:
// 0 is +X, growing towards +Z. A figure lies Lift above the height it is given.
public static class GroundFigures
{
    internal const float StarCell = 28f, SlashCell = 29f;
    internal const float Lift = 0.04f;
    internal const float MaxPiece = 4.7f;

    // Nothing of a skill is this large or this far away: such a value is nonsense.
    private const float MaxLength = 1000f;
    private const float MaxPlace = 1e6f;

    private const int MaxCuts = 64;
    private const float BeadHalf = 0.25f;
    private const float LineBias = 0.3f;

    // Of a line piece: the trail cell is at its full strength over this share of the quad, and a piece
    // overlaps its neighbour.
    private const float PlateauFraction = 0.625f;
    private const float PieceOverlap = 1.35f;

    private const float DustHalfMost = 0.345f;
    private const float DustGrowth = 1.8f;

    // A ring of count flat cuts on a radius, colourless. Returns how many quads were written into the span: 0,
    // and nothing is written, when it is too short or a value is nonsense.
    public static int CutRing(Vector3 centre, float radius, int count, float turn, float fill, Span<FxInstance> into)
    {
        if (count <= 0 || count > into.Length || !IsPlace(centre) || !IsLength(radius) || !IsLength(fill) ||
            !float.IsFinite(turn))
        {
            return 0;
        }

        float chord = 2f * radius * MathF.Sin(MathF.PI / count) * fill;
        float half = chord / (2f * SlashCellShape.HalfChord);
        float distance = radius - (SlashCellShape.CentreInset * half);
        for (int i = 0; i < count; i++)
        {
            float angle = turn + (i * MathF.Tau / count);
            (float sin, float cos) = MathF.SinCos(angle);
            into[i] = Flat(
                centre + new Vector3(cos * distance, Lift, sin * distance), half, SlashCell, angle + (MathF.PI / 2f), 0u);
        }

        return count;
    }

    // 0.62..1, fixed by the index, so that a ring looks drawn by hand.
    internal static float Shade(int cut)
    {
        float step = cut * 0.618034f;
        return 0.62f + (0.38f * (step - MathF.Floor(step)));
    }

    internal static void AddCutRing(
        HeldQuads into, Vector3 centre, float radius, int count, float turn, float fill, Vector3 colour)
    {
        if (count <= 0 || count > MaxCuts)
        {
            return;
        }

        Span<FxInstance> cuts = stackalloc FxInstance[count];
        int written = CutRing(centre, radius, count, turn, fill, cuts);
        for (int i = 0; i < written; i++)
        {
            cuts[i].Color = Colour(colour * Shade(i), 0f);
            into.TryAdd(in cuts[i]);
        }
    }

    // One quad of the ring cell.
    internal static void AddRing(HeldQuads into, Vector3 centre, float radius, Vector3 colour, float cover)
    {
        if (IsPlace(centre) && IsLength(radius))
        {
            into.TryAdd(Flat(
                centre + new Vector3(0f, Lift, 0f), radius / SkillRing.OuterFraction, (float)FxFrame.Ring, 0f,
                Colour(colour, cover)));
        }
    }

    internal static void AddBeads(HeldQuads into, Vector3 centre, float radius, int count, float turn, Vector3 colour)
    {
        if (count <= 0 || count > MaxCuts || !IsPlace(centre) || !IsLength(radius) || !float.IsFinite(turn))
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            (float sin, float cos) = MathF.SinCos(turn + (i * MathF.Tau / count));
            into.TryAdd(Flat(
                centre + new Vector3(cos * radius, Lift, sin * radius), BeadHalf, (float)FxFrame.HaloCore, 0f,
                Colour(colour, 0f)));
        }
    }

    // One flat cut from tip to tip; flip turns its bow to the other side.
    internal static void AddCut(HeldQuads into, Vector3 from, Vector3 to, bool flip, Vector3 colour)
    {
        if (!IsPlace(from) || !IsPlace(to))
        {
            return;
        }

        float x = to.X - from.X, z = to.Z - from.Z;
        float length = MathF.Sqrt((x * x) + (z * z));
        if (IsLength(length))
        {
            into.TryAdd(Flat(
                ((from + to) * 0.5f) + new Vector3(0f, Lift, 0f), length / (2f * SlashCellShape.HalfChord), SlashCell,
                MathF.Atan2(z, x) + (flip ? MathF.PI : 0f), Colour(colour, 0f)));
        }
    }

    // A line of quads that face the camera, in pieces: a long one would be half hidden by the ground.
    internal static void AddLine(
        HeldQuads into, Vector3 from, Vector3 to, float half, float cell, Vector3 colour, in FxViewBasis basis)
    {
        if (!IsPlace(from) || !IsPlace(to) || !IsLength(half))
        {
            return;
        }

        float length = (to - from).Length;
        if (!IsLength(length))
        {
            return;
        }

        int pieces = (int)MathF.Ceiling(length / MaxPiece);
        Vector3 step = (to - from) / pieces;
        float x = Vector3.Dot(step, basis.Right) * 0.5f, y = Vector3.Dot(step, basis.Up) * 0.5f;
        float seen = MathF.Sqrt((x * x) + (y * y));
        FxInstance quad = new()
        {
            HalfSize = half,
            Color = Colour(colour, 0f),
            Rotation = seen > 1e-6f ? MathF.Atan2(y, x) : 0f,
            Frame = cell,
            DepthBias = LineBias,
            Stretch = MathF.Max(1f, seen * PieceOverlap / (half * PlateauFraction))
        };
        for (int i = 0; i < pieces; i++)
        {
            quad.Position = from + (step * (i + 0.5f));
            into.TryAdd(in quad);
        }
    }

    // A flat crack of the given length that begins at start and runs outwards along the angle. It is there at once.
    internal static FxParticle Crack(Vector3 start, float angle, float length, float life, int variant, float night)
    {
        SkillCell cell = SkillCells.Crack(variant, night);
        float half = length * 0.62f;
        (float sin, float cos) = MathF.SinCos(angle);
        return new FxParticle
        {
            Kind = FxParticleKind.Ring,
            Position = start + new Vector3(cos * half, Lift, sin * half),
            Age = life * 0.1f,
            Life = life,
            StartHalfSize = half,
            EndHalfSize = half,
            Rotation = angle + cell.Turn,
            Frame = cell.Frame,
            Color = new Vector4(cell.Colour, SkillCells.FlatCover(cell.Cover, night))
        };
    }

    internal static FxParticle Puff(Vector3 place, Vector3 velocity, float half, float life, float night, int variant)
    {
        SkillCell cell = SkillCells.Puff(variant, night);
        float small = MathF.Min(half, DustHalfMost);
        return new FxParticle
        {
            Kind = FxParticleKind.Ash,
            Position = place,
            Velocity = velocity,
            Life = life,
            StartHalfSize = small,
            EndHalfSize = MathF.Min(small * DustGrowth, DustHalfMost),
            Rotation = cell.Turn + (variant * 1.7f),
            AngularVelocity = (variant & 1) == 0 ? 0.9f : -0.9f,
            Frame = cell.Frame,
            Gravity = -0.5f,
            Drag = 2.4f,
            Color = new Vector4(cell.Colour, cell.Cover)
        };
    }

    // A lump of earth that is thrown and falls.
    internal static FxParticle Clod(Vector3 place, Vector3 velocity, float half, float life, float night, int variant)
    {
        SkillCell cell = SkillCells.Clod(variant, night);
        return new FxParticle
        {
            Kind = FxParticleKind.Ash,
            Position = place,
            Velocity = velocity,
            Life = life,
            StartHalfSize = half,
            EndHalfSize = half,
            Rotation = cell.Turn + (variant * 2.3f),
            AngularVelocity = (variant & 1) == 0 ? 3f : -3f,
            Frame = cell.Frame,
            Gravity = -7f,
            Drag = 0.9f,
            Color = new Vector4(cell.Colour, cell.Cover)
        };
    }

    internal static FxParticle Spark(Vector3 place, Vector3 velocity, float half, float life, Vector3 colour) => new()
    {
        Kind = FxParticleKind.Spark,
        Position = place,
        Velocity = velocity,
        Life = life,
        StartHalfSize = half,
        EndHalfSize = 0.03f,
        Frame = (float)FxFrame.Spark0,
        Gravity = -8f,
        Drag = 0.9f,
        Plain = true,
        Color = new Vector4(colour, 0f)
    };

    internal static FxParticle Ember(
        Vector3 place, Vector3 velocity, float half, float life, Vector3 colour, float phase) => new()
    {
        Kind = FxParticleKind.Ember,
        Position = place,
        Velocity = velocity,
        Life = life,
        StartHalfSize = half,
        EndHalfSize = 0.013f,
        Frame = (float)FxFrame.Ember0,
        Gravity = 0.2f,
        Drag = 0.9f,
        Phase = phase,
        Sway = 1f,
        Plain = true,
        Color = new Vector4(colour, 0f)
    };

    private static FxInstance Flat(Vector3 position, float half, float cell, float rotation, uint color) => new()
    {
        Position = position,
        HalfSize = half,
        Color = color,
        Rotation = rotation,
        Frame = cell,
        Stretch = FxInstance.GroundAligned
    };

    private static uint Colour(Vector3 colour, float cover) => FxInstance.PackColor(colour.X, colour.Y, colour.Z, cover);

    // Both are false for NaN.
    private static bool IsLength(float value) => value > 0f && value <= MaxLength;

    private static bool IsPlace(Vector3 place) =>
        MathF.Abs(place.X) <= MaxPlace && MathF.Abs(place.Y) <= MaxPlace && MathF.Abs(place.Z) <= MaxPlace;
}

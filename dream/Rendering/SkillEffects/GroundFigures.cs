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

// Figures on the ground that several looks share. Pure functions.
public static class GroundFigures
{
    internal const float StarCell = 28f, SlashCell = 29f;
    internal const float Lift = 0.04f;
    internal const float MaxPiece = 4.7f;

    // A ring of count flat cuts on a radius. Returns how many quads were written into the span.
    public static int CutRing(Vector3 centre, float radius, int count, float turn, float fill, Span<FxInstance> into) => 0;

    // 0.62..1, fixed by the index, so that a ring looks drawn by hand.
    internal static float Shade(int cut) => 0f;

    internal static void AddCutRing(HeldQuads into, Vector3 centre, float radius, int count, float turn, float fill, Vector3 colour)
    {
    }

    internal static void AddRing(HeldQuads into, Vector3 centre, float radius, Vector3 colour, float cover)
    {
    }

    internal static void AddBeads(HeldQuads into, Vector3 centre, float radius, int count, float turn, Vector3 colour)
    {
    }

    internal static void AddCut(HeldQuads into, Vector3 from, Vector3 to, bool flip, Vector3 colour)
    {
    }

    internal static void AddLine(
        HeldQuads into, Vector3 from, Vector3 to, float half, float cell, Vector3 colour, in FxViewBasis basis)
    {
    }

    internal static FxParticle Crack(Vector3 start, float angle, float length, float life, int variant, float night) => default;

    internal static FxParticle Puff(Vector3 place, Vector3 velocity, float half, float life, float night, int variant) => default;

    internal static FxParticle Clod(Vector3 place, Vector3 velocity, float half, float life, float night, int variant) => default;

    internal static FxParticle Spark(Vector3 place, Vector3 velocity, float half, float life, Vector3 colour) => default;

    internal static FxParticle Ember(Vector3 place, Vector3 velocity, float half, float life, Vector3 colour, float phase) => default;
}

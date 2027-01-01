using OpenTK.Mathematics;

namespace Dream.Rendering.SkillEffects;

// Colour and Cover already for the night they were asked for.
internal readonly record struct SkillCell(float Frame, float Turn, Vector3 Colour, float Cover);

// Share: 0 at the burst, 1 at full size.
internal readonly record struct FilmPiece(float Share, float Distance, float Angle, float Half);

// Cell, colour and cover of dust, crack, clod, shard and film: the one file that changes when their own cells come.
internal static class SkillCells
{
    public static SkillCell Puff(int variant, float night) => default;

    public static SkillCell Crack(int variant, float night) => default;

    public static SkillCell Clod(int variant, float night) => default;

    public static SkillCell Shard(int variant, float night) => default;

    public static SkillCell Film(int piece, float night) => default;

    public static ReadOnlySpan<FilmPiece> FilmPieces => [];

    // The cover to give a flat particle, since the pool adds 0.7 by day.
    public static float FlatCover(float cover, float night) => 0f;
}

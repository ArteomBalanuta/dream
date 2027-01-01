using Dream.Rendering.Effects;
using OpenTK.Mathematics;

namespace Dream.Rendering.SkillEffects;

// Colour and Cover already for the night they were asked for.
internal readonly record struct SkillCell(float Frame, float Turn, Vector3 Colour, float Cover);

// Share: 0 at the burst, 1 at full size.
internal readonly record struct FilmPiece(float Share, float Distance, float Angle, float Half);

// Cell, colour and cover of dust, crack, clod, shard and film: the one file that changes when their own cells come.
// Until then each family uses cells the atlas has.
internal static class SkillCells
{
    private static readonly FilmPiece[] Film1 = [new(1f, 0f, 0f, 5f)];

    public static SkillCell Puff(int variant, float night) =>
        new(Ash(variant), 0f, SkillColours.Earth(night), SkillColours.EarthCover(night));

    public static SkillCell Crack(int variant, float night) => new(Ash(variant), 0f, new Vector3(0.25f, 0.22f, 0.20f), 0.60f);

    public static SkillCell Clod(int variant, float night) =>
        new(Ash(variant), 0f, new Vector3(0.90f, 0.79f, 0.66f) * (1f - (0.44f * night)), 0.95f);

    // The bolt lies along +X and a shard stands along the height of its cell.
    public static SkillCell Shard(int variant, float night) =>
        new((float)FxFrame.Bolt0 + (variant & 1), MathF.PI / 2f, SkillColours.Frost * (0.92f - (0.18f * night)), 0.62f);

    public static SkillCell Film(int piece, float night) => new((float)FxFrame.Halo, 0f, SkillColours.Frost * 0.12f, 0f);

    public static ReadOnlySpan<FilmPiece> FilmPieces => Film1;

    // The cover to give a flat particle, since the pool adds 0.7 by day.
    public static float FlatCover(float cover, float night) => cover - (0.7f * (1f - night));

    private static float Ash(int variant) => (float)FxFrame.Ash0 + (variant & 3);
}

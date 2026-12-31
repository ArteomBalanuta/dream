using Dream.Rendering.Ground;
using Dream.Rendering.Models;
using Dream.Simulation.World.Geometry;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Places;

public sealed class R056_ScatterFitsItsSizeTests
{
    private const string Id = "R056";

    [WorldLookFact(Id)]
    public void EachKindHasAHeightThatFitsThePlayer()
    {
        // The player as drawn, and the hip from its rig: the legs hang from a node 1.295 of 2.68 model units up. The
        // model has no knee, so the knee is half way down the leg.
        float player = Height(PlayerModelAssetDefinition.ModelPath) * PlayerModelAssetDefinition.VisualScale;
        float hip = player * 1.295f / 2.68f;
        float knee = hip / 2f;
        Assert.True(TooTall(GroundAssetClass.Flower, "a", 0.2f, player, knee, hip) == null, $"{Id}: the measure refuses a low flower");
        Assert.True(TooTall(GroundAssetClass.Flower, "a", hip, player, knee, hip) != null, $"{Id}: the measure accepts a flower as high as the hip");
        Assert.True(TooTall(GroundAssetClass.Pebbles, "a", player, player, knee, hip) != null, $"{Id}: the measure accepts a pebble as high as the player");

        ScatterMap.Data data = ScatterMap.Get(Id);
        Assert.True(data.Assets.Count > 0, $"{Id}: no scatter ships");
        List<string> wanting =
        [
            .. data.Assets.Where(a => !GroundAssetSet.IsDecalClass(a.Class))
                .Select(a => TooTall(a.Class, a.Id, Height(a.ModelPath) * a.ScaleMax, player, knee, hip)).OfType<string>()
        ];
        Assert.True(wanting.Count == 0, FormattableString.Invariant(
            $"{Id}: looked for scatter that fits a player {player:0.00} m tall (knee {knee:0.00} m, hip {hip:0.00} m), each at its largest; measured {wanting.Count} kinds that do not: {string.Join("; ", wanting)}"));
    }

    [WorldLookFact(Id)]
    public void SmallPlacesHoldFewerAndSmallerPieces()
    {
        Assert.True(Fewer(new Held(100, 20, 0.2f), new Held(100, 40, 0.4f)), $"{Id}: the measure refuses small places with half as much of half the size");
        Assert.False(Fewer(new Held(100, 40, 0.4f), new Held(100, 40, 0.4f)), $"{Id}: the measure accepts small places filled like wide ones");

        ScatterMap.Data data = ScatterMap.Get(Id);
        Map ground = data.Ground;
        ILookup<(int, int), GroundPlacement> at = data.Placed
            .Where(p => !GroundAssetSet.IsDecalClass(data.Assets[p.Asset].Class))
            .ToLookup(p => ((int)p.Position.X, (int)p.Position.Z));
        // What a prop stands on is neither room nor a place for scatter.
        HashSet<(int, int)> built =
        [
            .. ground.Cells(0).Where(c => ground.At(c.X, c.Z) is { } column
                && data.Props.Any(p => ScatterMap.Under(p, new Vector3(c.X + 0.5f, column.TopY + 1f, c.Z + 0.5f))))
        ];
        List<(int, int)> small = [], wide = [];
        foreach ((int x, int z) in ground.Cells(4))
        {
            if (ground.At(x, z) is not { Blocked: false } cell || cell.Material == GeometryMaterialId.GrassPath || built.Contains((x, z)))
            {
                continue;
            }

            // Room: the share of the 7 x 7 cells around that are free ground on the same level.
            int room = 0;
            for (int dx = -3; dx <= 3; dx++)
            {
                for (int dz = -3; dz <= 3; dz++)
                {
                    room += ground.At(x + dx, z + dz) is { Blocked: false } c && c.TopY == cell.TopY && c.Material != GeometryMaterialId.GrassPath && !built.Contains((x + dx, z + dz)) ? 1 : 0;
                }
            }

            // The author's own reading of "small": at most half of that square is open; "wide": nearly all of it.
            if (room <= 24)
            {
                small.Add((x, z));
            }
            else if (room >= 45)
            {
                wide.Add((x, z));
            }
        }

        Held Count(List<(int, int)> cells)
        {
            List<GroundPlacement> pieces = [.. cells.SelectMany(c => at[c])];
            return new Held(cells.Count, pieces.Count,
                pieces.Count == 0 ? 0f : pieces.Average(p => data.Assets[p.Asset].Height * p.Scale));
        }

        Held inSmall = Count(small);
        Held inWide = Count(wide);
        Assert.True(inSmall.Cells >= 20 && inWide.Pieces >= 20,
            $"{Id}: looked for small and wide places with scatter; measured {inSmall.Cells} cells of small places and {inWide.Pieces} pieces in wide ones");
        Assert.True(Fewer(inSmall, inWide), FormattableString.Invariant(
            $"{Id}: looked for small places holding fewer and smaller pieces than wide ones; measured {inSmall.PerCell:0.000} pieces per cell of mean height {inSmall.MeanHeight:0.000} m in small places against {inWide.PerCell:0.000} of {inWide.MeanHeight:0.000} m in wide ones"));
    }

    private sealed record Held(int Cells, int Pieces, float MeanHeight)
    {
        public float PerCell => Cells == 0 ? 0f : (float)Pieces / Cells;
    }

    // "Fewer and smaller" (D-16): at least a tenth less of each, the author's own lenient reading.
    private static bool Fewer(Held small, Held wide) =>
        small.PerCell <= 0.9f * wide.PerCell && small.MeanHeight <= 0.9f * wide.MeanHeight;

    // The requirements give two bars: a flower below the knee, a loose stone below the hip. The others are the
    // author's own lenient reading. Pebbles and scree are loose stones; a slab or a boulder is a rock
    // that stands.
    private static string? TooTall(GroundAssetClass kind, string id, float height, float player, float knee, float hip)
    {
        float most = kind switch
        {
            GroundAssetClass.Flower => knee,
            GroundAssetClass.Pebbles => hip,
            GroundAssetClass.Rock => id.Contains("scree", StringComparison.Ordinal) ? hip : player,
            GroundAssetClass.Grass or GroundAssetClass.Mushroom or GroundAssetClass.Root or GroundAssetClass.Twigs
                or GroundAssetClass.Leaves or GroundAssetClass.Bones or GroundAssetClass.Item => hip,
            GroundAssetClass.Bush or GroundAssetClass.Stump or GroundAssetClass.Log => player,
            GroundAssetClass.Sapling => 2f * player,
            _ => 5f * player,
        };
        float least = kind == GroundAssetClass.Tree ? player : 0f;
        return height <= most && height >= least
            ? null
            : FormattableString.Invariant($"{id} is {height:0.00} m, wanted {least:0.00} to {most:0.00} m");
    }

    // From the ground up: the models stand on their origin.
    private static float Height(string path)
    {
        List<ModelFile.Triangle> model = ModelFile.Load(path);
        float top = model.Max(t => MathF.Max(t.A.Y, MathF.Max(t.B.Y, t.C.Y)));
        float bottom = model.Min(t => MathF.Min(t.A.Y, MathF.Min(t.B.Y, t.C.Y)));
        return top - MathF.Min(bottom, 0f);
    }
}

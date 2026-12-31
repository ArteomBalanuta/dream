using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Ground;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R046_TheGroundHasLargeShapesAndPathsTests
{
    private const float BlockMetres = 4f;

    // Own bar, lenient: blocks of 4 m of one tile repeated differ by under 1 %; a shape an eye can follow by more.
    private const double SpreadBar = 0.04;

    // The spread of the mean brightness of 4 m blocks, as a share of the mean: what varies at a scale of several metres.
    private static (double Spread, int Blocks) Spread(IEnumerable<Sample> samples)
    {
        double[] blocks = [.. samples
            .GroupBy(s => ((int)(s.X / BlockMetres), (int)(s.Z / BlockMetres)))
            .Where(g => g.Count() >= 40)
            .Select(g => g.Average(s => (double)Shot.Luma(s.Colour)))];
        if (blocks.Length == 0)
        {
            return (0, 0);
        }

        double mean = blocks.Average();
        return (Math.Sqrt(blocks.Average(b => (b - mean) * (b - mean))) / mean, blocks.Length);
    }

    // Whether worn points lead from the door to the road, by a way at most twice as long as the straight one.
    private static bool Joined(Way way)
    {
        int width = way.Worn.GetLength(0), depth = way.Worn.GetLength(1);
        int most = 2 * (Math.Abs(way.Door.X - way.Road.X) + Math.Abs(way.Door.Z - way.Road.Z));
        var seen = new HashSet<(int, int)> { way.Door };
        var queue = new Queue<((int X, int Z) At, int Length)>();
        queue.Enqueue((way.Door, 0));
        while (queue.TryDequeue(out var next))
        {
            if (next.At == way.Road)
            {
                return next.Length <= most;
            }

            foreach ((int x, int z) in new[] { (next.At.X + 1, next.At.Z), (next.At.X - 1, next.At.Z), (next.At.X, next.At.Z + 1), (next.At.X, next.At.Z - 1) })
            {
                if (x >= 0 && z >= 0 && x < width && z < depth && way.Worn[x, z] && seen.Add((x, z)))
                {
                    queue.Enqueue(((x, z), next.Length + 1));
                }
            }
        }

        return false;
    }

    [WorldLookFact("R046")]
    public void The_Measures_Refuse_A_Repeated_Tile_And_A_Broken_Trail()
    {
        Random random = new(1);
        List<Sample> flat = [], shaped = [];
        for (float x = 0f; x < 32f; x += 0.25f)
        {
            for (float z = 0f; z < 32f; z += 0.25f)
            {
                float grain = 0.2f + (0.05f * (float)random.NextDouble());
                flat.Add(new Sample(x, z, new(grain)));
                shaped.Add(new Sample(x, z, new(grain * (1f + (0.15f * MathF.Sin(x / 2.5f) * MathF.Sin(z / 3f))))));
            }
        }

        Assert.True(Spread(flat).Spread < SpreadBar, $"R046: looked for a repeated tile to be refused, measured {Spread(flat).Spread:0.000}");
        Assert.True(Spread(shaped).Spread >= SpreadBar, $"R046: looked for large shapes to be taken, measured {Spread(shaped).Spread:0.000}");

        bool[,] trail = new bool[9, 3];
        for (int x = 0; x < 9; x++)
        {
            trail[x, 1] = true;
        }

        Way way = new("made up", trail, (0, 1), (8, 1));
        Assert.True(Joined(way), "R046: looked for a made-up trail to join, it does not");
        trail[4, 1] = false;
        Assert.False(Joined(way), "R046: looked for a broken trail to be refused, it joins");
    }

    [WorldLookFact("R046")]
    public void The_Ground_Varies_At_A_Scale_Of_Several_Metres()
    {
        (double spread, int blocks) = Spread(GroundPictures.Views.Grass);
        Assert.True(blocks >= 16, $"R046: looked for 16 blocks of 4 m of grass or more, found {blocks}");
        Assert.True(spread >= SpreadBar,
            $"R046: looked for grass that varies over several metres (spread of 4 m blocks >= {SpreadBar:0.00}), measured {spread:0.000} over {blocks} blocks");
    }

    [WorldLookFact("R046")]
    public void Trails_Join_The_Doors_And_The_Road()
    {
        IReadOnlyList<Way> ways = GroundPictures.Views.Ways;
        Assert.True(ways.Count > 0, "R046: looked for houses whose door is off the road, found none");
        string[] apart = [.. ways.Where(w => !Joined(w)).Select(w => w.Name)];
        Assert.True(apart.Length == 0,
            $"R046: looked for a trail from each door to the road, measured none for {apart.Length} of {ways.Count} houses: {string.Join("; ", apart)}");
    }
}

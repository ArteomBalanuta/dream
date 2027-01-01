using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Saves;
using Dream.Multiplayer.Protocol;
using Dream.Tests.Server.Persistence.Migrations;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R109: worlds saved today load and play on.
public sealed class R109_SavedWorldsLoadTests
{
    // What the saved file of BaseSave holds for its world: the generated map, the placed block, the dropped potions
    // and the living enemies.
    private static readonly string[] Expected =
    [
        "size 56 8 56", "block at 44 1 46", "ground potion.mana 45.2 1.0 44.5", "ground potion.mana 44.0 1.0 45.0",
        "world default 56 8 56 generated natural 1 1439629471032513052", "cube 44 1 46 Grass 100 100",
        "enemies Wolf 18", "enemies Dire Wolf 3"
    ];

    // The world's clock when it was saved.
    private const long SavedWorldTicks = 204;

    [NewSkillsAcceptanceFact("R109")]
    public void AWorldWrittenByTheBaseLoadsWithTheSameDataAndPlaysOn()
    {
        using MigrationTestDatabase database = BaseSave.Restore();

        // Twice: as the base wrote it, and as this build saved it again.
        for (int start = 1; start <= 2; start++)
        {
            Arena.Run("R109", arena =>
            {
                long clock = arena.World.WorldClock.WorldTicks;
                Assert.True(clock >= SavedWorldTicks, $"R109: start {start} has the world at tick {clock}, not at {SavedWorldTicks} or later");
                // Before anyone joins and a tick runs: what the server restored.
                string[] enemies = [.. arena.World.Enemies.ActiveActors.GroupBy(e => e.DisplayName)
                    .Select(kind => $"enemies {kind.Key} {kind.Count()}")];
                Fighter hero = arena.Join(BaseSave.Name);
                ulong before = arena.Tick;
                arena.Step(5);
                Assert.True(arena.Tick == before + 5, $"R109: start {start} of the saved world does not run");

                List<string> loaded = [$"size {arena.World.Map.Width} {arena.World.Map.Height} {arena.World.Map.Depth}", .. enemies];
                if (arena.World.Map.TryGetCubeAtCell(44, 1, 46) != null)
                {
                    loaded.Add("block at 44 1 46");
                }

                loaded.AddRange(hero.Received<ServerGroundItems>().SelectMany(m => m.Upserts).DistinctBy(item => item.ItemInstanceId)
                    .Select(item => $"ground {item.ItemKind} {Facts.Number(item.Position.X)} {Facts.Number(item.Position.Y)} {Facts.Number(item.Position.Z)}"));
                arena.Save();
                loaded.AddRange(Facts.Rows(database, "world",
                    "SELECT name, width, height, depth, map_source, generator_key, generator_version, seed FROM worlds;"));
                loaded.AddRange(Facts.Rows(database, "cube",
                    "SELECT cell_x, cell_y, cell_z, material_id, current_health, max_health FROM placed_cube_instances;"));

                string missing = Facts.Missing(Expected, loaded);
                Assert.True(missing == "", $"R109: start {start} lost: {missing}; it has {string.Join(", ", loaded)}");
            }, database);
            SqlitePools.Release(database.Schema);
        }
    }

    [NewSkillsAcceptanceFact("R109")]
    public void AWorldWithoutItsBlockOrWithAnotherSeedIsRefused()
    {
        string[] bare = [.. Expected.Where(line => line != "block at 44 1 46")];
        string[] reseeded = [.. Expected.Select(line => line.Replace("1439629471032513052", "1", StringComparison.Ordinal))];

        Assert.True(Facts.Missing(Expected, bare) != "", "R109: a world without its block passed");
        Assert.True(Facts.Missing(Expected, reseeded) != "", "R109: a world with another seed passed");
    }
}

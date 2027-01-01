using Dream.Client.Skills;
using Dream.Multiplayer.Protocol;
using Dream.Rendering.SkillContracts;
using Dream.Simulation.Combat;
using Dream.Simulation.Content;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Skills;

// A full book, read and brought up to date as a frame does.
public class CastBookAllocationTests
{
    private const int Own = 7;

    private static (SceneEventHub Hub, CastBook Book) Full()
    {
        SceneEventHub hub = new();
        CastBook book = new();
        book.Subscribe(hub);
        book.StartLocal("skill.dash-strike", Own, 500, Vector3.Zero, Vector3.UnitX, null);
        for (int i = 1; i < RunningCast.MaxCasts; i++)
        {
            hub.Publish(new CastStartReceived(
                new CastEventDelta(100 + i, SkillKind.LeapStrike, Vector3.Zero, Vector3.UnitX, 7f, "skill.leap-slam", 1000),
                1000,
                false));
        }

        for (int i = 0; i < CastBook.MaxStrengthenings; i++)
        {
            hub.Publish(new StrengthenReceived(new StrengthenDelta(100 + i, 1000, 1640, 25)));
        }

        book.Advance(new CastClocks(500, 1000, 1000, Own));
        Assert.Equal(RunningCast.MaxCasts, book.Count);
        return (hub, book);
    }

    [Fact]
    public void A_Frame_Of_A_Full_Book_Allocates_Nothing()
    {
        (_, CastBook book) = Full();
        double tick = 1000d;
        float ages = 0f;

        AllocationAssert.AtMost(0, () =>
        {
            book.LeaveCombat(400);
            book.Advance(new CastClocks(500, tick += 0.001, tick, Own));
            for (int i = 0; i < book.Count; i++)
            {
                ages += book[i].AgeSeconds;
            }

            for (int i = 0; i < book.StrengtheningCount; i++)
            {
                ages += book.StrengtheningAt(i).AgeSeconds;
            }

            book.TryGetNewest(100, out _);
            book.TryGetStrengthening(100, out _);
        });

        Assert.Equal(RunningCast.MaxCasts, book.Count);
        Assert.True(ages > 0f);
    }

    [Fact]
    public void The_Actors_Of_A_Snapshot_Add_Nothing_To_The_Hub()
    {
        (SceneEventHub hub, CastBook book) = Full();
        ActorSnapshot[] actors =
        [
            .. Enumerable.Range(100, RunningCast.MaxCasts).Select(id =>
                new ActorSnapshot(id, CreatureKind.Player, "s", Vector3.Zero, Vector3.UnitX, 100, 100, true))
        ];
        CastActorsSeen seen = new(1001, actors, Complete: true);
        SceneEventHub bare = new();
        bare.Subscribe<CastActorsSeen>(static _ => { });
        long hubBytes = AllocationAssert.MeasureBytesPerIteration(() => bare.Publish(seen));

        AllocationAssert.AtMost(hubBytes, () => hub.Publish(seen));

        Assert.Equal(RunningCast.MaxCasts, book.Count);
    }
}

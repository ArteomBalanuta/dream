using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Inventory;
using Dream.Simulation.Runtime;
using Dream.Tests.Support;

namespace Dream.Tests.Simulation.Runtime;

// Kill drops and /dev drops share one snap (WorldSessionRuntime.SnapDrop): onto standable ground within
// DropSnapMaxRise of the reference height, else the same ring point stepped in toward the reference, else the reference itself. And a drop's claim
// follows its character across a leave: a reused actor id must never make it look like the next joiner's own.
public sealed class GroundDropSnapTests
{
    private const float X = 20.5f;
    private const float Z = 20.5f;

    // Never inside a solid cell, never outside the map, and a place a body stands: the cell below is solid and
    // the two cells of the body are empty.
    private static void AssertStandableInsideMap(WorldSessionRuntime runtime, Vector3 p)
    {
        Assert.InRange(p.X, 0.5f, runtime.Map.Width - 0.5f);
        Assert.InRange(p.Z, 0.5f, runtime.Map.Depth - 0.5f);
        int x = (int)MathF.Floor(p.X);
        int y = (int)MathF.Round(p.Y);
        int z = (int)MathF.Floor(p.Z);
        Assert.NotEqual(true, runtime.Map.TryGetCubeAtCell(x, y, z)?.IsSolid);
        Assert.NotEqual(true, runtime.Map.TryGetCubeAtCell(x, y + 1, z)?.IsSolid);
        Assert.Equal(true, runtime.Map.TryGetCubeAtCell(x, y - 1, z)?.IsSolid);
    }

    private static void AddColumn(WorldSessionRuntime runtime, int x, int z, float floor, int height)
    {
        for (int i = 0; i < height; i++)
        {
            Assert.NotNull(runtime.Map.TryAddCube(new Vector3(x, floor + i, z), withPhysics: false));
        }
    }

    private static float FloorOf(WorldSessionRuntime runtime) => runtime.SnapDrop(new Vector3(X, 1.5f, Z), X, Z).Y;

    [Fact]
    public void ARingPointInsideATwoBlockPillar_StepsInToAnOpenFloorPoint_NeverIntoTheCube()
    {
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        float floor = FloorOf(runtime);
        AddColumn(runtime, 20, 20, floor, 2);
        Vector3 death = new(19.6f, floor, 20.5f);

        // The full ring point (20.3) and the 0.7 step (20.09) are in the pillar; the 0.4 step (19.88) is open floor.
        Vector3 snapped = runtime.SnapDrop(death, 20.3f, 20.5f);

        Assert.Equal(floor, snapped.Y);
        Assert.Equal(19.6f + (0.7f * 0.4f), snapped.X, 3);
        Assert.Equal(20.5f, snapped.Z);
        AssertStandableInsideMap(runtime, snapped);
    }

    [Fact]
    public void ARingPointOverACliffDeeperThanTheRise_NeverLandsInTheAir()
    {
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        float floor = FloorOf(runtime);
        for (int x = 10; x <= 19; x++)
        {
            AddColumn(runtime, x, 20, floor, 3);
        }

        // On the top of a 3 m wall; the ring point is off its end, 3 m above the floor.
        Vector3 death = new(19.5f, floor + 3f, 20.5f);
        Vector3 snapped = runtime.SnapDrop(death, 20.2f, 20.5f);

        Assert.Equal(floor + 3f, snapped.Y);
        Assert.True(snapped.X < 20f);
        AssertStandableInsideMap(runtime, snapped);
    }

    [Fact]
    public void ADeathNextToTheMapEdge_NeverGivesAPointOutsideTheMap()
    {
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        float floor = FloorOf(runtime);
        Vector3 death = new(0.9f, floor, 20.5f);

        // The ring point is at x = 0.2, outside the 0.5 m margin.
        Vector3 snapped = runtime.SnapDrop(death, 0.2f, 20.5f);

        AssertStandableInsideMap(runtime, snapped);
        Assert.NotEqual(0.2f, snapped.X);
    }

    [Fact]
    public void ADeathBoxedInSoEveryRingCandidateFails_GivesExactlyTheDeathPosition()
    {
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        float floor = FloorOf(runtime);
        AddColumn(runtime, 20, 20, floor, 3);
        Vector3 death = new(20.5f, floor + 3f, 20.5f);

        // Every candidate (22.0, 21.55, 21.1) is off the one-cell column, 3 m above the floor.
        Vector3 snapped = runtime.SnapDrop(death, 22f, 20.5f);

        Assert.Equal(death, snapped);
        AssertStandableInsideMap(runtime, snapped);
    }

    [Fact]
    public void TwoSeatsSharingOneKey_KeepTheClaimsWithTheSeatThatStaysAndNeverTheSentinel()
    {
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        PlayerSessionId a = new("share-a");
        PlayerSessionId b = new("share-b");
        Dream.Simulation.Characters.CharacterKey key = new("Shared");
        ConnectedPlayer first = runtime.AttachRemoteSession(a, "Shared", key);
        Assert.True(runtime.InventoryService.Ensure(key.Value));
        Assert.True(runtime.InventoryService.TryDropFixed("tool.torch", new Vector3(10f, 1f, 10f), key.Value, first.ActorId, 100));

        // A leaves, B joins with the same key (the despawned seat passes the duplicate check), A reconnects.
        runtime.DetachRemoteSession(a);
        ConnectedPlayer second = runtime.AttachRemoteSession(b, "Shared", key);
        ConnectedPlayer back = runtime.AttachRemoteSession(a, "Shared", key);

        // A's return does not take the claims from B, who holds the key.
        Assert.Equal(second.ActorId, GroundPickupKit.Ground(runtime).Single().ClaimantActorId);

        // B leaves while A still holds the key: the claims go to A, not to the sentinel.
        runtime.DetachRemoteSession(b);
        Assert.Equal(back.ActorId, GroundPickupKit.Ground(runtime).Single().ClaimantActorId);
    }

    [Fact]
    public void ARingPointOnAOneBlockStep_SnapsOntoTheStep()
    {
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        float floor = runtime.SnapDrop(new Vector3(X, 1.5f, Z), X, Z).Y;
        Assert.NotNull(runtime.Map.TryAddCube(new Vector3(20f, floor, 20f), withPhysics: false));

        Vector3 snapped = runtime.SnapDrop(new Vector3(X, floor, Z), X, Z);

        Assert.Equal(floor + 1f, snapped.Y);
        Assert.Equal(X, snapped.X);
        Assert.Equal(Z, snapped.Z);
    }

    [Fact]
    public void AClaimFollowsItsCharacter_NotTheActorId_AcrossALeaveAndAReusedActorId()
    {
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        PlayerSessionId a = new("snap-a");
        PlayerSessionId b = new("snap-b");
        ConnectedPlayer first = runtime.AttachRemoteSession(a, "Anna");
        Assert.True(runtime.InventoryService.Ensure(first.CharacterKey.Value));
        int oldActor = first.ActorId;
        Assert.True(runtime.InventoryService.TryDropFixed("tool.torch", new Vector3(10f, 1f, 10f), first.CharacterKey.Value, oldActor, 100));
        Assert.Equal(oldActor, GroundPickupKit.Ground(runtime).Single().ClaimantActorId);

        runtime.DetachRemoteSession(a);
        ConnectedPlayer other = runtime.AttachRemoteSession(b, "Ben");
        Assert.Equal(oldActor, other.ActorId);

        // B holds A's old actor id, and the drop is not B's: it reads as claimed by someone else.
        GroundItemSnapshot seenByB = GroundPickupKit.Ground(runtime).Single();
        Assert.NotEqual(0, seenByB.ClaimantActorId);
        Assert.NotEqual(other.ActorId, seenByB.ClaimantActorId);

        // A returns, on whatever actor id: the claim is theirs again.
        ConnectedPlayer back = runtime.AttachRemoteSession(a, "Anna");
        Assert.NotEqual(other.ActorId, back.ActorId);
        Assert.Equal(back.ActorId, GroundPickupKit.Ground(runtime).Single().ClaimantActorId);
    }
}

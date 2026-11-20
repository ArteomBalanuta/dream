using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Inventory;
using Dream.Simulation.Runtime;
using Dream.Tests.Support;

namespace Dream.Tests.Simulation.Runtime;

// Kill drops and /dev drops share one snap (WorldSessionRuntime.SnapDrop): onto standable ground within
// DropSnapMaxRise of the reference height, else the ring point itself at the reference height. And a drop's claim
// follows its character across a leave: a reused actor id must never make it look like the next joiner's own.
public sealed class GroundDropSnapTests
{
    private const float X = 20.5f;
    private const float Z = 20.5f;

    [Fact]
    public void ARingPointOnATwoBlockPillar_FallsBackToTheRingPointAtTheReferenceHeight()
    {
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        float floor = runtime.SnapDrop(X, Z, 1.5f).Y;
        Assert.NotNull(runtime.Map.TryAddCube(new Vector3(20f, floor, 20f), withPhysics: false));
        Assert.NotNull(runtime.Map.TryAddCube(new Vector3(20f, floor + 1f, 20f), withPhysics: false));

        Vector3 snapped = runtime.SnapDrop(X, Z, floor);

        // Not the pillar top (2 m up), and not the death position: the ring point's own x/z at the reference height.
        Assert.Equal(new Vector3(X, floor, Z), snapped);
    }

    [Fact]
    public void ARingPointOnAOneBlockStep_SnapsOntoTheStep()
    {
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        float floor = runtime.SnapDrop(X, Z, 1.5f).Y;
        Assert.NotNull(runtime.Map.TryAddCube(new Vector3(20f, floor, 20f), withPhysics: false));

        Vector3 snapped = runtime.SnapDrop(X, Z, floor);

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

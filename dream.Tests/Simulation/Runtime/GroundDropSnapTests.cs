using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Inventory;
using Dream.Simulation.Runtime;
using Dream.Tests.Support;

namespace Dream.Tests.Simulation.Runtime;

// Kill drops and /dev drops share one snap (WorldSessionRuntime.SnapDrop): onto standable ground within
// DropSnapMaxRise of the reference height, else the same ring point stepped in toward the reference (the last step
// is the reference x/z), else straight down onto the first solid cell under the reference. And a drop's claim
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

    // The standing height of a column (the top of its highest solid cell), or -1 with nothing in it.
    private static int TopOf(WorldSessionRuntime runtime, int x, int z)
    {
        for (int y = runtime.Map.Height - 1; y >= 0; y--)
        {
            if (runtime.Map.TryGetCubeAtCell(x, y, z)?.IsSolid == true)
            {
                return y + 1;
            }
        }

        return -1;
    }

    // The first cell (x0, z0) whose columns x0-3..x0+3 by z0-3..z0+3 are all one flat height: the startup map has hills,
    // and these tests need open floor round their cubes. Scans from the middle of the map outward in x.
    private static (int X, int Z, int Floor) FlatPatch(WorldSessionRuntime runtime, int xMin, int xMax)
    {
        for (int cx = xMin; cx <= xMax; cx++)
        {
            for (int cz = 4; cz < runtime.Map.Depth - 4; cz++)
            {
                int top = TopOf(runtime, cx, cz);
                bool flat = top > 0;
                for (int dx = -3; dx <= 3 && flat; dx++)
                {
                    for (int dz = -3; dz <= 3 && flat; dz++)
                    {
                        int x = cx + dx;
                        flat = x >= 0 && x < runtime.Map.Width && TopOf(runtime, x, cz + dz) == top;
                    }
                }

                if (flat)
                {
                    return (cx, cz, top);
                }
            }
        }

        throw new InvalidOperationException("no flat patch on the startup map");
    }

    [Fact]
    public void ARingPointInsideATwoBlockPillar_StepsInToAnOpenFloorPoint_NeverIntoTheCube()
    {
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        (int cx, int cz, int floor) = FlatPatch(runtime, 4, runtime.Map.Width - 5);
        AddColumn(runtime, cx, cz, floor, 2);
        float z = cz + 0.5f;
        Vector3 death = new(cx - 1.6f, floor, z);

        // The full ring point (cx + 0.3) is in the pillar, the 0.7 step (cx - 0.27) leaves no room for the body beside it, and
        // the 0.4 step (cx - 0.84) is open floor.
        Vector3 snapped = runtime.SnapDrop(death, cx + 0.3f, z);

        Assert.Equal(floor, snapped.Y);
        Assert.Equal(cx - 1.6f + (1.9f * 0.4f), snapped.X, 3);
        Assert.Equal(z, snapped.Z);
        AssertStandableInsideMap(runtime, snapped);
    }

    [Fact]
    public void ARingPointOverACliffDeeperThanTheRise_NeverLandsInTheAir()
    {
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        (int cx, int cz, int floor) = FlatPatch(runtime, 4, runtime.Map.Width - 5);
        for (int x = cx - 3; x <= cx; x++)
        {
            AddColumn(runtime, x, cz, floor, 3);
        }

        // On the top of a 3 m wall; the ring point is off its end, 3 m above the floor.
        Vector3 death = new(cx + 0.5f, floor + 3f, cz + 0.5f);
        Vector3 snapped = runtime.SnapDrop(death, cx + 1.2f, cz + 0.5f);

        Assert.Equal(floor + 3f, snapped.Y);
        Assert.True(snapped.X < cx + 1f);
        AssertStandableInsideMap(runtime, snapped);
    }

    [Fact]
    public void ADeathNextToTheMapEdge_NeverGivesAPointOutsideTheMap()
    {
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        // A flat strip along the x = 0 border.
        int z = -1;
        int floor = -1;
        for (int cz = 1; cz < runtime.Map.Depth - 1 && z < 0; cz++)
        {
            floor = TopOf(runtime, 0, cz);
            if (floor > 0 && TopOf(runtime, 1, cz) == floor && TopOf(runtime, 2, cz) == floor)
            {
                z = cz;
            }
        }

        Assert.True(z > 0, "no flat strip at the map edge");
        Vector3 death = new(0.9f, floor, z + 0.5f);

        // The ring point is at x = 0.2, outside the 0.5 m margin.
        Vector3 snapped = runtime.SnapDrop(death, 0.2f, z + 0.5f);

        AssertStandableInsideMap(runtime, snapped);
        Assert.NotEqual(0.2f, snapped.X);
    }

    [Fact]
    public void ADeathBoxedInSoEveryRingCandidateFails_GivesExactlyTheDeathPosition()
    {
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        (int cx, int cz, int floor) = FlatPatch(runtime, 4, runtime.Map.Width - 5);
        AddColumn(runtime, cx, cz, floor, 3);
        Vector3 death = new(cx + 0.5f, floor + 3f, cz + 0.5f);

        // Every candidate (cx + 2, cx + 1.55, cx + 1.1) is off the one-cell column, 3 m above the floor.
        Vector3 snapped = runtime.SnapDrop(death, cx + 2f, cz + 0.5f);

        Assert.Equal(death, snapped);
        AssertStandableInsideMap(runtime, snapped);
    }

    [Fact]
    public void AReferenceHighInTheAir_LandsOnTheFloorUnderIt_NeverFloating()
    {
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        (int cx, int cz, int floor) = FlatPatch(runtime, 4, runtime.Map.Width - 5);
        // A /dev drop from a flyer or a kill over a fresh crater: 5 m above flat floor, beyond every bounded step.
        Vector3 reference = new(cx + 0.5f, floor + 5f, cz + 0.5f);

        Vector3 snapped = runtime.SnapDrop(reference, cx + 1.2f, cz + 0.5f);

        Assert.Equal(new Vector3(reference.X, floor, reference.Z), snapped);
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

    // A real bag drop: a band granted into the bag, the player's body centre put at centre, the drop intent. Then the
    // dropper picks it up again from where they stand.
    private static void AssertBagDropLands(WorldSessionRuntime runtime, Vector3 centre, Vector3 expected)
    {
        PlayerSessionId session = new("bag-drop");
        ConnectedPlayer player = runtime.AttachRemoteSession(session, "Anna");
        Assert.True(runtime.InventoryService.Ensure(player.CharacterKey.Value));
        Assert.Equal(
            InventoryEquipOutcome.Equipped,
            runtime.InventoryService.TryGrantRolled(player.CharacterKey.Value, "gear.iron-band", ItemRarity.Common, new ItemRollSeed(7, 7, 7, 7, 0)));
        InventorySlotSnapshot band = runtime.TryCaptureInventorySnapshot(session)!.Value.Slots.First(slot => slot.Item?.ItemKind == "gear.iron-band");
        long id = band.Item!.Value.ItemInstanceId;
        Assert.True(runtime.TryGetSessionPlayerTarget(session, out IAuthoritativePlayerTarget? target));
        target!.SetWorldPosition(centre);

        // A refused drop (the wrong item id) changes nothing.
        Assert.False(runtime.ProcessAuthoritativeAction(new PlayerActionMessage(session, 1, new InventoryDropIntent(band.SlotIndex, id + 1))).Accepted);
        Assert.Equal(0, runtime.GroundItemCount);

        Assert.True(runtime.ProcessAuthoritativeAction(new PlayerActionMessage(session, 2, new InventoryDropIntent(band.SlotIndex, id))).Accepted);
        GroundItemSnapshot item = GroundPickupKit.Ground(runtime).Single();
        Assert.Equal(expected, item.Position);
        AssertStandableInsideMap(runtime, item.Position);

        Assert.True(runtime.ProcessAuthoritativeAction(new PlayerActionMessage(session, 3, new GroundPickupIntent(id))).Accepted);
        Assert.Equal(0, runtime.GroundItemCount);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(1.2f)]
    [InlineData(2f)]
    public void ABagDrop_LiesOnTheFloorUnderThePlayer_StandingOrMidJump(float height)
    {
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        (int cx, int cz, int floor) = FlatPatch(runtime, 4, runtime.Map.Width - 5);
        Vector3 feet = new(cx + 0.5f, floor, cz + 0.5f);

        AssertBagDropLands(runtime, feet + new Vector3(0f, 0.5f + height, 0f), feet);
    }

    [Fact]
    public void ABagDrop_OnARaisedBlock_LiesOnTheBlock()
    {
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        (int cx, int cz, int floor) = FlatPatch(runtime, 4, runtime.Map.Width - 5);
        AddColumn(runtime, cx, cz, floor, 1);
        Vector3 feet = new(cx + 0.5f, floor + 1f, cz + 0.5f);

        AssertBagDropLands(runtime, feet + new Vector3(0f, 0.5f, 0f), feet);
    }

    // The body rests on the block by its side while its centre is past the edge: the item goes down to the floor there.
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ABagDrop_PastALedge_LiesOnTheFloorBelow_StillInReach(int ledge)
    {
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        (int cx, int cz, int floor) = FlatPatch(runtime, 4, runtime.Map.Width - 5);
        AddColumn(runtime, cx, cz, floor, ledge);
        float x = cx + 1.3f;
        float z = cz + 0.5f;

        AssertBagDropLands(runtime, new Vector3(x, floor + ledge + 0.5f, z), new Vector3(x, floor, z));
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

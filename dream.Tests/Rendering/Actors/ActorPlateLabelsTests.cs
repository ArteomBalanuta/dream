using OpenTK.Mathematics;
using Xunit;
using Dream.Rendering.Actors;
using Dream.Rendering.Ui;

namespace Dream.Tests.Rendering.Actors;

public class ActorPlateLabelsTests
{
    private static readonly PlateFocus NoFocus = new(null, null, 0);
    private static readonly Vector2 Screen = new(400f, 300f);

    private static WorldActorLabelState Enemy(int health, int actorId = 2000) => new(
        Vector3.Zero, "Wolf", $"Lv 3  {health}/100", actorId, 3, health, 100, HoverDisposition.Hostile);

    private static WorldActorLabelState Player(int actorId) => new(
        Vector3.Zero, "Remote One", "Lv 12  87/100", actorId, 12, 87, 100, HoverDisposition.Friendly);

    private static HudWorldLabel? Build(
        in WorldActorLabelState label, in PlateFocus focus, HealthTrailTracker trails, float deltaSeconds = 0f)
    {
        trails.BeginFrame(deltaSeconds);
        ActorPlate plate = ActorPlateLabels.Prepare(label, focus, trails, out float trail);
        trails.EndFrame();
        return plate.IsEmpty ? null : ActorPlateLabels.Create(label, plate, trail, Screen);
    }

    [Fact]
    public void HoveredEnemy_KeepsItsPlate_WithNameLevelAndBar_AndNoHealthText()
    {
        HudWorldLabel plate = Build(Enemy(75), new PlateFocus(2000, null, 0), new HealthTrailTracker())!.Value;

        Assert.Equal(Screen, plate.Screen);
        Assert.Equal("Wolf", plate.Name);
        Assert.Equal(3, plate.Level);
        Assert.Equal(string.Empty, plate.Hint);
        Assert.Equal(0.75f, plate.BarFill);
        Assert.Equal(HoverDisposition.Hostile, plate.Relation);
        Assert.Equal(HudLabelClickKind.None, plate.Click.Kind);
    }

    [Fact]
    public void DamagedEnemy_WithoutFocus_ShowsOnlyTheBar()
    {
        HudWorldLabel plate = Build(Enemy(50), NoFocus, new HealthTrailTracker())!.Value;

        Assert.Equal(string.Empty, plate.Name);
        Assert.Equal(0, plate.Level);
        Assert.Equal(0.5f, plate.BarFill);
    }

    [Fact]
    public void FullEnemy_WithoutFocus_IsNotListed()
    {
        Assert.Null(Build(Enemy(100), NoFocus, new HealthTrailTracker()));
    }

    [Fact]
    public void OtherPlayer_ShowsNameAndLevel_WithoutABar_AndLeavesNoTrail()
    {
        HealthTrailTracker trails = new();

        HudWorldLabel plate = Build(Player(7), NoFocus, trails)!.Value;

        Assert.Equal("Remote One", plate.Name);
        Assert.Equal(12, plate.Level);
        Assert.Null(plate.BarFill);
        Assert.Equal(HoverDisposition.Friendly, plate.Relation);
        Assert.Equal(0, trails.Count);
    }

    // The trail runs from the first sight, so a hit on an enemy that showed no plate yet still leaves one.
    [Fact]
    public void HitOnAnUnlistedEnemy_DrawsTheTrailFromItsOldHealth()
    {
        HealthTrailTracker trails = new();
        Assert.Null(Build(Enemy(100), NoFocus, trails));

        HudWorldLabel plate = Build(Enemy(60), NoFocus, trails, 0.016f)!.Value;

        Assert.Equal(0.6f, plate.BarFill);
        Assert.Equal(1f, plate.BarTrail);
    }

    [Fact]
    public void WarmFrames_AllocateNothing()
    {
        WorldActorLabelState[] labels = new WorldActorLabelState[24];
        for (int i = 0; i < labels.Length; i++)
        {
            labels[i] = i % 2 == 0 ? Enemy(40 + i, 2000 + i) : Player(10 + i);
        }

        HealthTrailTracker trails = new();
        List<HudWorldLabel> destination = new(labels.Length);
        Frame(labels, trails, destination);
        Frame(labels, trails, destination);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int frame = 0; frame < 100; frame++)
        {
            Frame(labels, trails, destination);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(labels.Length, destination.Count);
    }

    private static void Frame(WorldActorLabelState[] labels, HealthTrailTracker trails, List<HudWorldLabel> destination)
    {
        destination.Clear();
        trails.BeginFrame(0.016f);
        foreach (WorldActorLabelState label in labels)
        {
            ActorPlate plate = ActorPlateLabels.Prepare(label, NoFocus, trails, out float trail);
            if (!plate.IsEmpty)
            {
                destination.Add(ActorPlateLabels.Create(label, plate, trail, Screen));
            }
        }

        trails.EndFrame();
    }
}

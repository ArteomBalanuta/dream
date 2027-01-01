using Xunit;
using Dream.Rendering.Actors;
using Dream.Tests.Utilities;

namespace Dream.Tests.Rendering.Actors;


public class HealthTrailTrackerTests
{
    private const float Tolerance = 0.001f;

    [Fact]
    public void AFirstSight_HasNoTrail()
    {
        HealthTrailTracker tracker = new();

        Assert.Equal(0.5f, Frame(tracker, 0.1f, 1, 50), Tolerance);
        Assert.Equal(0.5f, Frame(tracker, 0.1f, 1, 50), Tolerance);
        Assert.Equal(1, tracker.Count);
    }

    [Fact]
    public void ALoss_LeavesATrailThatCatchesUpInTheSetTime()
    {
        HealthTrailTracker tracker = new();
        Frame(tracker, 0.05f, 1, 100);

        // The frame that sees the loss does not advance the trail.
        Assert.Equal(1f, Frame(tracker, 0.15f, 1, 64), Tolerance);
        Assert.Equal(0.82f, Frame(tracker, 0.15f, 1, 64), Tolerance);
        Assert.Equal(0.64f, Frame(tracker, 0.25f, 1, 64), Tolerance);
        Assert.Equal(0.64f, Frame(tracker, 0.25f, 1, 64), Tolerance);
    }

    [Fact]
    public void ASecondHit_RestartsTheTrailFromWhereItWas()
    {
        HealthTrailTracker tracker = new();
        Frame(tracker, 0.05f, 1, 100);
        Frame(tracker, 0.05f, 1, 80);
        Assert.Equal(0.9f, Frame(tracker, 0.15f, 1, 80), Tolerance);

        Assert.Equal(0.9f, Frame(tracker, 0.15f, 1, 50), Tolerance);
        Assert.Equal(0.7f, Frame(tracker, 0.15f, 1, 50), Tolerance);
        Assert.Equal(0.5f, Frame(tracker, 0.15f, 1, 50), Tolerance);
    }

    [Fact]
    public void AHeal_EndsTheTrail_AndTheNextHitStartsFromTheHealedValue()
    {
        HealthTrailTracker tracker = new();
        Frame(tracker, 0.05f, 1, 100);
        Frame(tracker, 0.05f, 1, 40);

        Assert.Equal(0.7f, Frame(tracker, 0.05f, 1, 70), Tolerance);
        Assert.Equal(0.7f, Frame(tracker, 0.05f, 1, 60), Tolerance);
        Assert.Equal(0.65f, Frame(tracker, 0.15f, 1, 60), Tolerance);
    }

    [Theory]
    [InlineData(80, 100)]
    [InlineData(80, 160)]
    public void AChangedMaximumAlone_ShowsNoTrail(int firstMax, int laterMax)
    {
        HealthTrailTracker tracker = new();
        Frame(tracker, 0.05f, 1, 80, firstMax);

        float expected = 80f / laterMax;
        Assert.Equal(expected, Frame(tracker, 0.05f, 1, 80, laterMax), Tolerance);
        Assert.Equal(expected, Frame(tracker, 0.05f, 1, 80, laterMax), Tolerance);
    }

    [Fact]
    public void AReorderedList_KeepsEachTrailWithItsActor()
    {
        HealthTrailTracker tracker = new();
        tracker.BeginFrame(0.05f);
        tracker.Observe(1, 100, 100);
        tracker.Observe(2, 30, 100);
        tracker.EndFrame();
        tracker.BeginFrame(0.05f);
        tracker.Observe(1, 60, 100);
        tracker.Observe(2, 30, 100);
        tracker.EndFrame();

        tracker.BeginFrame(0.15f);
        Assert.Equal(0.3f, tracker.Observe(2, 30, 100), Tolerance);
        Assert.Equal(0.8f, tracker.Observe(1, 60, 100), Tolerance);
        tracker.EndFrame();
    }

    [Fact]
    public void ANewActorInAReusedSlot_HasNoTrail_AndTheGoneOneIsForgotten()
    {
        HealthTrailTracker tracker = new();
        Frame(tracker, 0.05f, 1, 100);
        Frame(tracker, 0.05f, 1, 90);

        Assert.Equal(0.2f, Frame(tracker, 0.05f, 2, 20), Tolerance);
        Assert.Equal(1, tracker.Count);

        // Actor 1 comes back after being left out: a first sight again.
        Assert.Equal(0.5f, Frame(tracker, 0.05f, 1, 50), Tolerance);
        Assert.Equal(1, tracker.Count);
    }

    [Fact]
    public void AnEmptyFrame_ForgetsEveryActor()
    {
        HealthTrailTracker tracker = new();
        tracker.BeginFrame(0.05f);
        tracker.Observe(1, 100, 100);
        tracker.Observe(2, 100, 100);
        tracker.EndFrame();
        Assert.Equal(2, tracker.Count);

        tracker.BeginFrame(0.05f);
        tracker.EndFrame();

        Assert.Equal(0, tracker.Count);
    }

    [Theory]
    [InlineData(0, 0, 0f)]
    [InlineData(5, 0, 0f)]
    [InlineData(5, -10, 0f)]
    [InlineData(-5, 100, 0f)]
    [InlineData(150, 100, 1f)]
    public void HealthOutsideTheRange_GivesAFractionFromZeroToOne(int current, int max, float expected)
    {
        HealthTrailTracker tracker = new();

        Assert.Equal(expected, Frame(tracker, 0.05f, 1, current, max), Tolerance);
        Assert.Equal(expected, Frame(tracker, 0.05f, 1, current, max), Tolerance);
        Assert.Equal(1, tracker.Count);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(-1f)]
    public void AnUnusableTimeStep_DoesNotMoveTheTrail(float deltaSeconds)
    {
        HealthTrailTracker tracker = new();
        Frame(tracker, 0.05f, 1, 100);
        Frame(tracker, 0.05f, 1, 60);

        Assert.Equal(1f, Frame(tracker, deltaSeconds, 1, 60), Tolerance);
        Assert.Equal(0.8f, Frame(tracker, 0.15f, 1, 60), Tolerance);
    }

    [Fact]
    public void WarmFrames_WithHitsAndActorsComingAndGoing_AllocateNothing()
    {
        HealthTrailTracker tracker = new();
        int frame = 0;

        AllocationAssert.AtMost(0, () =>
        {
            frame++;
            tracker.BeginFrame(0.016f);
            for (int actor = 0; actor < 24; actor++)
            {
                tracker.Observe(actor, 100 - (frame % 50), 100);
            }

            // One actor under a fresh id every frame, so an old entry is dropped and a new one added.
            tracker.Observe(1000 + frame, 80, 100);
            tracker.EndFrame();
        });

        Assert.Equal(25, tracker.Count);
    }

    private static float Frame(HealthTrailTracker tracker, float deltaSeconds, int actorId, int current, int max = 100)
    {
        tracker.BeginFrame(deltaSeconds);
        float trail = tracker.Observe(actorId, current, max);
        tracker.EndFrame();
        return trail;
    }
}

using Dream.Assets;
using Dream.Client.Presentation;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Dream.Rendering.Effects;
using Dream.Simulation.Combat;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;
using Xunit.Abstractions;

namespace Dream.Tests.Client.Scenes;

// A remote player from the snapshots to the clip shown: presenter, scene and motion with the shipped clips.
// Everything motion is told belongs to the body that is drawn, which is some ticks behind the newest snapshot.
public sealed class PlaySceneMotionRemoteTests(PlaySceneMotionRemoteTests.SharedScene shared, ITestOutputHelper output)
    : IClassFixture<PlaySceneMotionRemoteTests.SharedScene>
{
    // One scene for all cases: it gives the map and collects the facts, and keeps nothing of a remote player.
    public sealed class SharedScene : IAsyncLifetime
    {
        internal PlaySceneMotionInputsTests.Fixture Scene { get; private set; } = null!;

        public async Task InitializeAsync() => Scene = await PlaySceneMotionInputsTests.Fixture.StartAsync();

        public async Task DisposeAsync() => await Scene.DisposeAsync();
    }

    private const int Actor = 7;
    private const int SnapshotTicks = 2;
    private const float TickSeconds = 1f / SimulationClock.AuthoritativeTicksPerSecond;

    // One drawn frame at each tick.
    private sealed record Frame(int Tick, Vector3 Drawn, ActorMotionInputs Inputs, string Clip);

    [Theory]
    [InlineData(6, 1.72f, 40)]
    [InlineData(6, 1.72f, 41)]
    [InlineData(6, 4.0f, 40)]
    [InlineData(6, 4.0f, 41)]
    [InlineData(12, 1.72f, 40)]
    [InlineData(12, 1.72f, 41)]
    [InlineData(12, 4.0f, 40)]
    [InlineData(12, 4.0f, 41)]
    public void TheLegsStartAndStopWithTheDrawnBody(int delay, float speed, int start)
    {
        PlaySceneMotionInputsTests.Fixture fixture = shared.Scene;
        Vector3 stand = StandingPlace(fixture, out _);
        int stop = start + 64;
        List<Frame> frames = Play(fixture, delay, stop + 60,
            tick => stand + (Vector3.UnitZ * speed * TickSeconds * (Math.Clamp(tick, start, stop) - start)));

        // A frame has moved when the body is drawn elsewhere than in the frame before.
        int bodyStarts = Enumerable.Range(1, frames.Count - 1).First(i => Moved(frames, i));
        int bodyStops = 1 + Enumerable.Range(1, frames.Count - 1).Last(i => Moved(frames, i));
        int legsStart = frames.FindIndex(frame => IsGait(frame.Clip));
        int legsStop = frames.FindLastIndex(frame => IsGait(frame.Clip)) + 1;
        float slid = (frames[bodyStops].Drawn - frames[Math.Min(legsStop, bodyStops)].Drawn).Length;
        string told = $"delay {delay}, {speed} u/s: body {bodyStarts}..{bodyStops}, legs {legsStart}..{legsStop}, slid {slid:0.00}";
        output.WriteLine(told);

        Assert.True(Math.Abs(legsStart - bodyStarts) <= 3 && Math.Abs(legsStop - bodyStops) <= 3, told);
        // One gait: idle before, idle after, nothing between.
        Assert.All(frames.GetRange(legsStart, legsStop - legsStart), frame => Assert.True(IsGait(frame.Clip), frame.Clip));
        AssertVelocityIsTheDrawnOne(frames);
    }

    [Theory]
    [InlineData(6, 1.72f)]
    [InlineData(6, 4.0f)]
    [InlineData(12, 1.72f)]
    [InlineData(12, 4.0f)]
    public void WhenTheSnapshotsStopInMidWalk_TheFigureIdles_AndWalksAgainWithThem(int delay, float speed)
    {
        const int Lost = 60, Back = 200, Ticks = 240;
        // One second of simulation ticks.
        const int Second = SimulationClock.AuthoritativeTicksPerSecond;
        PlaySceneMotionInputsTests.Fixture fixture = shared.Scene;
        Vector3 stand = StandingPlace(fixture, out _);
        // The body goes on, but what it does between the two ticks is never told.
        List<Frame> frames = Play(
            fixture, delay, Ticks, tick => stand + (Vector3.UnitZ * speed * TickSeconds * Math.Min(tick, Lost + (Math.Max(0, tick - Back)))),
            tick => tick is < Lost or >= Back);

        int bodyStops = 1 + Enumerable.Range(1, Back - 1).Last(i => Moved(frames, i));
        // The first snapshot back may move the drawn body once; it walks again when frame after frame does.
        int bodyReturns = Enumerable.Range(Back, Ticks - Back - 3).First(i => Enumerable.Range(i, 3)
            .All(j => (frames[j].Drawn - frames[j - 1].Drawn).Length > .5f * speed * TickSeconds));
        int idle = frames.FindIndex(bodyStops, frame => frame.Clip.StartsWith("idle", StringComparison.Ordinal));
        int walks = frames.FindIndex(Back, frame => IsGait(frame.Clip));
        string told = $"delay {delay}, {speed} u/s: body stops {bodyStops} and returns {bodyReturns}, idle {idle}, walks {walks}";
        output.WriteLine(told);

        Assert.True(IsGait(frames[bodyStops - 1].Clip), told);
        Assert.True(idle >= 0 && idle - bodyStops <= Second && walks >= 0 && Math.Abs(walks - bodyReturns) <= 3, told);
        Assert.All(frames.GetRange(idle, bodyReturns - 3 - idle), frame => Assert.StartsWith("idle", frame.Clip));
    }

    [Theory]
    [InlineData(6)]
    [InlineData(12)]
    public void InAJump_VelocityAndGroundAreThoseOfTheDrawnBody(int delay)
    {
        PlaySceneMotionInputsTests.Fixture fixture = shared.Scene;
        Vector3 stand = StandingPlace(fixture, out float ground);
        // Up and down again in 40 ticks, 1.2 units high, as a snapshot would carry it.
        List<Frame> frames = Play(fixture, delay, 110, tick =>
        {
            float t = Math.Clamp((tick - 30) / 40f, 0f, 1f);
            return stand + (Vector3.UnitY * 4.8f * t * (1f - t));
        });

        int wrong = frames.Count(frame => frame.Inputs.Grounded != FxShadowRules.PlayerFeet(frame.Drawn).Y - ground < .3f);
        int inAir = frames.Count(frame => !(FxShadowRules.PlayerFeet(frame.Drawn).Y - ground < .3f));
        output.WriteLine($"delay {delay}: {wrong} frames with the wrong ground, {inAir} drawn in the air, highest {frames.Max(f => f.Drawn.Y) - stand.Y:0.00}");
        Assert.InRange(inAir, 20, 40);
        Assert.Equal(0, wrong);
        AssertVelocityIsTheDrawnOne(frames);
    }

    [Fact]
    public void WithOneSample_TheBodyStands_AndFromTwoItMoves()
    {
        ClientScenePresenter presenter = new("me");
        Vector3 stand = StandingPlace(shared.Scene, out _);
        presenter.ApplySnapshot(Snapshot(10, stand));
        ActorMotionInputs one = shared.Scene.Collect(presenter.BuildRemotePlayerStates(10))[1];
        presenter.ApplySnapshot(Snapshot(12, stand + (Vector3.UnitX * .1f)));
        ActorMotionInputs two = shared.Scene.Collect(presenter.BuildRemotePlayerStates(11))[1];

        Assert.Equal((Vector3.Zero, false, true), (one.Velocity, one.MoveIntent, one.Grounded));
        Assert.Equal(3.2f, two.Velocity.X, 2);
        Assert.True(two.MoveIntent);
    }

    [Fact]
    public void AfterARespawnElsewhere_TheBodyStands()
    {
        ClientScenePresenter presenter = new("me");
        Vector3 stand = StandingPlace(shared.Scene, out _);
        presenter.ApplySnapshot(Snapshot(10, stand));
        presenter.ApplySnapshot(Snapshot(12, stand + Vector3.UnitX, alive: false));
        presenter.ApplySnapshot(Snapshot(14, stand + (Vector3.UnitX * 9f)));

        ActorMotionInputs back = shared.Scene.Collect(presenter.BuildRemotePlayerStates(14))[1];

        Assert.Equal((Vector3.Zero, false), (back.Velocity, back.MoveIntent));
    }

    [Fact]
    public void EightPlayers_BuildingTheStatesAndCollectingTheInputs_AllocatesNothing()
    {
        ClientScenePresenter presenter = new("me");
        Vector3 stand = StandingPlace(shared.Scene, out _);
        for (int tick = 0; tick <= 20; tick += 2)
        {
            Vector3 at = stand + (Vector3.UnitX * tick * .05f);
            ServerSnapshotEnvelope one = Snapshot((ulong)tick, at);
            presenter.ApplySnapshot(one with
            {
                Actors = [.. Enumerable.Range(2, 7).Select(id => one.Actors[0] with { ActorId = id, SessionId = $"remote-{id}" })],
            });
        }

        int count = 0;
        AllocationAssert.AtMost(0, () =>
            count = shared.Scene.Client.Scene.CollectActorInputs(true, presenter.BuildRemotePlayerStates(13.5)).Length);

        Assert.Equal(8, count);
    }

    private void AssertVelocityIsTheDrawnOne(List<Frame> frames)
    {
        float worst = 0f;
        for (int i = 1; i < frames.Count - 1; i++)
        {
            Vector3 drawn = (frames[i + 1].Drawn - frames[i - 1].Drawn) / (2f * TickSeconds);
            worst = MathF.Max(worst, (frames[i].Inputs.Velocity - drawn).Length);
        }

        output.WriteLine($"velocity off by {worst:0.00} at most");
        Assert.True(worst < .01f, $"The velocity handed over differs from that of the drawn body by {worst:0.00} units/s.");
    }

    private static bool Moved(List<Frame> frames, int i) => (frames[i].Drawn - frames[i - 1].Drawn).Length > 1e-4f;

    // A clip of the legs that travel: any direction, any speed.
    private static bool IsGait(string clip) =>
        clip.StartsWith("forward-", StringComparison.Ordinal) || clip.StartsWith("back-", StringComparison.Ordinal)
        || clip.StartsWith("left-", StringComparison.Ordinal) || clip.StartsWith("right-", StringComparison.Ordinal);

    // arrives tells the ticks whose snapshot reaches the client; none holds back every one.
    private static List<Frame> Play(
        PlaySceneMotionInputsTests.Fixture fixture, int delay, int ticks, Func<int, Vector3> at, Func<int, bool>? arrives = null)
    {
        ClientScenePresenter presenter = new("me");
        ActorMotionSystem motion = ShippedClips();
        ActorKey key = new(ActorKind.RemotePlayer, Actor);
        List<Frame> frames = [];
        for (int tick = 0; tick < ticks; tick++)
        {
            if (tick % SnapshotTicks == 0 && arrives?.Invoke(tick) != false)
            {
                presenter.ApplySnapshot(Snapshot((ulong)tick, at(tick)));
            }

            IReadOnlyList<RemotePlayerPresentationState> states = presenter.BuildRemotePlayerStates(tick - delay);
            ReadOnlySpan<ActorMotionInputs> inputs = fixture.Client.Scene.CollectActorInputs(true, states);
            motion.Advance(inputs, TickSeconds);
            Assert.True(motion.TryGet(key, out ActorPose? pose));
            frames.Add(new Frame(tick, states[0].Pose.Position, inputs[1], pose.Report.Clip));
        }

        return frames;
    }

    private static ActorMotionSystem ShippedClips()
    {
        ActorMotionSystem motion = new(AssetPaths.AnimationsDirectory, line => Assert.Fail(line));
        Assert.True(SpinWait.SpinUntil(() => motion.PendingClips == 0, TimeSpan.FromSeconds(30)), "The clips are still loading.");
        return motion;
    }

    private static Vector3 StandingPlace(PlaySceneMotionInputsTests.Fixture fixture, out float ground)
    {
        Vector3 place = fixture.Client.World.Player.GetWorldPosition();
        Assert.True(FxGroundProbe.TryFindGroundY(fixture.Client.World.Map, place, out ground));
        return new Vector3(place.X, ground + FxShadowRules.PlayerPoseToFeet, place.Z);
    }

    private static ServerSnapshotEnvelope Snapshot(ulong tick, Vector3 position, bool alive = true) => new(
        tick,
        new Dictionary<string, ulong>(),
        [new ActorSnapshot(Actor, CreatureKind.Player, "remote", position, Vector3.UnitZ, alive ? 100 : 0, 100, alive, DisplayName: "Remote")],
        PlayerInteractionMode.Combat,
        null,
        [],
        []);
}

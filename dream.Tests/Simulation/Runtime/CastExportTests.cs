using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Content;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;
using OpenTK.Mathematics;

namespace Dream.Tests.Simulation.Runtime;

// What the server tells about casts: the fields of a start, the pending limits, and what still runs at a
// join and a resync.
public sealed class CastExportTests
{
    private const string Cleave = "skill.cleave";
    private static readonly PlayerSessionId A = new("cast-runs-a");
    private static readonly PlayerSessionId B = new("cast-runs-b");

    [Theory]
    [InlineData("skill.cleave")]
    [InlineData("skill.bolt")]
    [InlineData("skill.mend")]
    public void The_Old_Three_Name_Their_Skill(string key)
    {
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        runtime.AttachRemoteSession(A, "Alice");
        ulong tick = 0;
        WaveIRuntimeKit.Tick(runtime, ref tick, 10);
        IAuthoritativePlayerTarget target = WaveIRuntimeKit.Target(runtime, A.Value);
        WaveIRuntimeKit.EnterCombat(runtime, A);
        target.Combatant.Health.ApplyDamage(50);
        Assert.True(ContentCatalog.Shipped.TryGetSkill(key, out SkillDefinition? skill));
        Vector3 eye = target.EyePosition;
        Vector3 aim = new(1f, 0.25f, 1f);

        // The key in capitals: the event carries the content's own.
        Assert.True(runtime.ProcessAuthoritativeAction(
            new PlayerActionMessage(A, 1, new SkillUseIntent(key.ToUpperInvariant(), aim))).Accepted);

        CastEventDelta cast = Assert.Single(runtime.ExportServerSnapshotEnvelope().CastEvents!);
        Assert.Equal(
            new CastEventDelta(target.ActorId, skill!.Kind, eye, aim, skill.Range, key, runtime.CurrentServerTick),
            cast);
        Assert.Null(cast.Target);
    }

    [Fact]
    public void Each_Pending_List_Is_Bounded()
    {
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();

        foreach (int queued in new[] { 256, 257 })
        {
            for (int i = 0; i < queued; i++)
            {
                runtime.QueueCastEnd(new CastEndDelta(i, 1, 2, CastEndReason.Died));
                runtime.QueueCastEvent(new CastEventDelta(i, SkillKind.RangedBolt, Vector3.Zero, Vector3.UnitZ, 18f));
                runtime.QueueStrengthening(new StrengthenDelta(i, 1, 641, 25));
            }

            ServerSnapshotEnvelope snapshot = runtime.ExportServerSnapshotEnvelope();

            // The first are kept, the rest of the tick is dropped.
            Assert.Equal(Enumerable.Range(0, 256), snapshot.CastEnds!.Select(end => end.ActorId));
            Assert.Equal(Enumerable.Range(0, 256), snapshot.CastEvents!.Select(cast => cast.ActorId));
            Assert.Equal(Enumerable.Range(0, 256), snapshot.Strengthenings!.Select(delta => delta.ActorId));
        }

        ServerSnapshotEnvelope quiet = runtime.ExportServerSnapshotEnvelope();
        Assert.Null(quiet.CastEnds);
        Assert.Null(quiet.CastEvents);
        Assert.Null(quiet.Strengthenings);
    }

    [Fact]
    public void Join_And_Resync_Carry_What_Runs()
    {
        WorldSessionRuntime runtime = new(WorldDefaults.StartupFloorSize, WaveIRuntimeKit.FarStart, new SceneEventHub());
        using RuntimeAuthoritativeSessionHost host = new(runtime);
        host.JoinSession(A.Value, "Alice");
        ulong tick = 0;
        WaveIRuntimeKit.Tick(runtime, ref tick, 10);
        WaveIRuntimeKit.EnterCombat(runtime, A);

        // Nothing runs: both are absent, not empty.
        JoinAcceptedMessage quiet = host.JoinSession(A.Value, "Alice");
        Assert.Null(quiet.RunningCasts);
        Assert.Null(quiet.Strengthenings);
        Assert.Null(runtime.ExportWorldResyncEnvelope().RunningCasts);
        Assert.Null(runtime.ExportWorldResyncEnvelope().Strengthenings);

        ulong start = runtime.CurrentServerTick;
        Assert.True(runtime.ProcessAuthoritativeAction(new PlayerActionMessage(A, 1, new SkillUseIntent(Cleave))).Accepted);
        Assert.True(runtime.Sessions.TryGet(A, out ConnectedPlayer? alice));
        alice!.StrengthenStartTick = start;
        alice.StrengthenEndTick = start + 640;
        alice.StrengthenPercent = 25;
        StrengthenDelta strengthening = new(alice.ActorId, start, start + 640, 25);

        // The first join of a session, and a repeated one: the two places that build a join.
        JoinAcceptedMessage first = host.JoinSession(B.Value, "Bob");
        JoinAcceptedMessage repeated = host.JoinSession(B.Value, "Bob");
        ServerSnapshotEnvelope resync = runtime.ExportWorldResyncEnvelope();
        ServerSnapshotEnvelope next = runtime.ExportServerSnapshotEnvelope();

        CastEventDelta cast = Assert.Single(next.CastEvents!);
        Assert.Equal((Cleave, start, alice.ActorId), (cast.SkillKey, cast.StartTick, cast.ActorId));
        Assert.Equal([cast], first.RunningCasts!);
        Assert.Equal([cast], repeated.RunningCasts!);
        Assert.Equal([cast], resync.RunningCasts!);
        Assert.Null(resync.CastEvents);
        Assert.Equal([strengthening], first.Strengthenings!);
        Assert.Equal([strengthening], repeated.Strengthenings!);
        Assert.Equal([strengthening], resync.Strengthenings!);
        Assert.Null(next.RunningCasts);
        Assert.Null(runtime.ExportServerSnapshotEnvelope().CastEvents);

        // The cast runs through its last mark, at age 30, and is gone after it; a strengthening is over on
        // its end tick.
        WaveIRuntimeKit.Tick(runtime, ref tick, 30);
        Assert.Equal(start + 30, runtime.CurrentServerTick);
        Assert.Equal([cast], runtime.ExportWorldResyncEnvelope().RunningCasts!);
        alice.StrengthenEndTick = runtime.CurrentServerTick;
        WaveIRuntimeKit.Tick(runtime, ref tick, 1);
        Assert.Null(host.JoinSession(B.Value, "Bob").RunningCasts);
        Assert.Null(runtime.ExportWorldResyncEnvelope().Strengthenings);

        // A strengthening goes with the seat: whoever comes back starts without it.
        alice.StrengthenEndTick = runtime.CurrentServerTick + 640;
        runtime.DetachRemoteSession(A);
        Assert.Null(host.JoinSession(A.Value, "Alice").Strengthenings);

        foreach (string key in new[]
        {
            "skill.whirlwind", "skill.leap-slam", "skill.ground-slam", "skill.dash-strike",
            "skill.multishot", "skill.falling-star", "skill.frost-nova", "skill.war-cry"
        })
        {
            Carries_A_Cast_Under_A_Shout(key);
        }
    }

    // A War Cry's strengthening runs, and a cast of the key beside it.
    private static void Carries_A_Cast_Under_A_Shout(string key)
    {
        using CastRig rig = new(A, B);
        Assert.True(Assert.Single(rig.Send(rig.Request(A, 1, "skill.war-cry"))).Accepted);
        ulong shouted = rig.Now;
        if (key != "skill.war-cry")
        {
            rig.Tick(20);
            Assert.True(Assert.Single(rig.Send(rig.Request(A, 2, key))).Accepted, key);
        }
        else
        {
            rig.Tick(14);
        }

        JoinAcceptedMessage join = rig.Host.JoinSession("cast-runs-c", "Carol");
        ServerSnapshotEnvelope resync = rig.Runtime.ExportWorldResyncEnvelope();
        ServerSnapshotEnvelope next = rig.Runtime.ExportServerSnapshotEnvelope();

        StrengthenDelta running = new(rig.Target(A).ActorId, shouted + 14, shouted + 654, 25);
        Assert.Equal([running], join.Strengthenings!);
        Assert.Equal([running], resync.Strengthenings!);
        Assert.Equal([running], next.Strengthenings!);
        CastEventDelta started = Assert.Single(next.CastEvents!, cast => cast.SkillKey == key);
        Assert.Contains(started, join.RunningCasts!);
        Assert.Contains(started, resync.RunningCasts!);
        Assert.Null(resync.CastEvents);
        Assert.Empty(rig.Casts());
    }

    [Fact]
    public void A_Running_Leap_Is_Carried_Too()
    {
        using CastRig rig = new(A, B);
        WorldSessionRuntime runtime = rig.Runtime;
        Assert.True(Assert.Single(rig.Send(rig.Request(A, 1, CastRig.Leap))).Accepted);
        ulong start = rig.Now;

        JoinAcceptedMessage join = rig.Host.JoinSession("cast-runs-c", "Carol");
        ServerSnapshotEnvelope resync = runtime.ExportWorldResyncEnvelope();
        CastEventDelta cast = Assert.Single(rig.Casts());

        Assert.Equal((CastRig.Leap, start, SkillKind.LeapStrike), (cast.SkillKey, cast.StartTick, cast.Kind));
        Assert.NotNull(cast.Target);
        Assert.Equal([cast], join.RunningCasts!);
        Assert.Equal([cast], resync.RunningCasts!);
        Assert.Null(resync.CastEvents);
        Assert.Empty(rig.Casts());

        // The leap runs through its last mark, at age 75.
        rig.Tick(75);
        Assert.Equal([cast], runtime.ExportWorldResyncEnvelope().RunningCasts!);
        rig.Tick(1);
        Assert.Null(runtime.ExportWorldResyncEnvelope().RunningCasts);
    }
}

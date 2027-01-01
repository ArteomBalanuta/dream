using Dream.Client.Replication;
using Dream.Client.Skills;
using Dream.Rendering.Effects;
using Dream.Simulation.Combat;
using Dream.Simulation.Content;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Replication;

// A peer's cast arrives as a CastEventDelta and must publish the same SkillCastEvent the local player's own
// cast does. The caster's own event is skipped (it already drew locally), absent and empty lists are "no
// casts", and a malformed event is ignored rather than thrown, because this runs on the frame thread.
public class ClientSnapshotCastApplierTests
{
    private const int LocalActorId = 7;
    private const int PeerActorId = 9;
    private static readonly Vector3 Origin = new(4f, 1f, -2f);

    private static (SceneEventHub Hub, List<SkillCastEvent> Seen) Listen()
    {
        SceneEventHub hub = new();
        List<SkillCastEvent> seen = [];
        hub.Subscribe<SkillCastEvent>(seen.Add);
        return (hub, seen);
    }

    private static ServerSnapshotEnvelope Snapshot(IReadOnlyList<CastEventDelta>? casts)
    {
        return new ServerSnapshotEnvelope(
            1,
            new Dictionary<string, ulong>(),
            Array.Empty<ActorSnapshot>(),
            PlayerInteractionMode.Building,
            null,
            Array.Empty<WorldMutationDelta>(),
            Array.Empty<DamageEventDelta>(),
            CastEvents: casts);
    }

    [Theory]
    [InlineData(SkillKind.MeleeArc, SkillFxKind.Arc, 3.5f)]
    [InlineData(SkillKind.RangedBolt, SkillFxKind.Bolt, 18f)]
    [InlineData(SkillKind.SelfHeal, SkillFxKind.Mend, 0f)]
    public void PeerCast_PublishesOneEventWithTheRightKindAndGeometry(SkillKind kind, SkillFxKind fx, float range)
    {
        (SceneEventHub hub, List<SkillCastEvent> seen) = Listen();
        CastEventDelta[] casts = [new(PeerActorId, kind, Origin, new Vector3(3f, 0f, 4f), range)];

        int published = ClientSnapshotCastApplier.Apply(hub, Snapshot(casts), LocalActorId);

        Assert.Equal(1, published);
        SkillCastEvent e = Assert.Single(seen);
        Assert.Equal(fx, e.Kind);
        Assert.Equal(Origin, e.Origin);
        Assert.Equal(range, e.Range);
        Assert.Equal(new Vector3(0.6f, 0f, 0.8f), e.Direction);
        Assert.Equal(PeerActorId, e.CasterActorId);
    }

    [Fact]
    public void OwnCast_IsSuppressed_AndPeerCastInTheSameSnapshotStillDraws()
    {
        (SceneEventHub hub, List<SkillCastEvent> seen) = Listen();
        CastEventDelta[] casts =
        [
            new(LocalActorId, SkillKind.MeleeArc, Origin, Vector3.UnitX, 3.5f),
            new(PeerActorId, SkillKind.RangedBolt, Origin, Vector3.UnitZ, 18f)
        ];

        ClientSnapshotCastApplier.Apply(hub, Snapshot(casts), LocalActorId);

        Assert.Equal(SkillFxKind.Bolt, Assert.Single(seen).Kind);
    }

    [Fact]
    public void UnknownLocalActor_SuppressesNothing()
    {
        (SceneEventHub hub, List<SkillCastEvent> seen) = Listen();
        CastEventDelta[] casts = [new(0, SkillKind.MeleeArc, Origin, Vector3.UnitX, 3.5f)];

        ClientSnapshotCastApplier.Apply(hub, Snapshot(casts), 0);

        Assert.Single(seen);
    }

    [Fact]
    public void AbsentAndEmptyLists_PublishNothingAndDoNotThrow()
    {
        (SceneEventHub hub, List<SkillCastEvent> seen) = Listen();

        Assert.Equal(0, ClientSnapshotCastApplier.Apply(hub, Snapshot(null), LocalActorId));
        Assert.Equal(0, ClientSnapshotCastApplier.Apply(hub, Snapshot(Array.Empty<CastEventDelta>()), LocalActorId));
        Assert.Equal(0, ClientSnapshotCastApplier.Apply(hub, default, LocalActorId));

        Assert.Empty(seen);
    }

    [Fact]
    public void MalformedEvents_AreIgnoredNotThrown_AndGoodOnesAroundThemStillDraw()
    {
        (SceneEventHub hub, List<SkillCastEvent> seen) = Listen();
        CastEventDelta[] casts =
        [
            new(PeerActorId, (SkillKind)99, Origin, Vector3.UnitX, 3.5f),
            new(PeerActorId, SkillKind.MeleeArc, new Vector3(float.NaN, 0f, 0f), Vector3.UnitX, 3.5f),
            new(PeerActorId, SkillKind.MeleeArc, Origin, new Vector3(float.PositiveInfinity, 0f, 0f), 3.5f),
            new(PeerActorId, SkillKind.MeleeArc, Origin, Vector3.UnitX, 0f),
            new(PeerActorId, SkillKind.RangedBolt, Origin, Vector3.UnitX, -1f),
            new(PeerActorId, SkillKind.RangedBolt, Origin, Vector3.UnitX, float.NaN),
            new(PeerActorId, SkillKind.RangedBolt, Origin, Vector3.UnitX, 18f)
        ];

        int published = ClientSnapshotCastApplier.Apply(hub, Snapshot(casts), LocalActorId);

        Assert.Equal(1, published);
        Assert.Equal(SkillFxKind.Bolt, Assert.Single(seen).Kind);
    }

    [Fact]
    public void ABacklog_IsCappedPerSnapshot()
    {
        (SceneEventHub hub, List<SkillCastEvent> seen) = Listen();
        CastEventDelta[] casts = new CastEventDelta[ClientSnapshotCastApplier.MaxCastEventsPerSnapshot + 30];
        Array.Fill(casts, new CastEventDelta(PeerActorId, SkillKind.MeleeArc, Origin, Vector3.UnitX, 3.5f));

        ClientSnapshotCastApplier.Apply(hub, Snapshot(casts), LocalActorId);

        Assert.Equal(ClientSnapshotCastApplier.MaxCastEventsPerSnapshot, seen.Count);
    }

    [Fact]
    public void NullHub_DoesNotThrow()
    {
        CastEventDelta[] casts = [new(PeerActorId, SkillKind.MeleeArc, Origin, Vector3.UnitX, 3.5f)];

        Assert.Equal(0, ClientSnapshotCastApplier.Apply(null!, Snapshot(casts), LocalActorId));
    }

    private static ServerSnapshotEnvelope CastSnapshot(
        IReadOnlyList<CastEventDelta>? casts = null,
        IReadOnlyList<CastEndDelta>? ends = null,
        IReadOnlyList<StrengthenDelta>? strengthenings = null,
        IReadOnlyList<CastEventDelta>? running = null) =>
        Snapshot(casts) with { ServerTick = 500, CastEnds = ends, Strengthenings = strengthenings, RunningCasts = running };

    private static List<string> ListenToRecords(SceneEventHub hub)
    {
        List<string> seen = [];
        hub.Subscribe<CastStartReceived>(r => seen.Add(
            $"start {r.Cast.ActorId} {r.Cast.SkillKey} {r.SnapshotTick} {(r.FromResync ? "resync" : "new")}"));
        hub.Subscribe<CastEndReceived>(r => seen.Add($"end {r.End.ActorId} {r.End.Tick}"));
        hub.Subscribe<StrengthenReceived>(r => seen.Add($"strengthen {r.Strengthening.ActorId} {r.Strengthening.EndTick}"));
        return seen;
    }

    private static CastEventDelta Named(int actor, SkillKind kind, string key) =>
        new(actor, kind, Origin, Vector3.UnitX, 5f, key, 490);

    [Fact]
    public void Publishes_The_Cast_Records()
    {
        (SceneEventHub hub, _) = Listen();
        List<string> seen = ListenToRecords(hub);
        ServerSnapshotEnvelope snapshot = CastSnapshot(
            casts: [Named(LocalActorId, SkillKind.DashStrike, "skill.dash-strike"), Named(PeerActorId, SkillKind.MeleeArc, "skill.cleave")],
            ends: [new CastEndDelta(LocalActorId, 400, 410, CastEndReason.Died)],
            strengthenings: [new StrengthenDelta(PeerActorId, 480, 1120, 25)],
            running: [Named(PeerActorId, SkillKind.LeapStrike, "skill.leap-slam")]);

        ClientSnapshotCastApplier.Apply(hub, snapshot, LocalActorId);

        Assert.Equal(
            [
                $"start {LocalActorId} skill.dash-strike 500 new",
                $"start {PeerActorId} skill.cleave 500 new",
                $"start {PeerActorId} skill.leap-slam 500 resync",
                $"end {LocalActorId} 410",
                $"strengthen {PeerActorId} 1120"
            ],
            seen);
    }

    [Fact]
    public void New_Skills_Are_No_Old_Cast_Event()
    {
        (SceneEventHub hub, List<SkillCastEvent> old) = Listen();
        List<string> records = ListenToRecords(hub);
        ServerSnapshotEnvelope snapshot = CastSnapshot(
            casts:
            [
                Named(PeerActorId, SkillKind.DashStrike, "skill.dash-strike"),
                Named(PeerActorId, SkillKind.MeleeArc, "skill.cleave"),
                Named(LocalActorId, SkillKind.MeleeArc, "skill.cleave")
            ],
            running: [Named(PeerActorId, SkillKind.MeleeArc, "skill.cleave")]);

        int published = ClientSnapshotCastApplier.Apply(hub, snapshot, LocalActorId);

        Assert.Equal(1, published);
        Assert.Equal(SkillFxKind.Arc, Assert.Single(old).Kind);
        Assert.Equal(4, records.Count);
    }

    [Fact]
    public void Ends_Arrive_Without_Starts()
    {
        CastEndDelta end = new(PeerActorId, 400, 410, CastEndReason.LeftCombat);
        StrengthenDelta strengthening = new(PeerActorId, 480, 1120, 25);
        CastEventDelta running = Named(PeerActorId, SkillKind.LeapStrike, "skill.leap-slam");
        ServerSnapshotEnvelope[] snapshots =
        [
            CastSnapshot(ends: [end]),
            CastSnapshot(strengthenings: [strengthening]),
            CastSnapshot(running: [running])
        ];

        foreach (ServerSnapshotEnvelope snapshot in snapshots)
        {
            SceneEventHub hub = new();
            List<string> seen = ListenToRecords(hub);

            Assert.Equal(0, ClientSnapshotCastApplier.Apply(hub, snapshot, LocalActorId));

            Assert.Single(seen);
        }
    }

    [Fact]
    public void Actors_Are_Published_Last()
    {
        SceneEventHub hub = new();
        List<string> seen = ListenToRecords(hub);
        hub.Subscribe<CastActorsSeen>(r => seen.Add(
            $"actors {r.Tick} {string.Join(',', r.Actors.Select(a => a.ActorId))} {(r.Complete ? "complete" : "withheld")}"));
        ActorSnapshot peer = new(PeerActorId, CreatureKind.Player, "peer", Vector3.Zero, Vector3.UnitX, 100, 100, true);
        ServerSnapshotEnvelope snapshot = CastSnapshot(
            casts: [Named(PeerActorId, SkillKind.DashStrike, "skill.dash-strike")],
            ends: [new CastEndDelta(PeerActorId, 400, 410, CastEndReason.Died)],
            strengthenings: [new StrengthenDelta(PeerActorId, 480, 1120, 25)]) with { Actors = [peer] };

        ClientSnapshotCastApplier.Apply(hub, snapshot, LocalActorId);

        Assert.Equal(4, seen.Count);
        Assert.Equal($"actors 500 {PeerActorId} complete", seen[^1]);

        // A delta frame that named an actor the list does not carry withheld it.
        seen.Clear();
        ActorWireRecord[] records = [new(PeerActorId, ActorFieldGroups.None), new(12, ActorFieldGroups.None)];
        ClientSnapshotCastApplier.Apply(
            hub, Snapshot(null) with { ServerTick = 501, Actors = [peer], ActorFrame = new ActorWireFrame(9, 8, records) }, LocalActorId);
        Assert.Equal([$"actors 501 {PeerActorId} withheld"], seen);

        // An empty list is a list; no list at all is not.
        seen.Clear();
        ClientSnapshotCastApplier.Apply(hub, Snapshot(null) with { ServerTick = 502 }, LocalActorId);
        ClientSnapshotCastApplier.Apply(hub, default, LocalActorId);
        Assert.Equal(["actors 502  complete"], seen);
    }

    [Fact]
    public void Each_List_Is_Read_Up_To_Its_Limit()
    {
        SceneEventHub hub = new();
        List<string> seen = ListenToRecords(hub);
        CastEventDelta[] casts = new CastEventDelta[65];
        Array.Fill(casts, Named(PeerActorId, SkillKind.DashStrike, "skill.dash-strike"));
        CastEndDelta[] ends = new CastEndDelta[65];
        Array.Fill(ends, new CastEndDelta(PeerActorId, 400, 410, CastEndReason.Died));
        StrengthenDelta[] strengthenings = new StrengthenDelta[65];
        Array.Fill(strengthenings, new StrengthenDelta(PeerActorId, 480, 1120, 25));

        ClientSnapshotCastApplier.Apply(hub, CastSnapshot(casts, ends, strengthenings, casts), LocalActorId);

        Assert.Equal(64, seen.Count(s => s.EndsWith(" new", StringComparison.Ordinal)));
        Assert.Equal(64, seen.Count(s => s.EndsWith(" resync", StringComparison.Ordinal)));
        Assert.Equal(64, seen.Count(s => s.StartsWith("end ", StringComparison.Ordinal)));
        Assert.Equal(64, seen.Count(s => s.StartsWith("strengthen ", StringComparison.Ordinal)));
    }
}

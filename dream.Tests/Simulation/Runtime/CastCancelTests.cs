using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Combat;
using Dream.Simulation.Enemies;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;

namespace Dream.Tests.Simulation.Runtime;

// A running cast whose caster dies, leaves Combat mode or disconnects: no later hit falls, and the first two
// are told to the clients with the first tick whose strikes no longer fell. Cleave's window opens 8 ticks
// after the cast and closes 14 ticks after it; the cast runs until tick 30.
public sealed class CastCancelTests
{
    private const string Cleave = "skill.cleave";
    private static readonly PlayerSessionId A = new("cancel-a");
    private static readonly PlayerSessionId B = new("cancel-b");

    public enum Cause { Death, LeftCombat, Disconnect }

    private sealed class Rig : IDisposable
    {
        private int _nextEnemyId = 9400;

        public Rig()
        {
            Runtime = new WorldSessionRuntime(WorldDefaults.StartupFloorSize, WaveIRuntimeKit.FarStart, Events);
            Host = new RuntimeAuthoritativeSessionHost(Runtime);
            Runtime.AttachRemoteSession(A, "Alice");
            Tick(10);
            Caster = WaveIRuntimeKit.Target(Runtime, A.Value);
            WaveIRuntimeKit.EnterCombat(Runtime, A);
            Events.Subscribe<DamageAppliedEvent>(damage => Hits.Add((Now, damage.Actor.Id)));
        }

        public SceneEventHub Events { get; } = new();

        public WorldSessionRuntime Runtime { get; }

        public RuntimeAuthoritativeSessionHost Host { get; }

        public IAuthoritativePlayerTarget Caster { get; }

        public ulong Now;

        public List<(ulong Tick, int Actor)> Hits { get; } = [];

        public EnemyActor AddEnemy(float distance)
        {
            Vector3 facing = new(Caster.Facing.X, 0f, Caster.Facing.Z);
            facing.Normalize();
            Vector3 position = Caster.EyePosition + (facing * distance) - new Vector3(0f, WolfDefinition.CombatAnchorHeight, 0f);
            EnemyCombatant combatant = new(() => position, Events, actorId: _nextEnemyId++, maxHealth: 1_000_000, attackDamage: 1, attackIntervalSeconds: 1f);
            EnemyActor enemy = new(combatant, position, aggroRange: 0f, attackRange: 0f, moveSpeed: 0f, displayName: "Wolf", level: 1);
            Runtime.Enemies.Add(enemy);
            return enemy;
        }

        public void MoveInFront(EnemyActor enemy)
        {
            Vector3 facing = new(Caster.Facing.X, 0f, Caster.Facing.Z);
            facing.Normalize();
            enemy.SetPosition(Caster.EyePosition + (facing * 1.5f) - new Vector3(0f, WolfDefinition.CombatAnchorHeight, 0f));
        }

        public void CastCleave()
            => Assert.True(Runtime.ProcessAuthoritativeAction(new PlayerActionMessage(A, 1, new SkillUseIntent(Cleave))).Accepted);

        public void Tick(int count = 1) => WaveIRuntimeKit.Tick(Runtime, ref Now, count);

        public void HostTick(params QueuedPlayerAction[] actions)
            => Host.AdvanceTick(++Now, SimulationClock.FixedDeltaSeconds, [], actions, PlayerSimulationTuning.AuthoritativeDefault);

        // The ends sent so far; exporting takes them.
        public IReadOnlyList<CastEndDelta> Ends() => Runtime.ExportServerSnapshotEnvelope().CastEnds ?? [];

        public void Dispose() => Host.Dispose();
    }

    // The age at which the cause strikes, and the age of the first tick whose strikes no longer fell. A death
    // or a mode switch between two ticks is met by the next one; leaving Combat mode before the window
    // counts only when the window opens.
    [Theory]
    [InlineData(Cause.Death, 5, 6)]
    [InlineData(Cause.Death, 10, 11)]
    [InlineData(Cause.Death, 20, 21)]
    [InlineData(Cause.LeftCombat, 5, 8)]
    [InlineData(Cause.LeftCombat, 10, 11)]
    [InlineData(Cause.LeftCombat, 20, 21)]
    [InlineData(Cause.Disconnect, 5, 0)]
    [InlineData(Cause.Disconnect, 10, 0)]
    [InlineData(Cause.Disconnect, 20, 0)]
    public void Cleave_Ends_And_Says_So(Cause cause, int age, int endAge)
    {
        using Rig rig = new();
        EnemyActor inArc = rig.AddEnemy(1.5f);
        EnemyActor late = rig.AddEnemy(30f);
        int casterId = rig.Caster.ActorId;
        ulong start = rig.Now;
        rig.CastCleave();
        rig.Tick(age);
        Assert.Empty(rig.Ends());

        switch (cause)
        {
            case Cause.Death:
                WaveIRuntimeKit.Kill(rig.Runtime, A.Value);
                break;
            case Cause.LeftCombat:
                rig.Runtime.SetAuthoritativeInteractionMode(PlayerInteractionMode.Building);
                break;
            default:
                rig.Runtime.DetachRemoteSession(A);
                break;
        }

        rig.MoveInFront(late);
        rig.Tick(40);

        (ulong Tick, int Actor)[] expected = age >= 8 ? [(start + 8, inArc.Combatant.Actor.Id)] : [];
        Assert.Equal(expected, rig.Hits.Where(hit => hit.Actor != casterId));
        IReadOnlyList<CastEndDelta> ends = rig.Ends();
        if (cause == Cause.Disconnect)
        {
            Assert.Empty(ends);
        }
        else
        {
            CastEndReason reason = cause == Cause.Death ? CastEndReason.Died : CastEndReason.LeftCombat;
            Assert.Equal(new CastEndDelta(casterId, start, start + (ulong)endAge, reason), Assert.Single(ends));
        }

        Assert.Null(rig.Runtime.CaptureRunningCasts());
    }

    [Fact]
    public void Cleave_That_Is_Over_Says_Nothing()
    {
        using Rig rig = new();
        rig.CastCleave();
        rig.Tick(31);

        WaveIRuntimeKit.Kill(rig.Runtime, A.Value);
        rig.Tick(2);

        Assert.Empty(rig.Ends());
    }

    // Killed by an action of the same tick, after the tick's strikes have fallen: the end names the next tick.
    [Fact]
    public void Cleave_Of_A_Caster_Killed_After_The_Strikes_Ends_With_The_Next_Tick()
    {
        using Rig rig = new();
        rig.Runtime.PvpEnabled = true;
        rig.Runtime.AttachRemoteSession(B, "Bob");
        rig.Tick(10);
        WaveIRuntimeKit.EnterCombat(rig.Runtime, B);
        WaveIRuntimeKit.EndProtection(rig.Runtime, A);
        WaveIRuntimeKit.EndProtection(rig.Runtime, B);
        IAuthoritativePlayerTarget killer = WaveIRuntimeKit.Target(rig.Runtime, B.Value);
        Vector3 facing = new(killer.Facing.X, 0f, killer.Facing.Z);
        facing.Normalize();
        rig.Caster.SetWorldPosition(killer.Position + (facing * 1.2f));
        rig.Caster.Combatant.Health.SetAuthoritativeState(1, rig.Caster.Combatant.Health.MaxHealth);
        ulong start = rig.Now;
        rig.CastCleave();
        rig.HostTick();
        Assert.Empty(rig.Ends());

        rig.HostTick(new QueuedPlayerAction(1, B, new PlayerActionMessage(B, 1, new CombatUseIntent(killer.EyePosition, killer.Facing))));

        Assert.False(rig.Caster.IsAlive);
        Assert.Equal(new CastEndDelta(rig.Caster.ActorId, start, rig.Now + 1, CastEndReason.Died), Assert.Single(rig.Ends()));
    }
}

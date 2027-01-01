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
// after the cast and closes 14 ticks after it; the cast runs until tick 30. Dash Strike and Leap Slam also
// stop their caster, unless the caster only left Combat mode after the take-off.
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

    public enum Phase { Hold, Travel, AfterStrike }

    // The ages at which the cause comes, between two ticks. The dash strikes from 5 to 21 as it travels, so its
    // enemy waits near the end of the way: nothing has hit it at age 10, and it has been hit by age 30.
    private static int AgeOf(string key, Phase phase) => (key, phase) switch
    {
        (CastRig.Dash, Phase.Hold) => 3,
        (CastRig.Dash, Phase.Travel) => 10,
        (CastRig.Dash, _) => 30,
        (_, Phase.Hold) => 5,
        (_, Phase.Travel) => 30,
        _ => 60
    };

    public static TheoryData<string, Cause, Phase, bool> EveryCause()
    {
        TheoryData<string, Cause, Phase, bool> data = [];
        foreach (string key in new[] { CastRig.Dash, CastRig.Leap })
        {
            foreach (Cause cause in Enum.GetValues<Cause>())
            {
                foreach (Phase phase in Enum.GetValues<Phase>())
                {
                    data.Add(key, cause, phase, false);
                    data.Add(key, cause, phase, true);
                }
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryCause))]
    public void Each_Cause_In_Each_Phase(string key, Cause cause, Phase phase, bool secondary)
    {
        using StrikeRig rig = new(A, B, secondary);
        // Just far enough from the end of the dash not to push the caster back from it.
        rig.Enemy(key == CastRig.Dash ? 5.5f : 4.5f, aside: key == CastRig.Dash ? 0.9f : 0f);
        PlayerSessionId session = rig.Caster;
        Player body = rig.Rig.Body(session);
        int actorId = rig.Rig.Target(session).ActorId;
        int age = AgeOf(key, phase);
        rig.Rig.Runtime.ExportServerSnapshotEnvelope();
        rig.Cast(key);
        rig.Until(age);
        Assert.Empty(rig.Rig.Runtime.ExportServerSnapshotEnvelope().CastEnds ?? []);

        PlayerCommandFrame[] commands = [];
        switch (cause)
        {
            case Cause.Death:
                WaveIRuntimeKit.Kill(rig.Rig.Runtime, session.Value);
                break;
            case Cause.LeftCombat:
                commands = [CastRig.Command(session, 50) with
                {
                    RequestedMode = new PlayerModeSwitchIntent(PlayerInteractionMode.Building)
                }];
                break;
            default:
                rig.Rig.Runtime.DetachRemoteSession(session);
                break;
        }

        Vector3 placeAtCause = cause == Cause.Disconnect ? default : body.GetWorldPosition();
        // Already paid; an end gives nothing back.
        int mana = cause == Cause.Disconnect ? 0 : rig.Rig.Target(session).Combatant.CurrentMana;
        rig.Rig.Tick(commands);
        if (cause != Cause.Disconnect)
        {
            Assert.InRange(rig.Rig.Target(session).Combatant.CurrentMana, cause == Cause.Death ? 0 : mana, mana + 1);
        }

        if (cause == Cause.Death && phase == Phase.Hold)
        {
            Assert.Equal(placeAtCause.X, body.GetWorldPosition().X, 0.05f);
        }

        IReadOnlyList<CastEndDelta> ends = rig.Rig.Runtime.ExportServerSnapshotEnvelope().CastEnds ?? [];

        if (cause == Cause.Disconnect)
        {
            Assert.Empty(ends);
        }
        else
        {
            CastEndReason reason = cause == Cause.Death ? CastEndReason.Died : CastEndReason.LeftCombat;
            Assert.Equal(new CastEndDelta(actorId, rig.Start, rig.Start + (ulong)age + 1, reason), Assert.Single(ends));
        }

        Assert.Null(rig.Rig.Runtime.CaptureRunningCasts());
        bool goesOn = cause == Cause.LeftCombat && phase == Phase.Travel;
        Assert.Equal(goesOn, body.BodyMotion.IsActive);
        if (cause != Cause.Disconnect)
        {
            Assert.Equal(goesOn, rig.Rig.Runtime.IsSeatLocked(session));
        }

        // An enemy that stood in the way of a strike still to come stays whole. The dash hit its enemy in travel.
        int expected = phase == Phase.AfterStrike ? 1 : 0;
        rig.Until(age + 60);
        Assert.Equal(expected, rig.Hits.Count);

        if (cause == Cause.Disconnect)
        {
            return;
        }

        Assert.False(body.BodyMotion.IsActive);
        float along = rig.Feet.X - body.GetWorldPosition().X;
        float way = key == CastRig.Dash ? 5f : 3f;
        if (cause == Cause.LeftCombat)
        {
            // Before the take-off it stands; on the way it goes on to its end.
            Assert.Equal(phase == Phase.Hold ? 0f : way, along, 0.05f);
        }
    }

    // The six that stand or walk: the age of the cause, and along of an enemy that the cast has hit by then and of one
    // that it would still hit. 0: there is none.
    public static TheoryData<string, Cause, int, float, float, bool> EveryCauseOfTheOthers()
    {
        TheoryData<string, Cause, int, float, float, bool> data = [];
        foreach ((string key, int age, float hit, float spared) in new[]
        {
            ("skill.whirlwind", 5, 0f, 2f), ("skill.whirlwind", 20, 2f, 0f),
            ("skill.ground-slam", 10, 0f, 4f), ("skill.ground-slam", 30, 2f, 6f),
            ("skill.multishot", 10, 0f, 3f), ("skill.multishot", 18, 3f, 12f),
            ("skill.falling-star", 10, 0f, 3f), ("skill.falling-star", 40, 0f, 3f),
            ("skill.frost-nova", 5, 0f, 2f), ("skill.frost-nova", 18, 2f, 4f),
            ("skill.war-cry", 5, 0f, 0f), ("skill.war-cry", 20, 0f, 0f)
        })
        {
            foreach (Cause cause in Enum.GetValues<Cause>())
            {
                data.Add(key, cause, age, hit, spared, false);
                data.Add(key, cause, age, hit, spared, true);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryCauseOfTheOthers))]
    public void Each_Cause_Ends_What_Is_Still_To_Come(
        string key, Cause cause, int age, float hit, float spared, bool secondary)
    {
        using StrikeRig rig = new(A, B, secondary);
        EnemyActor? struck = hit > 0f ? rig.Enemy(hit) : null;
        if (spared > 0f)
        {
            rig.Enemy(spared);
        }

        PlayerSessionId session = rig.Caster;
        int actorId = rig.Rig.Target(session).ActorId;
        rig.Rig.Runtime.ExportServerSnapshotEnvelope();
        rig.Cast(key);
        rig.Until(age);
        Assert.Empty(rig.Rig.Runtime.ExportServerSnapshotEnvelope().CastEnds ?? []);

        PlayerCommandFrame[] commands = [];
        switch (cause)
        {
            case Cause.Death:
                WaveIRuntimeKit.Kill(rig.Rig.Runtime, session.Value);
                break;
            case Cause.LeftCombat:
                commands = [CastRig.Command(session, 50) with
                {
                    RequestedMode = new PlayerModeSwitchIntent(PlayerInteractionMode.Building)
                }];
                break;
            default:
                rig.Rig.Runtime.DetachRemoteSession(session);
                break;
        }

        int mana = cause == Cause.Disconnect ? 0 : rig.Rig.Target(session).Combatant.CurrentMana;
        rig.Rig.Tick(commands);
        IReadOnlyList<CastEndDelta> ends = rig.Rig.Runtime.ExportServerSnapshotEnvelope().CastEnds ?? [];
        if (cause == Cause.Disconnect)
        {
            Assert.Empty(ends);
        }
        else
        {
            CastEndReason reason = cause == Cause.Death ? CastEndReason.Died : CastEndReason.LeftCombat;
            Assert.Equal(new CastEndDelta(actorId, rig.Start, rig.Start + (ulong)age + 1, reason), Assert.Single(ends));
            // No refund, and the cooldown runs on.
            Assert.InRange(rig.Rig.Target(session).Combatant.CurrentMana, cause == Cause.Death ? 0 : mana, mana + 1);
            Assert.False(rig.Rig.Seat(session).Cooldowns.IsReady(key, rig.Rig.Now));
            Assert.False(rig.Rig.Runtime.IsSeatLocked(session));
        }

        Assert.Null(rig.Rig.Runtime.CaptureRunningCasts());
        rig.Until(age + 70);
        Assert.Equal(struck == null ? [] : [StrikeRig.Id(struck)], rig.Hits.Select(one => one.Actor));

        // The caster can cast again.
        if (cause == Cause.Disconnect)
        {
            rig.Rig.Host.JoinSession(session.Value, "Again");
        }

        for (int i = 0; i < 2000 && !rig.Rig.Target(session).IsAlive; i++)
        {
            rig.Rig.Tick([]);
        }

        rig.Rig.Tick([CastRig.Command(session, 5000, combat: true)]);
        AuthoritativeActionResult again =
            Assert.Single(rig.Rig.Send(rig.Rig.Request(session, 900, CastRig.Dash)));
        Assert.True(again.Accepted, again.Rejection?.Reason);
    }

    // A caster who left Combat mode on the way still dies as one: the body falls where it is.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Way_That_Outlived_Its_Cast_Ends_With_Death(bool secondary)
    {
        using StrikeRig rig = new(A, B, secondary);
        PlayerSessionId session = rig.Caster;
        rig.Cast(CastRig.Leap);
        rig.Until(25);
        rig.Rig.Tick([CastRig.Command(session, 50) with
        {
            RequestedMode = new PlayerModeSwitchIntent(PlayerInteractionMode.Building)
        }]);
        Assert.True(rig.Rig.Body(session).BodyMotion.IsActive);

        WaveIRuntimeKit.Kill(rig.Rig.Runtime, session.Value);
        rig.Rig.Tick([]);

        Assert.False(rig.Rig.Body(session).BodyMotion.IsActive);
        Assert.False(rig.Rig.Runtime.IsSeatLocked(session));
    }

    // Both land side by side on tick 50, and the first name strikes first. The one with 1 health dies by it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Kill_By_Another_Cast_Ends_The_Victims(bool victimStrikesFirst)
    {
        using StrikeRig rig = new(A, B);
        rig.Rig.Runtime.PvpEnabled = true;
        WaveIRuntimeKit.EndProtection(rig.Rig.Runtime, A);
        WaveIRuntimeKit.EndProtection(rig.Rig.Runtime, B);
        IAuthoritativePlayerTarget first = rig.Rig.Target(A);
        IAuthoritativePlayerTarget second = rig.Rig.Target(B);
        second.SetWorldPosition(rig.Feet + new Vector3(0f, 0f, 1.2f));
        rig.Rig.Tick(10);
        IAuthoritativePlayerTarget victim = victimStrikesFirst ? first : second;
        IAuthoritativePlayerTarget other = victimStrikesFirst ? second : first;
        victim.Combatant.Health.SetAuthoritativeState(1, victim.Combatant.Health.MaxHealth);
        int otherHealth = other.Combatant.Health.CurrentHealth;
        ulong start = rig.Rig.Now + 1;
        Assert.Equal(2, rig.Rig.Send(rig.Rig.Request(B, 1, CastRig.Leap), rig.Rig.Request(A, 1, CastRig.Leap)).Count);
        rig.Rig.Tick(49);
        rig.Rig.Runtime.ExportServerSnapshotEnvelope();

        rig.Rig.Tick(1);

        Assert.False(victim.IsAlive);
        // Struck after the victim did: the end names the next tick. Before: this one, and no strike of theirs fell.
        CastEndDelta end = Assert.Single(rig.Rig.Runtime.ExportServerSnapshotEnvelope().CastEnds ?? []);
        Assert.Equal(
            new CastEndDelta(victim.ActorId, start, start + (victimStrikesFirst ? 51UL : 50UL), CastEndReason.Died), end);
        Assert.Equal(victimStrikesFirst, other.Combatant.Health.CurrentHealth < otherHealth);
        Assert.Single(rig.Rig.Runtime.CaptureRunningCasts()!);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Seat_That_Comes_Back_Starts_Empty(bool secondary)
    {
        using StrikeRig rig = new(A, B, secondary);
        PlayerSessionId session = rig.Caster;
        rig.Enemy(4.5f);
        rig.Cast(CastRig.Leap);
        rig.Until(3);
        Assert.Empty(rig.Rig.Send(rig.Rig.Request(session, 90, CastRig.Dash, startCommand: 60)));

        rig.Rig.Runtime.DetachRemoteSession(session);
        rig.Rig.Host.JoinSession(session.Value, "Again");

        Assert.False(rig.Rig.Runtime.IsSeatLocked(session));
        Assert.False(rig.Rig.Body(session).BodyMotion.IsActive);
        Assert.Null(rig.Rig.Runtime.CaptureRunningCasts());
        Assert.Empty(rig.Rig.Tick([CastRig.Command(session, 60, combat: true)]));
        rig.Until(70);
        Assert.Empty(rig.Hits);
    }
}

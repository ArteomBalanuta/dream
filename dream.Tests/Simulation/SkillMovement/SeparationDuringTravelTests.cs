using Dream.Multiplayer.Sessions;
using Dream.Simulation.Enemies;
using Dream.Simulation.Players;
using Dream.Simulation.Rules;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;
using OpenTK.Mathematics;
using Xunit;
using Vector3 = OpenTK.Mathematics.Vector3;
using static Dream.Tests.Simulation.SkillMovement.MotionRig;

namespace Dream.Tests.Simulation.SkillMovement;

public sealed class SeparationDuringTravelTests
{
    private static readonly PlayerSimulationTuning Tuning = PlayerSimulationTuning.AuthoritativeDefault;

    // The wolf shares the caster's place but for a step to the side, so the separation pushes at once.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Push_Does_Not_End_The_Hold(bool secondarySeat)
    {
        using Field field = new(secondarySeat);
        ulong first = field.NextSequence;
        field.Body.SkillMotion.Begin(new SkillMotionStart(Stand, first, Vector3.UnitX, default));
        Vector3 start = field.Body.GetWorldPosition();
        Vector3 wolf = field.AddWolf(start + new Vector3(0f, 0f, 0.5f));

        field.Tick();

        Assert.True(Across(field.Body.GetWorldPosition(), wolf) >= 0.949f);
        Assert.True(field.Body.SkillMotion.State.IsActive);
        Assert.True(field.Body.SkillMotion.HoldsMovementAt(first + 1));
    }

    [Fact]
    public void No_Push_While_Travelling()
    {
        using Field field = new(secondarySeat: false);
        Player body = field.Body;
        body.SkillMotion.Begin(new SkillMotionStart(Dash, field.NextSequence, Vector3.UnitX, default));
        Vector3 start = body.GetWorldPosition();
        field.AddWolf(start + new Vector3(1.5f, 0f, 0.1f));
        field.AddWolf(start + new Vector3(2.6f, 0f, -0.1f));
        field.AddWolf(start + new Vector3(3.7f, 0f, 0.1f));
        Vector3 last = field.AddWolf(start + new Vector3(5.3f, 0f, 0.1f));

        for (int step = 0; step <= 20; step++)
        {
            field.Tick();
            AssertAt(start + new Vector3(0.3125f * Math.Max(0, step - 5), 0f, 0f), body.GetWorldPosition());
        }

        // The landing tick: the way is over, and the wolf there pushes again.
        field.Tick();

        Assert.True(Across(body.GetWorldPosition(), last) >= 0.949f);
    }

    [Fact]
    public void A_Walking_Player_Is_Pushed_As_Before()
    {
        using Field field = new(secondarySeat: false);
        Vector3 wolf = field.AddWolf(field.Body.GetWorldPosition() + new Vector3(0f, 0f, 0.5f));

        field.Tick();

        Assert.True(Across(field.Body.GetWorldPosition(), wolf) >= 0.949f);
    }

    private static float Across(Vector3 a, Vector3 b) => (a.Xz - b.Xz).Length;

    // A runtime with one caster, on the primary or a secondary seat, and wolves that stand still.
    private sealed class Field : IDisposable
    {
        private static readonly PlayerSessionId First = new("first");
        private static readonly PlayerSessionId Second = new("second");

        private readonly WorldSessionRuntime _runtime =
            new(WorldDefaults.StartupFloorSize, new Vector3(20.5f, 1.5f, 20.5f), new SceneEventHub());

        private int _wolves;
        private ulong _tick;

        public Field(bool secondarySeat)
        {
            _runtime.WriteCheckpointOnDispose = false;
            _runtime.AttachRemoteSession(First, "First");
            if (secondarySeat)
            {
                _runtime.AttachRemoteSession(Second, "Second");
            }

            Body = secondarySeat ? Secondary(_runtime).PhysicsPlayer : _runtime.Player;
            _runtime.Enemies.Clear();
            for (int i = 0; i < 32; i++)
            {
                Tick();
            }

            _runtime.Enemies.Clear();
        }

        public Player Body { get; }

        public ulong NextSequence => _tick + 1;

        public Vector3 AddWolf(Vector3 near)
        {
            // The wolf's feet are the caster's.
            Vector3 position = near with { Y = near.Y - 0.5f };
            EnemyCombatant combatant = new(
                () => position,
                new SceneEventHub(),
                actorId: 2500 + _wolves++,
                maxHealth: 100,
                attackDamage: 1,
                attackIntervalSeconds: 1f);
            _runtime.Enemies.Add(new EnemyActor(
                combatant,
                position,
                aggroRange: 0f,
                attackRange: 0f,
                moveSpeed: 0f,
                displayName: "Wolf",
                level: 1,
                collisionRadius: WolfDefinition.CollisionRadius,
                collisionHeight: WolfDefinition.CollisionHeight));
            return position;
        }

        public void Tick()
        {
            _tick++;
            _runtime.AdvanceAuthoritativeTick(
                _tick,
                SimulationClock.FixedDeltaSeconds,
                PlayerCommandFrame.CreateIdle(First, _tick),
                Tuning);
        }

        public void Dispose() => _runtime.Dispose();

        private static RemoteSessionPlayerState Secondary(WorldSessionRuntime runtime)
        {
            var players = (Dictionary<PlayerSessionId, RemoteSessionPlayerState>)typeof(WorldSessionRuntime)
                .GetField(
                    "_secondaryRemotePlayers",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .GetValue(runtime)!;
            return players[Second];
        }
    }
}

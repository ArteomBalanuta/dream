using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;

namespace Dream.Tests.Simulation.Runtime;

// What a cast of one of the eight costs: everything once when it starts, nothing when it is refused.
public sealed class CastCostTests
{
    private static readonly PlayerSessionId A = new("cost-a");
    private static readonly PlayerSessionId B = new("cost-b");

    public static TheoryData<CastRefusal, string> EveryRefusal()
    {
        TheoryData<CastRefusal, string> data = [];
        foreach (string key in new[]
        {
            "skill.whirlwind", "skill.leap-slam", "skill.ground-slam", "skill.dash-strike",
            "skill.multishot", "skill.falling-star", "skill.frost-nova", "skill.war-cry"
        })
        {
            foreach (CastRefusal refusal in new[]
            {
                CastRefusal.Dead, CastRefusal.NotInCombat, CastRefusal.BadAim, CastRefusal.StillCasting,
                CastRefusal.OnCooldown, CastRefusal.NotEnoughMana
            })
            {
                data.Add(refusal, key);
            }
        }

        // Only a skill that names a place can be out of range, and only one that moves the body cares about
        // flying. What else a leap can meet comes with its route.
        data.Add(CastRefusal.OutOfRange, "skill.leap-slam");
        data.Add(CastRefusal.OutOfRange, "skill.falling-star");
        data.Add(CastRefusal.Flying, "skill.leap-slam");
        data.Add(CastRefusal.Flying, "skill.dash-strike");
        return data;
    }

    private static int ManaCost(string key) => key switch
    {
        "skill.dash-strike" => 10,
        "skill.falling-star" => 25,
        "skill.frost-nova" or "skill.war-cry" => 20,
        _ => 15
    };

    [Theory]
    [MemberData(nameof(EveryRefusal))]
    public void A_Refusal_Costs_Nothing(CastRefusal refusal, string key)
    {
        using CastRig rig = new(A, B);
        IAuthoritativePlayerTarget target = rig.Target(A);
        ulong sequence = 1;
        PlayerActionMessage request = rig.Request(A, sequence, key);
        SkillUseIntent intent = (SkillUseIntent)request.Payload;
        switch (refusal)
        {
            case CastRefusal.Dead:
                WaveIRuntimeKit.Kill(rig.Runtime, A.Value);
                break;
            case CastRefusal.NotInCombat:
                // By a command: the seat repeats its last one, mode and all.
                rig.Tick([CastRig.Command(A, 5) with
                {
                    RequestedMode = new PlayerModeSwitchIntent(PlayerInteractionMode.Building)
                }]);
                break;
            case CastRefusal.BadAim:
                // A skill along no direction, one with a place to no place.
                intent = key is CastRig.Leap or CastRig.Star
                    ? intent with { AimPoint = null }
                    : intent with { AimDirection = new Vector3(float.NaN, 0f, 0f) };
                break;
            case CastRefusal.StillCasting:
                string other = key == CastRig.Dash ? CastRig.Leap : CastRig.Dash;
                Assert.True(Assert.Single(rig.Send(rig.Request(A, sequence++, other))).Accepted);
                break;
            case CastRefusal.OnCooldown:
                Assert.True(Assert.Single(rig.Send(rig.Request(A, sequence++, key))).Accepted);
                rig.Tick(60);
                break;
            case CastRefusal.NotEnoughMana:
                target.Combatant.SetMana(ManaCost(key) - 1);
                break;
            case CastRefusal.OutOfRange:
                intent = intent with { AimPoint = intent.AimPoint + new Vector3(-14f, 0f, 0f) };
                break;
            case CastRefusal.Flying:
                rig.Tick([CastRig.Command(A, 5, move: new PlayerMoveIntent(0f, 0f, ToggleNoclipPressed: true))]);
                break;
        }

        ConnectedPlayer seat = rig.Seat(A);
        ulong protectedThrough = seat.ProtectedThroughTick;
        bool ready = seat.Cooldowns.IsReady(key, rig.Now + 1);
        rig.Casts();
        int mana = target.Combatant.CurrentMana;

        // No gameplay step, so that no mana comes back in the tick that is looked at.
        AuthoritativeActionResult result = Assert.Single(rig.Host.AdvanceTick(
            rig.Now + 1,
            SimulationClock.FixedDeltaSeconds,
            [],
            [new QueuedPlayerAction(1000, A, new PlayerActionMessage(A, sequence, intent))],
            PlayerSimulationTuning.AuthoritativeDefault,
            allowGameplaySimulation: false));

        Assert.False(result.Accepted);
        Assert.Equal(CastChecks.Say(refusal), result.Rejection?.Reason);
        Assert.Equal(mana, target.Combatant.CurrentMana);
        Assert.Equal(ready, seat.Cooldowns.IsReady(key, rig.Now + 1));
        Assert.Equal(protectedThrough, seat.ProtectedThroughTick);
        Assert.Empty(rig.Casts());
    }

    // Each beside an accepted cast just inside the limit, or without what stands in the way.
    [Theory]
    [InlineData(CastRefusal.OutOfRange)]
    [InlineData(CastRefusal.NoGround)]
    [InlineData(CastRefusal.NoSight)]
    [InlineData(CastRefusal.NotOpenAbove)]
    public void Falling_Star_Names_What_Is_Wrong_With_The_Place(CastRefusal refusal)
    {
        using CastRig rig = new(A, B);
        IAuthoritativePlayerTarget target = rig.Target(A);
        Vector3 body = rig.Body(A).GetWorldPosition();
        Vector3 feet = body - new Vector3(0f, 0.5f, 0f);
        Vector3 inside = feet + new Vector3(-8f, 0f, 0f);
        Vector3 wrong = inside;
        switch (refusal)
        {
            case CastRefusal.OutOfRange:
                inside = feet + new Vector3(-16.2f, 0f, 0f);
                wrong = feet + new Vector3(-16.3f, 0f, 0f);
                break;
            case CastRefusal.NoGround:
                wrong = inside + new Vector3(0f, 2.5f, 0f);
                break;
        }

        int mana = target.Combatant.CurrentMana;
        ulong sequence = 0;
        AuthoritativeActionResult Call(Vector3 point)
            => Assert.Single(rig.Send(new PlayerActionMessage(
                A, ++sequence, new SkillUseIntent("skill.falling-star", AimPoint: point))));

        Cube? block = null;
        if (refusal is CastRefusal.NoSight or CastRefusal.NotOpenAbove)
        {
            Vector3 at = refusal == CastRefusal.NoSight
                ? new Vector3(body.X - 4f, body.Y, body.Z)
                : inside + new Vector3(0f, 4f, 0f);
            block = rig.Runtime.Map.TryAddCube(at, isStatic: true, withPhysics: false);
            Assert.NotNull(block);
        }

        AuthoritativeActionResult refused = Call(wrong);

        Assert.Equal(CastChecks.Say(refusal), refused.Rejection?.Reason);
        Assert.Equal(mana, target.Combatant.CurrentMana);
        Assert.True(rig.Seat(A).Cooldowns.IsReady("skill.falling-star", rig.Now));
        Assert.Empty(rig.Casts());

        if (block != null)
        {
            Assert.True(rig.Runtime.Map.RemoveCube(block));
        }

        AuthoritativeActionResult accepted = Call(inside);
        Assert.True(accepted.Accepted, accepted.Rejection?.Reason);
    }

    [Theory]
    [InlineData("skill.whirlwind", 15, 384)]
    [InlineData("skill.leap-slam", 15, 512)]
    [InlineData("skill.ground-slam", 15, 384)]
    [InlineData("skill.dash-strike", 10, 320)]
    [InlineData("skill.multishot", 15, 256)]
    [InlineData("skill.falling-star", 25, 768)]
    [InlineData("skill.frost-nova", 20, 512)]
    [InlineData("skill.war-cry", 20, 1280)]
    public void An_Accepted_Cast_Pays_Once(string key, int cost, int cooldown)
    {
        using CastRig rig = new(A, B);
        IAuthoritativePlayerTarget target = rig.Target(A);
        ConnectedPlayer seat = rig.Seat(A);
        Assert.True(seat.ProtectedThroughTick > 0);
        int mana = target.Combatant.CurrentMana;
        Vector3 eye = target.EyePosition;
        PlayerActionMessage request = rig.Request(A, 1, key, startCommand: 5);
        Vector3? aimed = ((SkillUseIntent)request.Payload).AimPoint;
        ulong start = rig.Now + 1;

        AuthoritativeActionResult result = Assert.Single(rig.Host.AdvanceTick(
            start,
            SimulationClock.FixedDeltaSeconds,
            [CastRig.Command(A, 5)],
            [new QueuedPlayerAction(1000, A, request)],
            PlayerSimulationTuning.AuthoritativeDefault,
            allowGameplaySimulation: false));

        Assert.True(result.Accepted, result.Rejection?.Reason);
        Assert.Equal(start, result.ServerTick);
        Assert.Equal(new AbilityUsedResult(key, 0, 0, 0), result.Payload);
        Assert.Equal(mana - cost, target.Combatant.CurrentMana);
        Assert.False(seat.Cooldowns.IsReady(key, start + (ulong)cooldown - 1));
        Assert.True(seat.Cooldowns.IsReady(key, start + (ulong)cooldown));
        Assert.Equal(0UL, seat.ProtectedThroughTick);

        CastEventDelta cast = Assert.Single(rig.Casts());
        Assert.Equal((key, start, target.ActorId), (cast.SkillKey, cast.StartTick, cast.ActorId));
        Assert.Equal(eye.X, cast.Origin.X, 0.001f);
        Assert.Equal(eye.Y, cast.Origin.Y, 0.001f);
        Assert.Equal(new Vector3(-1f, 0f, 0f), cast.Direction);
        if (aimed is Vector3 point)
        {
            Assert.Equal(point.X, cast.Target!.Value.X, 0.001f);
            Assert.Equal(point.Y, cast.Target.Value.Y, 0.001f);
            Assert.Equal(point.Z, cast.Target.Value.Z, 0.001f);
        }
        else
        {
            Assert.Null(cast.Target);
        }
    }
}

using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;

namespace Dream.Tests.Simulation.Runtime;

// What a cast of Dash Strike or Leap Slam costs: everything once when it starts, nothing when it is refused.
public sealed class CastCostTests
{
    private static readonly PlayerSessionId A = new("cost-a");
    private static readonly PlayerSessionId B = new("cost-b");

    [Theory]
    [InlineData(CastRefusal.Dead, CastRig.Dash)]
    [InlineData(CastRefusal.Dead, CastRig.Leap)]
    [InlineData(CastRefusal.NotInCombat, CastRig.Dash)]
    [InlineData(CastRefusal.NotInCombat, CastRig.Leap)]
    [InlineData(CastRefusal.BadAim, CastRig.Dash)]
    [InlineData(CastRefusal.BadAim, CastRig.Leap)]
    [InlineData(CastRefusal.StillCasting, CastRig.Dash)]
    [InlineData(CastRefusal.StillCasting, CastRig.Leap)]
    [InlineData(CastRefusal.OnCooldown, CastRig.Dash)]
    [InlineData(CastRefusal.OnCooldown, CastRig.Leap)]
    [InlineData(CastRefusal.NotEnoughMana, CastRig.Dash)]
    [InlineData(CastRefusal.NotEnoughMana, CastRig.Leap)]
    [InlineData(CastRefusal.OutOfRange, CastRig.Leap)]
    [InlineData(CastRefusal.Flying, CastRig.Dash)]
    [InlineData(CastRefusal.Flying, CastRig.Leap)]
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
                // A dash along no direction, a leap to no place.
                intent = key == CastRig.Dash
                    ? intent with { AimDirection = new Vector3(float.NaN, 0f, 0f) }
                    : intent with { AimPoint = null };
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
                target.Combatant.SetMana(9);
                break;
            case CastRefusal.OutOfRange:
                intent = intent with { AimPoint = intent.AimPoint + new Vector3(-9f, 0f, 0f) };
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

    [Theory]
    [InlineData(CastRig.Dash, 10, 320)]
    [InlineData(CastRig.Leap, 15, 512)]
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

using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;

namespace Dream.Tests.Simulation.Runtime;

// On which tick a cast strikes, and how long it bars attacks and other skills.
public sealed class CastTimingTests
{
    private const string Cleave = "skill.cleave";
    private const string Bolt = "skill.bolt";
    private const string Mend = "skill.mend";
    private const string SkillLocked = "Skill rejected: still casting.";
    private const string AttackLocked = "Attack rejected: still casting.";
    private static readonly PlayerSessionId A = new("timing-a");
    private static readonly PlayerSessionId B = new("timing-b");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_Landing_Strikes_On_Its_Tick(bool secondary)
    {
        using StrikeRig rig = new(A, B, secondary);
        EnemyActor wolf = rig.Enemy(4.5f);

        rig.Cast(CastRig.Leap);
        rig.Until(49);
        Assert.Empty(rig.Hits);
        rig.Until(75);

        Assert.Equal([(50, StrikeRig.Id(wolf))], rig.Hits);
    }

    [Fact]
    public void A_Changed_Mark_Moves_The_Hit()
    {
        using StrikeRig rig = new(A, B);
        EnemyActor wolf = rig.Enemy(4.5f);
        Assert.True(ContentCatalog.Shipped.TryGetSkill(CastRig.Leap, out SkillDefinition? shipped));
        SkillDefinition quick = shipped! with
        {
            Timing = SkillTiming.Create(
                SkillKind.LeapStrike,
                [
                    new SkillMark(SkillMarkKind.Depart, 10),
                    new SkillMark(SkillMarkKind.HoldBegin, 16),
                    new SkillMark(SkillMarkKind.HoldEnd, 30),
                    new SkillMark(SkillMarkKind.Arrive, 40),
                    new SkillMark(SkillMarkKind.End, 60)
                ],
                lockTicks: 40,
                range: 7f)
        };
        PlayerActionMessage request = rig.Rig.Request(A, 1, CastRig.Leap);

        // Between two ticks: the next one is step 0 of the motion, and age 1 of the cast.
        AuthoritativeActionResult result = rig.Rig.Runtime.StartCast(
            request, quick, rig.Rig.Seat(A), rig.Rig.Seat(A).LastAcceptedCommandSequence ?? 0);
        Assert.True(result.Accepted, result.Rejection?.Reason);
        rig.Until(39);
        Assert.Empty(rig.Hits);
        rig.Until(60);

        Assert.Equal([(40, StrikeRig.Id(wolf))], rig.Hits);
    }

    // The attack button held from the tick of the start triggers nothing up to the lock's last age, and at once on
    // the tick after.
    [Theory]
    [InlineData(CastRig.Dash, 21, false)]
    [InlineData(CastRig.Dash, 21, true)]
    [InlineData(CastRig.Leap, 50, false)]
    [InlineData(CastRig.Leap, 50, true)]
    public void A_Held_Attack_Waits_For_The_Lock(string key, int locked, bool secondary)
    {
        using CastRig rig = new(A, B);
        PlayerSessionId caster = secondary ? B : A;
        PlayerActionMessage request = rig.Request(caster, 1, key);
        ulong command = 1;

        AuthoritativeActionResult started =
            Assert.Single(rig.Tick([CastRig.Command(caster, ++command, use: true)], request));
        Assert.True(started.Accepted, started.Rejection?.Reason);
        for (int age = 1; age <= locked; age++)
        {
            Assert.Empty(rig.Tick([CastRig.Command(caster, ++command, use: true)]));
        }

        AuthoritativeActionResult first = Assert.Single(rig.Tick([CastRig.Command(caster, ++command, use: true)]));
        Assert.True(first.Accepted, first.Rejection?.Reason);
        Assert.Equal(command, first.ActionSequence);
    }

    [Theory]
    [InlineData(CastRig.Dash, 21, false)]
    [InlineData(CastRig.Dash, 21, true)]
    [InlineData(CastRig.Leap, 50, false)]
    [InlineData(CastRig.Leap, 50, true)]
    public void The_Lock_Includes_Its_Tick(string key, int locked, bool secondary)
    {
        using CastRig rig = new(A, B);
        PlayerSessionId caster = secondary ? B : A;
        IAuthoritativePlayerTarget target = rig.Target(caster);
        InventorySlot(rig, caster, out int slot, out long potion);
        ulong sequence = 0;
        AuthoritativeActionResult Act(IPlayerActionPayload payload)
            => Assert.Single(rig.Send(new PlayerActionMessage(caster, ++sequence, payload)));

        AuthoritativeActionResult started = Assert.Single(rig.Send(rig.Request(caster, ++sequence, key)));
        Assert.True(started.Accepted, started.Rejection?.Reason);
        rig.Tick(locked - 5);
        target.Combatant.Health.ApplyDamage(20);
        CombatUseIntent attack = new(target.EyePosition, target.Facing);

        // Ages locked - 4 to locked.
        Assert.Equal(AttackLocked, Act(attack).Rejection?.Reason);
        Assert.Equal(SkillLocked, Act(new SkillUseIntent(Bolt)).Rejection?.Reason);
        AuthoritativeActionResult mend = Act(new SkillUseIntent(Mend));
        Assert.True(mend.Accepted, mend.Rejection?.Reason);
        target.Combatant.Health.ApplyDamage(20);
        AuthoritativeActionResult drunk = Act(new ItemUseIntent(slot, potion));
        Assert.True(drunk.Accepted, drunk.Rejection?.Reason);
        int mana = target.Combatant.CurrentMana;
        Assert.Equal(SkillLocked, Act(new SkillUseIntent(Cleave)).Rejection?.Reason);
        Assert.InRange(target.Combatant.CurrentMana, mana, mana + 1);

        // Age locked + 1.
        AuthoritativeActionResult cleave = Act(new SkillUseIntent(Cleave));
        Assert.True(cleave.Accepted, cleave.Rejection?.Reason);
        AuthoritativeActionResult swing = Act(attack);
        Assert.True(swing.Accepted, swing.Rejection?.Reason);
    }

    private static void InventorySlot(CastRig rig, PlayerSessionId session, out int slot, out long instance)
    {
        var potion = rig.Runtime.TryCaptureInventorySnapshot(session)!.Value.Slots
            .First(candidate => candidate.Item?.ItemKind == "potion.health");
        slot = potion.SlotIndex;
        instance = potion.Item!.Value.ItemInstanceId;
    }

    // Cleave itself bars nothing.
    [Fact]
    public void A_Cleave_Does_Not_Lock()
    {
        using CastRig rig = new(A, B);
        Assert.True(Assert.Single(rig.Send(new PlayerActionMessage(A, 1, new SkillUseIntent(Cleave)))).Accepted);

        AuthoritativeActionResult dash = Assert.Single(rig.Send(rig.Request(A, 2)));

        Assert.True(dash.Accepted, dash.Rejection?.Reason);
    }
}

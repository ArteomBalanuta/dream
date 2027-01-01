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

    // Along and aside of three places: covered at the first striking age, and reached only on the last one or
    // after it. first is the age at which the area first covers the first place.
    [Theory]
    [InlineData("skill.whirlwind", 10, 30, 2f, 0f, -2f, 0f)]
    [InlineData("skill.leap-slam", 50, 50, 3f, 1f, 3f, -1f)]
    [InlineData("skill.ground-slam", 20, 44, 1f, 0f, 7.8f, 0f)]
    [InlineData("skill.dash-strike", 5, 21, 0.7f, 0.7f, 5.8f, 0f)]
    [InlineData("skill.multishot", 15, 22, 1.2f, 0f, 13.5f, 0f)]
    [InlineData("skill.falling-star", 56, 56, 3f, 1f, 3f, -1f)]
    [InlineData("skill.frost-nova", 18, 22, 2f, 0f, -4.8f, 0f)]
    public void Each_Skill_Strikes_Only_In_Its_Window(
        string key, int first, int last, float along, float aside, float lateAlong, float lateAside)
    {
        using StrikeRig rig = new(A, B);
        EnemyActor early = rig.Enemy(along, aside);
        // The two that are still to be moved in wait far aside.
        EnemyActor onTheLast = rig.Enemy(0f, 20f);
        EnemyActor after = rig.Enemy(0f, -20f);

        rig.Cast(key);
        rig.Until(first - 1);
        Assert.Empty(rig.Hits);
        // A skill with one striking age has the second enemy there for it.
        bool once = first == last;
        if (once)
        {
            rig.Move(onTheLast, lateAlong, lateAside);
        }

        rig.Until(first);
        Assert.Equal(
            once ? [(first, StrikeRig.Id(early)), (first, StrikeRig.Id(onTheLast))] : [(first, StrikeRig.Id(early))],
            rig.Hits.OrderBy(hit => hit.Actor));
        if (!once)
        {
            rig.Until(last - 1);
            rig.Move(onTheLast, lateAlong, lateAside);
        }

        rig.Until(last);
        rig.Move(after, lateAlong, lateAside);
        rig.Until(80);

        Assert.Equal([last], rig.Hits.Where(hit => hit.Actor == StrikeRig.Id(onTheLast)).Select(hit => hit.Age));
        Assert.DoesNotContain(rig.Hits, hit => hit.Actor == StrikeRig.Id(after));
        Assert.All(rig.Hits, hit => Assert.InRange(hit.Age, first, last));
    }

    [Fact]
    public void Whirlwind_Does_Not_Strike_Between_Its_Turns()
    {
        using StrikeRig rig = new(A, B);
        EnemyActor wolf = rig.Enemy(0f, 20f);
        rig.Cast("skill.whirlwind");
        rig.Until(10);
        rig.Move(wolf, 2f);
        rig.Until(29);
        Assert.Empty(rig.Hits);
        rig.Move(wolf, 0f, 20f);
        rig.Until(30);
        rig.Move(wolf, 2f);
        rig.Until(80);

        Assert.Empty(rig.Hits);
    }

    // The definition of a skill with other marks, handed to the start.
    private static SkillDefinition Marked(string key, int lockTicks, params (SkillMarkKind Kind, int Tick)[] marks)
    {
        Assert.True(ContentCatalog.Shipped.TryGetSkill(key, out SkillDefinition? shipped));
        return shipped! with
        {
            Timing = SkillTiming.Create(
                shipped.Kind, [.. marks.Select(mark => new SkillMark(mark.Kind, mark.Tick))], lockTicks, shipped.Range)
        };
    }

    public static TheoryData<string> Moved => new()
    {
        "skill.whirlwind", "skill.leap-slam", "skill.ground-slam", "skill.dash-strike",
        "skill.multishot", "skill.falling-star", "skill.frost-nova"
    };

    [Theory]
    [MemberData(nameof(Moved))]
    public void A_Changed_Mark_Moves_The_Hit(string key)
    {
        (SkillDefinition changed, float along, float aside, int[] ages) = key switch
        {
            "skill.whirlwind" => (Marked(key, 40,
                (SkillMarkKind.Strike, 12), (SkillMarkKind.Strike, 26), (SkillMarkKind.End, 50)),
                2f, 0f, new[] { 12, 26 }),
            "skill.leap-slam" => (Marked(key, 40,
                (SkillMarkKind.Depart, 10), (SkillMarkKind.HoldBegin, 16), (SkillMarkKind.HoldEnd, 30),
                (SkillMarkKind.Arrive, 40), (SkillMarkKind.End, 60)), 4.5f, 0f, new[] { 40 }),
            "skill.ground-slam" => (Marked(key, 12,
                (SkillMarkKind.Strike, 12), (SkillMarkKind.WaveEnd, 30), (SkillMarkKind.End, 40)),
                1f, 0f, new[] { 12 }),
            "skill.dash-strike" => (Marked(key, 31,
                (SkillMarkKind.Depart, 15), (SkillMarkKind.HoldBegin, 19), (SkillMarkKind.HoldEnd, 21),
                (SkillMarkKind.Arrive, 31), (SkillMarkKind.End, 50)), 0.7f, 0.7f, new[] { 15 }),
            "skill.multishot" => (Marked(key, 6,
                (SkillMarkKind.Release, 6), (SkillMarkKind.End, 30)), 1.2f, 0f, new[] { 7 }),
            "skill.falling-star" => (Marked(key, 10,
                (SkillMarkKind.Release, 10), (SkillMarkKind.Impact, 20), (SkillMarkKind.End, 30)),
                3f, 1f, new[] { 20 }),
            _ => (Marked(key, 6,
                (SkillMarkKind.Strike, 6), (SkillMarkKind.RingFull, 10), (SkillMarkKind.End, 30)),
                0.5f, 0f, new[] { 7 })
        };
        using StrikeRig rig = new(A, B);
        EnemyActor wolf = rig.Enemy(along, aside);
        PlayerActionMessage request = rig.Rig.Request(A, 1, key);

        // Between two ticks: the next one is step 0 of the motion, and age 1 of the cast.
        AuthoritativeActionResult result = rig.Rig.Runtime.StartCast(
            request, changed, rig.Rig.Seat(A), rig.Rig.Seat(A).LastAcceptedCommandSequence ?? 0);
        Assert.True(result.Accepted, result.Rejection?.Reason);
        rig.Until(ages[0] - 1);
        Assert.Empty(rig.Hits);
        rig.Until(80);

        Assert.Equal(ages.Select(age => (age, StrikeRig.Id(wolf))), rig.Hits);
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

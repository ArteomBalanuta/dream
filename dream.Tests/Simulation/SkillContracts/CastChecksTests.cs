using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Content;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;
using Dream.Tests.Simulation.Runtime;
using Dream.Tests.Utilities;
using Xunit;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Tests.Simulation.SkillContracts;

public sealed class CastChecksTests
{
    private const string Cleave = "skill.cleave";
    private const string Bolt = "skill.bolt";
    private const string Mend = "skill.mend";
    private const string Whirlwind = "skill.whirlwind";
    private const string LeapSlam = "skill.leap-slam";
    private const string FallingStar = "skill.falling-star";

    private static readonly Vector3 Body = new(10.5f, 1.5f, 10.5f);
    private static readonly Vector3 Eye = new(10.5f, 1.85f, 10.5f);
    private static readonly Vector3 Ahead = new(18.5f, 1f, 10.5f);

    private static SkillDefinition Skill(string key)
    {
        Assert.True(ContentCatalog.Shipped.TryGetSkill(key, out SkillDefinition skill));
        return skill;
    }

    // Everything in order for the skill: alive, in Combat mode, free, ready, with mana and hurt. Facing +X.
    private static CastFacts Ready(string key) => new(
        Skill(key), IsAlive: true, InCombatMode: true, Locked: false, CooldownReady: true,
        CurrentMana: 100, FullHealth: false, Body, Eye, Facing: Vector3.UnitX);

    private static CastRefusal Check(CastFacts facts, Vector3? direction = null, Vector3? target = null)
    {
        CastRefusal refusal = CastChecks.Check(facts, new CastAim(direction, target), out Vector3 cast);
        if (refusal != CastRefusal.None)
        {
            Assert.Equal(Vector3.Zero, cast);
        }

        return refusal;
    }

    private static Vector3 Accepted(CastFacts facts, Vector3? direction = null, Vector3? target = null)
    {
        Assert.Equal(CastRefusal.None, CastChecks.Check(facts, new CastAim(direction, target), out Vector3 cast));
        return cast;
    }

    private static void AssertNear(Vector3 expected, Vector3 actual)
    {
        Assert.Equal(expected.X, actual.X, 4);
        Assert.Equal(expected.Y, actual.Y, 4);
        Assert.Equal(expected.Z, actual.Z, 4);
    }

    // A flat map of 40 x 16 x 40 with its floor's top at 1, and blocks in the given cells.
    private static Map Flat(params (int X, int Y, int Z)[] blocks)
    {
        Map map = new(physics: null, generateStartupTerrain: false, width: 40, height: 16, depth: 40, headless: true);
        foreach ((int x, int y, int z) in blocks)
        {
            Assert.True(map.AddCube(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f), withPhysics: false));
        }

        return map;
    }

    private static void AssertPlace(Map map, Vector3 target, Vector3 expected, Vector3? body = null, Vector3? eye = null)
    {
        CastRefusal refusal = CastChecks.CheckStarPlace(
            Skill(FallingStar), map, body ?? Body, eye ?? Eye, target, out Vector3 place);

        Assert.Equal(CastRefusal.None, refusal);
        AssertNear(expected, place);
    }

    private static void AssertRefused(
        CastRefusal expected, Map map, Vector3 target, Vector3? body = null, Vector3? eye = null)
    {
        CastRefusal refusal = CastChecks.CheckStarPlace(
            Skill(FallingStar), map, body ?? Body, eye ?? Eye, target, out Vector3 place);

        Assert.Equal(expected, refusal);
        Assert.Equal(Vector3.Zero, place);
    }

    [Fact]
    public void Each_Refusal_Alone()
    {
        Assert.Equal(CastRefusal.None, Check(Ready(Cleave)));
        Assert.Equal(CastRefusal.UnknownSkill, Check(Ready(Cleave) with { Skill = null }));
        Assert.Equal(CastRefusal.Dead, Check(Ready(Cleave) with { IsAlive = false }));
        Assert.Equal(CastRefusal.NotInCombat, Check(Ready(Cleave) with { InCombatMode = false }));
        Assert.Equal(CastRefusal.BadAim, Check(Ready(Cleave), direction: Vector3.Zero));
        Assert.Equal(CastRefusal.StillCasting, Check(Ready(Cleave) with { Locked = true }));
        Assert.Equal(CastRefusal.OnCooldown, Check(Ready(Cleave) with { CooldownReady = false }));
        Assert.Equal(CastRefusal.FullHealth, Check(Ready(Mend) with { FullHealth = true }));
        Assert.Equal(CastRefusal.NotEnoughMana, Check(Ready(Cleave) with { CurrentMana = 4 }));
        Assert.Equal(CastRefusal.None, Check(Ready(Cleave) with { CurrentMana = 5 }));

        // Full health refuses only a heal.
        Assert.Equal(CastRefusal.None, Check(Ready(Cleave) with { FullHealth = true }));
        Assert.Equal(CastRefusal.None, Check(Ready(Whirlwind) with { FullHealth = true }));
    }

    [Fact]
    public void The_Earlier_Reason_Wins()
    {
        CastFacts cleave = Ready(Cleave);
        CastFacts mend = Ready(Mend);

        Assert.Equal(CastRefusal.UnknownSkill, Check(cleave with { Skill = null, IsAlive = false }));
        Assert.Equal(CastRefusal.Dead, Check(cleave with { IsAlive = false, InCombatMode = false }));
        Assert.Equal(CastRefusal.NotInCombat, Check(cleave with { InCombatMode = false }, direction: Vector3.Zero));
        Assert.Equal(CastRefusal.BadAim, Check(cleave with { Locked = true }, direction: Vector3.Zero));
        Assert.Equal(CastRefusal.StillCasting, Check(cleave with { Locked = true, CooldownReady = false }));
        Assert.Equal(CastRefusal.OnCooldown, Check(mend with { CooldownReady = false, FullHealth = true }));
        Assert.Equal(CastRefusal.FullHealth, Check(mend with { FullHealth = true, CurrentMana = 0 }));
        Assert.Equal(CastRefusal.Dead, Check(cleave with { IsAlive = false, CooldownReady = false, CurrentMana = 0 }));
    }

    [Fact]
    public void Mend_Needs_Neither_Combat_Mode_Nor_A_Free_Body()
    {
        Assert.Equal(CastRefusal.None, Check(Ready(Mend) with { InCombatMode = false, Locked = true }));
        Assert.Equal(CastRefusal.Dead, Check(Ready(Mend) with { IsAlive = false }));
        Assert.Equal(CastRefusal.BadAim, Check(Ready(Mend), direction: Vector3.Zero));
        Assert.Equal(CastRefusal.NotInCombat, Check(Ready(Bolt) with { InCombatMode = false }));
    }

    [Fact]
    public void The_Direction_To_Cast_In()
    {
        Vector3 tilted = new(3f, 4f, 0f);
        Vector3 up = new(0f, 1f, 0f);

        // The old three get theirs back as it is.
        foreach (string key in new[] { Cleave, Bolt, Mend })
        {
            Assert.Equal(tilted, Accepted(Ready(key), direction: tilted));
            Assert.Equal(up, Accepted(Ready(key), direction: up));
            Assert.Equal(tilted, Accepted(Ready(key) with { Facing = tilted }));
            Assert.Equal(Vector3.Zero, Accepted(Ready(key) with { Facing = Vector3.Zero }));
        }

        // The eight get it flat, with length 1.
        AssertNear(Vector3.UnitX, Accepted(Ready(Whirlwind), direction: tilted));
        AssertNear(Vector3.UnitZ, Accepted(Ready(Whirlwind), direction: new Vector3(0f, -5f, 2f)));
        AssertNear(Vector3.UnitX, Accepted(Ready(Whirlwind), direction: new Vector3(1f, 1e30f, 0f)));
        AssertNear(Vector3.UnitX, Accepted(Ready(Whirlwind) with { Facing = tilted }));

        // Towards the target, whatever direction comes with it.
        AssertNear(Vector3.UnitZ, Accepted(Ready(LeapSlam), target: new Vector3(10.5f, 1f, 16f)));
        AssertNear(-Vector3.UnitX, Accepted(Ready(FallingStar), direction: Vector3.UnitZ, target: new Vector3(2f, 3f, 10.5f)));
        AssertNear(Vector3.UnitZ, Accepted(Ready(LeapSlam), direction: new Vector3(float.NaN, 0f, 0f), target: new Vector3(10.5f, 1f, 16f)));

        // On the body: the facing.
        AssertNear(Vector3.UnitX, Accepted(Ready(LeapSlam), target: new Vector3(10.505f, 1f, 10.5f)));
        AssertNear(Vector3.UnitX, Accepted(Ready(FallingStar) with { Facing = tilted }, target: Body));

        // A target means nothing to the others, and a facing nothing when a direction or a target says where.
        Assert.Equal(tilted, Accepted(Ready(Cleave), direction: tilted, target: new Vector3(float.NaN, 0f, 0f)));
        Vector3 lost = new(float.NaN, 0f, 0f);
        Assert.Equal(tilted, Accepted(Ready(Cleave) with { Facing = lost }, direction: tilted));
        AssertNear(Vector3.UnitZ, Accepted(Ready(LeapSlam) with { Facing = lost }, target: new Vector3(10.5f, 1f, 16f)));
    }

    [Fact]
    public void A_Bad_Aim_Is_Refused()
    {
        Vector3[] never =
        [
            new(float.NaN, 0f, 1f), new(1f, float.PositiveInfinity, 0f), new(0f, 0f, float.NegativeInfinity), Vector3.Zero,
            new(0.005f, 0f, 0f),
        ];

        foreach (Vector3 bad in never)
        {
            Assert.Equal(CastRefusal.BadAim, Check(Ready(Cleave), direction: bad));
            Assert.Equal(CastRefusal.BadAim, Check(Ready(Whirlwind), direction: bad));
        }

        // Too long to measure, as the server has it.
        Assert.Equal(CastRefusal.BadAim, Check(Ready(Cleave), direction: new Vector3(1e30f, 0f, 0f)));
        Assert.Equal(CastRefusal.BadAim, Check(Ready(Whirlwind), direction: new Vector3(1e30f, 0f, 0f)));

        // Nothing left once flat.
        Assert.Equal(CastRefusal.BadAim, Check(Ready(Whirlwind), direction: Vector3.UnitY));
        Assert.Equal(CastRefusal.BadAim, Check(Ready(Whirlwind) with { Facing = Vector3.UnitY }));
        Assert.Equal(CastRefusal.BadAim, Check(Ready(Whirlwind) with { Facing = Vector3.Zero }));

        foreach (string key in new[] { Cleave, Whirlwind })
        {
            Assert.Equal(CastRefusal.BadAim, Check(Ready(key) with { Facing = new Vector3(float.NaN, 0f, 0f) }));
            Assert.Equal(CastRefusal.BadAim, Check(Ready(key) with { Facing = new Vector3(1e30f, 0f, 0f) }));
        }

        foreach (string key in new[] { LeapSlam, FallingStar })
        {
            Assert.Equal(CastRefusal.BadAim, Check(Ready(key)));
            Assert.Equal(CastRefusal.BadAim, Check(Ready(key), direction: Vector3.UnitX));
            Assert.Equal(CastRefusal.BadAim, Check(Ready(key), target: new Vector3(float.NaN, 1f, 10f)));
            Assert.Equal(CastRefusal.BadAim, Check(Ready(key), target: new Vector3(15f, float.PositiveInfinity, 10f)));
            Assert.Equal(CastRefusal.BadAim, Check(Ready(key), target: new Vector3(1e30f, 1f, 10f)));
            Assert.Equal(CastRefusal.BadAim, Check(Ready(key) with { Facing = Vector3.Zero }, target: Body));
        }
    }

    [Fact]
    public void A_Star_Finds_Floor_And_Block()
    {
        AssertPlace(Flat(), Ahead, Ahead);
        AssertPlace(Flat(), new Vector3(18.5f, 2.4f, 10.5f), Ahead);
        AssertPlace(Flat(), new Vector3(18.5f, 0.6f, 10.5f), Ahead);

        Map block = Flat((18, 1, 10));
        Vector3 top = new(18.5f, 2f, 10.5f);
        AssertPlace(block, top, top);
        AssertPlace(block, new Vector3(18.5f, 3.4f, 10.5f), top);
        AssertPlace(block, new Vector3(18.5f, 1.6f, 10.5f), top);

        // The range is measured on the ground, with its tolerance.
        Vector3 atTheEnd = new(26.7f, 1f, 10.5f);
        AssertPlace(Flat(), atTheEnd, atTheEnd);
    }

    [Fact]
    public void A_Star_Is_Refused_In_Order()
    {
        Map flat = Flat();

        AssertRefused(CastRefusal.OutOfRange, flat, new Vector3(26.85f, 1f, 10.5f));
        AssertRefused(CastRefusal.NoGround, flat, new Vector3(18.5f, 2.7f, 10.5f));
        AssertRefused(CastRefusal.NoGround, flat, new Vector3(18.5f, 0.4f, 10.5f));
        AssertRefused(CastRefusal.NoGround, flat, new Vector3(18.5f, 18.5f, 10.5f));
        AssertRefused(CastRefusal.NoGround, flat, new Vector3(18.5f, -2.5f, 10.5f));
        Vector3 nearTheEdge = new(2.5f, 1.5f, 10.5f);
        AssertRefused(CastRefusal.NoGround, flat, new Vector3(-0.5f, 1f, 10.5f), body: nearTheEdge);
        AssertRefused(CastRefusal.NoGround, flat, new Vector3(2.5f, 1f, -0.5f), body: nearTheEdge);

        // Inside a block.
        AssertRefused(CastRefusal.NoGround, Flat((18, 1, 10)), new Vector3(18.5f, 1.2f, 10.5f));

        AssertRefused(CastRefusal.NoSight, Flat((14, 1, 10)), Ahead);
        AssertRefused(CastRefusal.NoSight, flat, Ahead, eye: new Vector3(200f, 1.85f, 10.5f));

        // The sky has to be free: a block 5 m above the place is in the way, one 7 m above is not.
        AssertRefused(CastRefusal.NotOpenAbove, Flat((18, 6, 10)), Ahead);
        AssertPlace(Flat((18, 8, 10)), Ahead, Ahead);

        // Two at once.
        AssertRefused(CastRefusal.OutOfRange, flat, new Vector3(36.5f, 9f, 10.5f));
        AssertRefused(CastRefusal.NoGround, Flat((14, 1, 10), (18, 1, 10)), new Vector3(18.5f, 1.2f, 10.5f));
        AssertRefused(CastRefusal.NoSight, Flat((14, 1, 10), (18, 6, 10)), Ahead);
    }

    [Fact]
    public void Extreme_Places_Are_Refused_At_Once()
    {
        Map flat = Flat();
        Vector3 far = new(1e30f, 1f, 1e30f);

        AssertRefused(CastRefusal.OutOfRange, flat, far);
        AssertRefused(CastRefusal.OutOfRange, flat, Ahead, body: far);
        AssertRefused(CastRefusal.NoGround, flat, far, body: far);
        AssertRefused(CastRefusal.NoGround, flat, new Vector3(18.5f, 1e30f, 10.5f));
        AssertRefused(CastRefusal.NoSight, flat, Ahead, eye: far);
        AssertRefused(CastRefusal.NoSight, flat, Ahead, eye: new Vector3(float.MaxValue, float.MaxValue, float.MinValue));

        foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            Vector3 lost = new(10f, bad, 10f);
            AssertRefused(CastRefusal.BadAim, flat, lost);
            AssertRefused(CastRefusal.BadAim, flat, Ahead, body: lost);
            AssertRefused(CastRefusal.BadAim, flat, Ahead, eye: lost);
        }
    }

    [Fact]
    public void Every_Problem_Has_A_Refusal()
    {
        (LandingProblem, CastRefusal)[] landings =
        [
            (LandingProblem.None, CastRefusal.None),
            (LandingProblem.Invalid, CastRefusal.BadAim),
            (LandingProblem.OutOfRange, CastRefusal.OutOfRange),
            (LandingProblem.OutsideWorld, CastRefusal.NoGround),
            (LandingProblem.NotOnGround, CastRefusal.NotStanding),
            (LandingProblem.TooHigh, CastRefusal.TooHigh),
            (LandingProblem.TooDeep, CastRefusal.TooDeep),
            (LandingProblem.NoRoom, CastRefusal.NoRoom),
        ];
        Assert.Equal(Enum.GetValues<LandingProblem>(), landings.Select(pair => pair.Item1));
        foreach ((LandingProblem problem, CastRefusal refusal) in landings)
        {
            Assert.Equal(refusal, CastChecks.Of(problem));
        }

        (SkillMotionRefusal, CastRefusal)[] motions =
        [
            (SkillMotionRefusal.None, CastRefusal.None),
            (SkillMotionRefusal.Invalid, CastRefusal.BadAim),
            (SkillMotionRefusal.Busy, CastRefusal.StillCasting),
            (SkillMotionRefusal.Flying, CastRefusal.Flying),
        ];
        Assert.Equal(Enum.GetValues<SkillMotionRefusal>(), motions.Select(pair => pair.Item1));
        foreach ((SkillMotionRefusal motion, CastRefusal refusal) in motions)
        {
            Assert.Equal(refusal, CastChecks.Of(motion));
        }

        Assert.Equal(CastRefusal.BadAim, CastChecks.Of((LandingProblem)99));
        Assert.Equal(CastRefusal.BadAim, CastChecks.Of((SkillMotionRefusal)99));

        foreach (SkillKind kind in Enum.GetValues<SkillKind>())
        {
            Assert.Equal(kind is SkillKind.LeapStrike or SkillKind.FallingStar, CastChecks.NeedsTarget(kind));
        }
    }

    [Fact]
    public void Every_Refusal_Has_Its_Words()
    {
        (CastRefusal, string)[] words =
        [
            (CastRefusal.None, ""),
            (CastRefusal.UnknownSkill, "Skill rejected: unknown skill."),
            (CastRefusal.Dead, "Action rejected because the player is dead."),
            (CastRefusal.NotInCombat, "Skill rejected: switch to Combat mode (G)."),
            (CastRefusal.BadAim, "Skill rejected: invalid aim direction."),
            (CastRefusal.StillCasting, "Skill rejected: still casting."),
            (CastRefusal.OnCooldown, "Skill rejected: on cooldown."),
            (CastRefusal.FullHealth, "Skill rejected: already at full health."),
            (CastRefusal.NotEnoughMana, "Skill rejected: not enough mana."),
            (CastRefusal.OutOfRange, "Skill rejected: that place is out of range."),
            (CastRefusal.NoGround, "Skill rejected: there is no ground there."),
            (CastRefusal.NoSight, "Skill rejected: a wall is in the way."),
            (CastRefusal.NotOpenAbove, "Skill rejected: something is above that place."),
            (CastRefusal.NotStanding, "Skill rejected: you have to stand on the ground."),
            (CastRefusal.TooHigh, "Skill rejected: that place is too high."),
            (CastRefusal.TooDeep, "Skill rejected: that place is too deep."),
            (CastRefusal.NoRoom, "Skill rejected: there is no room to land."),
            (CastRefusal.Flying, "Skill rejected: not while flying."),
            (CastRefusal.TooLate, "Skill rejected: the cast came too late."),
        ];

        Assert.Equal(Enum.GetValues<CastRefusal>(), words.Select(pair => pair.Item1));
        foreach ((CastRefusal refusal, string text) in words)
        {
            Assert.Equal(text, CastChecks.Say(refusal));
        }

        Assert.Equal("Skill rejected.", CastChecks.Say((CastRefusal)99));
    }

    [Fact]
    public void The_Server_Says_The_Same()
    {
        PlayerSessionId session = new("cast-words");
        using WorldSessionRuntime runtime = WaveIRuntimeKit.CreateRuntime();
        runtime.AttachRemoteSession(session, "Alice");
        ulong tick = 0;
        WaveIRuntimeKit.Tick(runtime, ref tick, 10);
        IAuthoritativePlayerTarget target = WaveIRuntimeKit.Target(runtime, session.Value);
        uint sequence = 0;

        void Says(CastRefusal expected, string key, Vector3? aim = null)
        {
            AuthoritativeActionResult result = runtime.ProcessAuthoritativeAction(
                new PlayerActionMessage(session, ++sequence, new SkillUseIntent(key, aim)));
            Assert.False(result.Accepted, expected.ToString());
            Assert.Equal(CastChecks.Say(expected), result.Rejection?.Reason);
        }

        Says(CastRefusal.UnknownSkill, "skill.nope");
        Says(CastRefusal.NotInCombat, Cleave);
        Says(CastRefusal.FullHealth, Mend);

        WaveIRuntimeKit.EnterCombat(runtime, session);
        Says(CastRefusal.BadAim, Cleave, Vector3.Zero);
        Assert.True(runtime.ProcessAuthoritativeAction(
            new PlayerActionMessage(session, ++sequence, new SkillUseIntent(Cleave))).Accepted);
        Says(CastRefusal.OnCooldown, Cleave);

        Assert.True(target.Combatant.TrySpendMana(target.Combatant.CurrentMana));
        Says(CastRefusal.NotEnoughMana, Bolt);

        WaveIRuntimeKit.Kill(runtime, session.Value);
        Says(CastRefusal.Dead, Bolt);
    }

    [Fact]
    public void Extreme_Numbers_Never_Throw()
    {
        float[] numbers = [float.NaN, float.PositiveInfinity, float.NegativeInfinity, 1e30f, -1e30f, float.MaxValue, 0f];
        string[] keys = [Cleave, Mend, Whirlwind, LeapSlam, FallingStar];
        Map map = Flat();

        foreach (float number in numbers)
        {
            Vector3 all = new(number, number, number);
            foreach (Vector3 odd in new[] { all, new Vector3(number, 1f, 10f), new Vector3(10f, number, 10f) })
            {
                foreach (string key in keys)
                {
                    CastChecks.Check(Ready(key), new CastAim(odd, odd), out Vector3 direction);
                    Assert.True(float.IsFinite(direction.LengthSquared));
                    CastChecks.Check(Ready(key) with { Facing = odd, Body = odd, Eye = odd }, default, out direction);
                    Assert.True(float.IsFinite(direction.LengthSquared));
                }

                CastChecks.CheckStarPlace(Skill(FallingStar), map, odd, Eye, Ahead, out _);
                CastChecks.CheckStarPlace(Skill(FallingStar), map, Body, odd, Ahead, out _);
                CastChecks.CheckStarPlace(Skill(FallingStar), map, Body, Eye, odd, out _);
                CastChecks.CheckStarPlace(Skill(FallingStar), map, odd, odd, odd, out _);
            }
        }
    }

    [Fact]
    public void Members_Allocate_Nothing()
    {
        CastFacts cleave = Ready(Cleave);
        CastFacts leap = Ready(LeapSlam);
        SkillDefinition star = Skill(FallingStar);
        Map flat = Flat();
        Map wall = Flat((14, 1, 10), (18, 6, 10));
        CastAim aim = new(Vector3.UnitZ, Ahead);
        int refusals = 0;

        AllocationAssert.AtMost(0, () =>
        {
            refusals += (int)CastChecks.Check(cleave, aim, out _);
            refusals += (int)CastChecks.Check(leap, aim, out _);
            refusals += (int)CastChecks.CheckStarPlace(star, flat, Body, Eye, Ahead, out _);
            refusals += (int)CastChecks.CheckStarPlace(star, wall, Body, Eye, Ahead, out _);
            refusals += (int)CastChecks.Of(LandingProblem.TooDeep) + (int)CastChecks.Of(SkillMotionRefusal.Busy);
            refusals += CastChecks.NeedsTarget(SkillKind.LeapStrike) ? 1 : 0;
            refusals += CastChecks.Say(CastRefusal.NoGround).Length + CastChecks.Say((CastRefusal)99).Length;
        });

        Assert.True(refusals > 0);
    }
}

using Dream.Simulation.SkillContracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Cost;

// The eight new skills, and how a test casts one and learns that the server has started it.
internal static class Skills
{
    public const string Whirlwind = "skill.whirlwind";
    public const string LeapSlam = "skill.leap-slam";
    public const string GroundSlam = "skill.ground-slam";
    public const string DashStrike = "skill.dash-strike";
    public const string Multishot = "skill.multishot";
    public const string FallingStar = "skill.falling-star";
    public const string FrostNova = "skill.frost-nova";
    public const string WarCry = "skill.war-cry";

    public static readonly string[] All =
        [Whirlwind, LeapSlam, GroundSlam, DashStrike, Multishot, FallingStar, FrostNova, WarCry];

    // D-24: these push the picture, on impact, and only the caster's.
    public static readonly string[] Heavy = [LeapSlam, GroundSlam, FallingStar];

    public static readonly string[] Light = [.. All.Except(Heavy)];

    public static bool IsAimed(string skill) => skill is LeapSlam or FallingStar;

    // The tick of the cast on which a heavy skill strikes the ground.
    public static int ImpactTick(string id, string skill)
    {
        SkillMarkKind kind = skill switch
        {
            LeapSlam => SkillMarkKind.Arrive,
            FallingStar => SkillMarkKind.Impact,
            _ => SkillMarkKind.Strike
        };
        int tick = SkillTiming.Of(skill).TickOf(kind);
        Assert.True(tick >= 0, $"{id}: the content has no {kind} mark for {skill}");
        return tick;
    }

    public static int EndTick(string id, string skill)
    {
        int tick = SkillTiming.Of(skill).EndTick;
        Assert.True(tick > 0, $"{id}: the content has no timeline for {skill}");
        return tick;
    }

    // Each skill cast once over a real connection, by a player of its own. A build without them fails here, with what the
    // server answered, before any scene is built.
    public static void RequireCasts(string id, IEnumerable<string> skills) => Arena.Run(id, arena =>
    {
        List<string> refused = [];
        int i = 0;
        foreach (string skill in skills)
        {
            Vector3 at = new(36f + (3f * i), 1.5f, 40f);
            Fighter caster = arena.Join($"probe-{i++}", at);
            Answer answer = caster.Cast(skill, Vector3.UnitZ, IsAimed(skill) ? new Vector3(at.X, 1f, at.Z + 4f) : null);
            if (!answer.Accepted || answer.Start == 0)
            {
                refused.Add($"{skill}: {(answer.Raw == null ? "no answer" : answer.Reason)}");
            }
        }

        Assert.True(refused.Count == 0, $"{id}: looked for casts that the server starts, but it refused {string.Join("; ", refused)}");
    });
}

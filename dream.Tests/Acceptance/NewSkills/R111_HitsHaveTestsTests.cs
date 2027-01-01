using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Covered;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R111_HitsHaveTestsTests
{
    private const string Id = "R111";

    [NewSkillsAcceptanceFact(Id)]
    public void EverySkillThatHitsIsCastByATestThatLooksAtTheHit()
    {
        // War Cry hits nothing (R087 of the specification).
        SkillDefinition[] hitting = [.. Eight.Skills(Id).Where(skill => skill.Kind != SkillKind.Shout)];
        string[] every = [TestSources.Casts, @"Damage|Health|\bHits?\b"];
        TestSources.ShowSearch(Id, hitting[0], "Assert.True(Health < Before);", every);

        string[] missing = TestSources.Missing(TestSources.Read(Id), hitting, every);

        Assert.True(missing.Length == 0, $"{Id}: no test outside this folder casts and checks the hits of: {string.Join(", ", missing)}");
    }

    [NewSkillsAcceptanceFact(Id)]
    public void FrostNovaHitsAnEnemyBesideTheCaster()
    {
        Arena.Run(Id, arena =>
        {
            Fighter caster = arena.Join("caster", new Vector3(44.5f, 1.5f, 40f));
            var enemy = arena.Enemy(new Vector3(44.5f, 1f, 42f));
            ulong start = caster.MustCast("skill.frost-nova", Vector3.UnitZ);
            arena.Step(Eight.Row(Id, "skill.frost-nova").Timing.EndTick);

            Assert.True(arena.HitsOn(enemy).Any(hit => hit.Tick > start), $"{Id}: Frost Nova hit nothing 2 m from the caster");
        });
    }
}

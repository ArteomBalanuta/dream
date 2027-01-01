using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Covered;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R112_CostsHaveTestsTests
{
    private const string Id = "R112";

    [NewSkillsAcceptanceFact(Id)]
    public void EverySkillIsCastByATestThatLooksAtManaAndCooldown()
    {
        SkillDefinition[] eight = Eight.Skills(Id);
        string[] every = [TestSources.Casts, @"Mana", @"Cooldown"];
        TestSources.ShowSearch(Id, eight[0], "Assert.Equal(ManaCost, Mana); Cooldowns.IsReady();", every);

        string[] missing = TestSources.Missing(TestSources.Read(Id), eight, every);

        Assert.True(missing.Length == 0, $"{Id}: no test outside this folder casts and checks the cost of: {string.Join(", ", missing)}");
    }

    [NewSkillsAcceptanceFact(Id)]
    public void WarCryCostsItsManaAndStartsItsCooldown()
    {
        Arena.Run(Id, arena =>
        {
            Fighter caster = arena.Join("caster", new Vector3(44.5f, 1.5f, 40f));
            int cost = Eight.Row(Id, "skill.war-cry").ManaCost;
            int before = caster.Combatant.CurrentMana;
            caster.MustCast("skill.war-cry", Vector3.UnitZ);

            // Two points of room for mana that came back while the answer was on its way (own reading).
            int spent = before - caster.Combatant.CurrentMana;
            Assert.True(spent >= cost - 2 && spent <= cost, $"{Id}: War Cry took {spent} mana, its row says {cost}");
            Assert.True(!caster.IsReady("skill.war-cry"), $"{Id}: War Cry started no cooldown");
        });
    }
}

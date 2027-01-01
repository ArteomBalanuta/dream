using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Saves;
using Dream.Multiplayer.Protocol;
using Dream.Simulation.Inventory;
using Dream.Tests.Server.Persistence.Migrations;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R141: a quickbar filled with new skills is stored with the character and is the same after the next login.
public sealed class R141_QuickbarWithNewSkillsIsStoredTests
{
    // Two characters, so that all eight new skills are on a bar.
    private static readonly (string Name, string[] Skills)[] Bars =
    [
        ("first-caster", ["whirlwind", "leap-slam", "ground-slam", "dash-strike", "multishot", "falling-star"]),
        ("second-caster", ["frost-nova", "war-cry", "whirlwind", "leap-slam", "ground-slam", "dash-strike"]),
    ];

    [NewSkillsAcceptanceFact("R141")]
    public void ABarOfNewSkillsIsTheSameAfterARestartOfTheServer()
    {
        using MigrationTestDatabase database = new();
        Arena.Run("R141", arena =>
        {
            foreach ((string name, string[] skills) in Bars)
            {
                Fighter caster = arena.Join(name);
                for (int slot = 0; slot < skills.Length; slot++)
                {
                    Late late = arena.Late;
                    object bind = late.Make(late.Type("QuickbarBindIntent"), slot, QuickbarEntryKind.Skill, $"skill.{skills[slot]}");
                    Answer answer = caster.Send((IPlayerActionPayload)bind);
                    Assert.True(answer.Accepted, $"R141: the server refused skill.{skills[slot]} on slot {slot}: {answer.Reason}");
                }
            }

            arena.Save();
        }, database);
        SqlitePools.Release(database.Schema);

        Arena.Run("R141", arena =>
        {
            foreach ((string name, string[] skills) in Bars)
            {
                Fighter caster = arena.Join(name);
                IReadOnlyList<QuickbarSlotSnapshot>? bar = arena.World.TryCaptureInventorySnapshot(caster.Session)?.Quickbar;
                Assert.True(bar != null, $"R141: {name} came back without a bar of its own");
                string missing = Facts.Missing(Expected(skills), Facts.Bar(bar!));
                Assert.True(missing == "", $"R141: {name} lost after the next login: {missing}; it has {string.Join(", ", Facts.Bar(bar!))}");
            }
        }, database);
    }

    [NewSkillsAcceptanceFact("R141")]
    public void TheDefaultBarInPlaceOfTheFilledOneIsRefused()
    {
        string[] fallenBack =
        [
            "bar 0 Skill skill.cleave", "bar 1 Skill skill.bolt", "bar 2 Skill skill.mend",
            "bar 3 None ", "bar 4 Item potion.health", "bar 5 Item potion.mana"
        ];

        Assert.True(Facts.Missing(Expected(Bars[0].Skills), fallenBack) != "", "R141: a bar back at the default passed");
    }

    private static string[] Expected(string[] skills) =>
        [.. skills.Select((skill, slot) => $"bar {slot} Skill skill.{skill}")];
}

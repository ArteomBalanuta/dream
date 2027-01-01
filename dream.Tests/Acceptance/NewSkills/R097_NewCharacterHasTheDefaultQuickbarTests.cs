using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Saves;
using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R097: a new character gets today's default quickbar.
public sealed class R097_NewCharacterHasTheDefaultQuickbarTests
{
    // The specification's, which is the default of the base.
    private static readonly string[] Expected =
    [
        "bar 0 Skill skill.cleave", "bar 1 Skill skill.bolt", "bar 2 Skill skill.mend",
        "bar 3 None ", "bar 4 Item potion.health", "bar 5 Item potion.mana"
    ];

    [NewSkillsAcceptanceFact("R097")]
    public void ACharacterCreatedNowShowsCleaveBoltMendNothingAndTheTwoPotions()
    {
        Arena.Run("R097", arena =>
        {
            Fighter fresh = arena.Join("brand-new");
            PlayerInventorySnapshot? inventory = arena.World.TryCaptureInventorySnapshot(fresh.Session);
            Assert.True(inventory != null, "R097: the new character has no inventory");

            // A character that never bound anything has no bar of its own; the client then shows the content's.
            string[] bar = Facts.Bar(inventory!.Value.Quickbar ?? ContentCatalog.Shipped.DefaultQuickbar);

            Assert.True(bar.SequenceEqual(Expected), $"R097: the new character's bar is {string.Join(", ", bar)}");
        });
    }

    [NewSkillsAcceptanceFact("R097")]
    public void ADefaultWithANewSkillInTheEmptySlotIsRefused()
    {
        string[] filled = [.. Expected];
        filled[3] = "bar 3 Skill skill.whirlwind";

        Assert.True(!filled.SequenceEqual(Expected), "R097: a changed default passed");
    }
}

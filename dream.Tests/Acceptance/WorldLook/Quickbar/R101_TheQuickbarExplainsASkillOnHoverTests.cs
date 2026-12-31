using Dream.Simulation.Content;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Quickbar;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R101_TheQuickbarExplainsASkillOnHoverTests
{
    [WorldLookFact("R101")]
    public void Resting_The_Pointer_On_A_Skill_Explains_It()
    {
        // The measure takes a tooltip that says all four, and refuses one that only names the skill.
        string[] words = ["wide", "swing", "hits", "everything"];
        Assert.Null(TileMeasures.Explains(
            ["Cleave", "Awideswingthathitseverything.", "Cost:5mana", "Cooldown:1.5s"], "Cleave", words, 5, 1.5));
        Assert.NotNull(TileMeasures.Explains(["Cleave"], "Cleave", words, 5, 1.5));

        Assert.True(ContentCatalog.Shipped.TryGetSkill(QuickbarRecording.Skill, out SkillDefinition skill), "R101: no skill Cleave");
        string[] description = [.. skill.Description.ToLowerInvariant().TrimEnd('.').Split(' ').Where(word => word.Length >= 4)];

        QuickbarRecording seen = QuickbarRecording.For("R101");

        // The simulation has 64 ticks a second.
        string? fault = TileMeasures.Explains(
            seen.Added, skill.DisplayName, description, skill.ManaCost, skill.CooldownTicks / 64d);

        Assert.True(fault == null, $"R101: {fault}.");
    }
}

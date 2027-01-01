using Dream.Rendering.Ui;
using Dream.Simulation.Content;
using Dream.Simulation.Runtime;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Window;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R091_SkillsWindowDescribesEachSkillTests
{
    [NewSkillsAcceptanceFact("R091")]
    public void TheWindowShowsIconNameCostCooldownAndDescriptionOfEachSkill()
    {
        CheckTheMeasure();
        WindowReading reading = WindowReading.Shared;
        Assert.True(reading.Failure == null, $"R091: the screen could not be looked at: {reading.Failure}");
        Assert.True(reading.View != null, "R091: no key that the base leaves free opens a window that names the skills");

        IReadOnlyList<SkillDefinition> skills = SkillsWindow.Skills;
        Assert.True(skills.Count == 11, $"R091: the content has {skills.Count} skills, not eleven");
        RowSpec[] rows = [.. skills.Select(Row)];
        List<string> missing = [.. rows
            .Select(row => (row.Name, Lacks: WindowMeasures.Missing(row, rows, reading.View!)))
            .Where(row => row.Lacks.Count > 0)
            .Select(row => $"{row.Name}: {string.Join(", ", row.Lacks)}")];
        Assert.True(missing.Count == 0, "R091: the skills window does not show " + string.Join("; ", missing));
    }

    // Cost and cooldown as the content has them; the cooldown in seconds, exact or rounded up.
    private static RowSpec Row(SkillDefinition skill)
    {
        double seconds = skill.CooldownTicks / (double)SimulationClock.AuthoritativeTicksPerSecond;
        return new RowSpec(skill.DisplayName, skill.IconKey, skill.Description, [[skill.ManaCost], [seconds, Math.Ceiling(seconds)]]);
    }

    // A made-up window of two rows: the measure takes it, and refuses a wrong cost and a row without its icon.
    private static void CheckTheMeasure()
    {
        RowSpec first = new("Cleave", "skill.cleave", "A wide swing.", [[5], [1.5, 2]]);
        RowSpec second = new("Bolt", "skill.bolt", "Stops at walls.", [[10], [1]]);
        WindowView view = new(
            [
                Line("Cleave", 100, 100), Line("5mana1.5s", 200, 100), Line("Awide", 100, 115), Line("swing.", 100, 127),
                Line("Bolt", 100, 160), Line("10mana1s", 200, 160), Line("Stopsatwalls.", 100, 175)
            ],
            [Icon("skill.cleave", 60, 100), Icon("skill.bolt", 60, 160)],
            new Dictionary<string, IReadOnlyList<HudReader.Line>>());
        RowSpec[] rows = [first, second];

        Assert.Empty(WindowMeasures.Missing(first, rows, view));
        Assert.Empty(WindowMeasures.Missing(second, rows, view));
        Assert.NotEmpty(WindowMeasures.Missing(first with { Numbers = [[10], [1.5, 2]] }, rows, view));
        Assert.NotEmpty(WindowMeasures.Missing(first with { Icon = "skill.bolt" }, rows, view));
        Assert.NotEmpty(WindowMeasures.Missing(first with { Description = "A narrow swing." }, rows, view));
    }

    private static HudReader.Line Line(string text, float x, float y) => new(text, new UiRect(x, y, text.Length * 6f, 10f), UiColor.White);

    private static HudReader.Piece Icon(string name, float x, float y) => new(name, default, new UiRect(x, y, 24f, 24f), UiColor.White);
}

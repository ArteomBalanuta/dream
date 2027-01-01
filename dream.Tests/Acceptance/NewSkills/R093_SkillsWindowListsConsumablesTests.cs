using Dream.Rendering.Ui;
using Dream.Simulation.Content;
using Dream.Simulation.Runtime;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Window;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R093_SkillsWindowListsConsumablesTests
{
    // The decision on this requirement (D-26): the window lists, in a part of its own below the skills, the kinds of
    // consumables in the bag with icon, name, number, cooldown and description, and shows no mana for them.
    [NewSkillsAcceptanceFact("R093")]
    public void TheWindowListsTheConsumablesOfTheBagBelowTheSkills()
    {
        CheckTheMeasure();
        WindowReading reading = WindowReading.Shared;
        Assert.True(reading.Failure == null, $"R093: the screen could not be looked at: {reading.Failure}");
        Assert.True(reading.View != null, "R093: no key that the base leaves free opens a window that names the skills");

        ItemDefinition[] kinds = [.. SkillsWindow.Consumables.Where(item => reading.InBag.ContainsKey(item.Key))];
        Assert.True(kinds.Length >= 2, $"R093: the bag holds {kinds.Length} kinds of consumables, too few to tell a list");
        RowSpec[] rows = [.. kinds.Select(item => Row(item, reading.InBag[item.Key]))];
        float lowestSkill = SkillsWindow.Skills
            .Select(skill => WindowMeasures.NameLine(reading.View!.Lines, skill.DisplayName)?.Rect.Y ?? float.MinValue)
            .Max();

        // The consumables are looked for below the skills only, so a name elsewhere on the screen does not count.
        WindowView below = reading.View! with { Lines = [.. reading.View!.Lines.Where(line => line.Rect.Y > lowestSkill + line.Rect.H)] };
        List<string> missing = [.. rows
            .Select(row => (row.Name, Lacks: WindowMeasures.Missing(row, rows, below)))
            .Where(row => row.Lacks.Count > 0)
            .Select(row => $"{row.Name}: {string.Join(", ", row.Lacks)}")];
        Assert.True(missing.Count == 0, "R093: below the skills the window does not show " + string.Join("; ", missing));
    }

    private static RowSpec Row(ItemDefinition item, int count)
    {
        double seconds = item.Use!.CooldownTicks / (double)SimulationClock.AuthoritativeTicksPerSecond;
        return new RowSpec(item.DisplayName, "item." + item.Key, item.Description, [[count], [seconds, Math.Ceiling(seconds)]], WithoutMana: true);
    }

    // A made-up row: the measure takes it, and refuses a wrong number and one that shows a cost in mana.
    private static void CheckTheMeasure()
    {
        RowSpec row = new("Mana Potion", "item.potion.mana", "A cold tincture.", [[4], [5]], WithoutMana: true);
        WindowView view = View("x4cd5s");
        Assert.Empty(WindowMeasures.Missing(row, [row], view));
        Assert.NotEmpty(WindowMeasures.Missing(row, [row], View("x3cd5s")));
        Assert.NotEmpty(WindowMeasures.Missing(row, [row], View("x4cd5s0mana")));

        static WindowView View(string numbers) => new(
            [
                new("ManaPotion", new UiRect(100, 100, 60, 10), UiColor.White),
                new(numbers, new UiRect(200, 100, 60, 10), UiColor.White),
                new("Acoldtincture.", new UiRect(100, 115, 90, 10), UiColor.White)
            ],
            [new("item.potion.mana", default, new UiRect(60, 100, 24, 24), UiColor.White)],
            new Dictionary<string, IReadOnlyList<HudReader.Line>>());
    }
}

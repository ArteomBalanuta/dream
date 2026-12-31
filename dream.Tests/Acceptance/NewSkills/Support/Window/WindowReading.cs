namespace Dream.Tests.Acceptance.NewSkills.Support.Window;

// One look at the window, shared by the classes that only read it, so that they need one scene between them. KeyName is
// null when no key opened a window; Failure says why the scene could not be looked at.
internal sealed record WindowReading(
    OpenTK.Windowing.GraphicsLibraryFramework.Keys? Key,
    string? KeyName,
    WindowView? View,
    IReadOnlyDictionary<string, int> InBag,
    IReadOnlyList<Control> Controls,
    IReadOnlyList<Control> DrawnControls,
    string? Failure)
{
    private static readonly Lazy<WindowReading> Taken = new(Take);

    public static WindowReading Shared => Taken.Value;

    private static WindowReading Take()
    {
        WindowReading reading = new(null, null, null, new Dictionary<string, int>(), [], [], null);
        try
        {
            Stage.Run("the skills window", stage =>
            {
                // Numbers in the bag that differ from one another and from the cooldowns.
                stage.Dev("give potion.health");
                stage.Dev("give potion.health");
                stage.Dev("give potion.mana");
                stage.Dev("give potion.mana");
                stage.Dev("give potion.mana");
                SkillsWindow window = new(stage);
                stage.Step(10);
                List<Control> drawn = SkillsWindow.DrawnControls(stage);
                Dictionary<string, int> bag = SkillsWindow.Consumables
                    .Select(item => (item.Key, Count: window.InBag(item.Key)))
                    .Where(kind => kind.Count > 0)
                    .ToDictionary(kind => kind.Key, kind => kind.Count);
                reading = reading with { InBag = bag, DrawnControls = drawn, Controls = [.. SkillsWindow.Tables(stage.Late), .. drawn] };
                if (!window.FindKey())
                {
                    return;
                }

                // Only what the window does not say already is looked for under the pointer: each look takes long.
                WindowView view = window.Read();
                (string Name, string Description)[] entries =
                [
                    .. SkillsWindow.Skills.Select(skill => (skill.DisplayName, skill.Description)),
                    .. SkillsWindow.Consumables.Where(item => bag.ContainsKey(item.Key)).Select(item => (item.DisplayName, item.Description))
                ];
                string[] unsaid = [.. entries
                    .Where(entry => !WindowMeasures.Says(view.Lines, HudReader.Squeeze(entry.Description)))
                    .Select(entry => entry.Name)];
                if (unsaid.Length > 0)
                {
                    view = window.Read(unsaid);
                }

                reading = reading with
                {
                    Key = window.Key,
                    KeyName = SkillsWindow.NameOf(stage.Late, window.Key!.Value),
                    View = view,
                    Controls = SkillsWindow.Controls(stage)
                };
            });
        }
        catch (Exception ex)
        {
            reading = reading with { Failure = ex.Message };
        }

        return reading;
    }
}

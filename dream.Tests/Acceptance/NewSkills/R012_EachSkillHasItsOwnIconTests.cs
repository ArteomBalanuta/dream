using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Files;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R012_EachSkillHasItsOwnIconTests
{
    private const string Id = "R012";

    // The fourth slot is empty on a new character.
    private const int Slot = 3;

    [NewSkillsAcceptanceFact(Id)]
    public void TheQuickbarShowsAnIconOfItsOwnForEachNewSkill()
    {
        List<string> failures = [];
        List<(string Skill, string Sprite)> drawn = [];
        Stage.Run(Id, stage =>
        {
            stage.Step(2);
            HashSet<string> without = [.. stage.ReadHud().Sprites().Select(piece => piece.Name)];
            foreach (SkillDefinition row in Eight.Rows(Id))
            {
                stage.Bind(Slot, row.Key);
                stage.Step(2);
                // A slot with letters draws no sprite that the empty bar did not.
                string[] icons = [.. stage.ReadHud().Sprites().Select(piece => piece.Name).Where(name => !without.Contains(name)).Distinct()];
                if (icons.Length == 0)
                {
                    failures.Add($"the slot of {row.Key} shows no icon");
                    continue;
                }

                drawn.Add((row.Key, icons[0]));
            }
        });

        IconSheet sheet = new(Id);
        List<(string Skill, Icon Icon)> pictures = [];
        foreach ((string skill, string name) in drawn)
        {
            if (sheet.Find(name) is { Cover: > 0f } icon)
            {
                pictures.Add((skill, icon));
            }
            else
            {
                failures.Add($"the icon of {skill}, {name}, is empty or not on a sheet");
            }
        }

        failures.AddRange(sheet.Alike(pictures));
        Eight.NoneFails(Id, failures);
    }
}

using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Window;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R089_AnySkillGoesIntoAnySlotTests
{
    [NewSkillsAcceptanceFact("R089")]
    public void TheMouseDragsAnySkillFromTheWindowOntoAnySlot()
    {
        QuickbarSlotSnapshot[] example = [new(2, QuickbarEntryKind.Skill, "skill.bolt")];
        Assert.True(WindowMeasures.Holds(example, 2, QuickbarEntryKind.Skill, "skill.bolt"), "R089: the measure refuses a filled slot");
        Assert.False(WindowMeasures.Holds(example, 2, QuickbarEntryKind.Skill, "skill.mend"), "R089: the measure takes any skill");
        Assert.False(WindowMeasures.Holds(example, 3, QuickbarEntryKind.Skill, "skill.bolt"), "R089: the measure takes any slot");

        Stage.Run("R089", stage =>
        {
            SkillsWindow window = new(stage);
            Assert.True(window.FindKey(), "R089: no key that the base leaves free opens a window that names the skills, "
                + "so there is no skills window to drag from");
            WindowView view = window.Read();
            IReadOnlyList<SkillDefinition> skills = SkillsWindow.Skills;
            List<string> failed = [];

            // Every skill onto one slot, then one that no default bar holds onto all six.
            for (int i = 0; i < skills.Count; i++)
            {
                Drag(skills[i], (i + 1) % InventoryConstants.QuickbarSlots);
            }

            SkillDefinition last = skills[^1];
            for (int slot = 0; slot < InventoryConstants.QuickbarSlots; slot++)
            {
                Drag(last, slot);
            }

            Assert.True(failed.Count == 0, "R089: dragging from the skills window did not put on the server's bar: " + string.Join(", ", failed));

            void Drag(SkillDefinition skill, int slot)
            {
                if (!window.DragOnto(view, skill.DisplayName, skill.IconKey, slot, QuickbarEntryKind.Skill, skill.Key))
                {
                    failed.Add($"{skill.DisplayName} on slot {slot + 1}");
                }
            }
        });
    }
}

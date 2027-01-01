using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Window;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R090_AnyConsumableGoesIntoAnySlotTests
{
    // Either way with the mouse meets the requirement: a drag out of the skills window, or, as at the base, clicks on a
    // tile while the inventory is open, which move it on to the next entry. Every kind goes onto some slot and every slot
    // gets one; all pairs would take longer than a test may.
    [NewSkillsAcceptanceFact("R090")]
    public void TheMousePutsAnyConsumableInTheBagOntoAnySlot()
    {
        HashSet<(string, int)> all = [.. Enumerable.Range(0, InventoryConstants.QuickbarSlots).Select(slot => ("potion.mana", slot))];
        Assert.True(WindowMeasures.Unreached(["potion.mana"], all).Count == 0, "R090: the measure refuses a full set");
        all.Remove(("potion.mana", 5));
        Assert.Equal(["nothing on slot 6"], WindowMeasures.Unreached(["potion.mana"], all));
        Assert.Equal(["potion.health on no slot"], WindowMeasures.Unreached(["potion.mana", "potion.health"], all).Take(1));

        Stage.Run("R090", stage =>
        {
            SkillsWindow window = new(stage);
            IReadOnlyList<ItemDefinition> kinds = SkillsWindow.Consumables;
            Assert.True(kinds.Count > 0, "R090: the content has no consumable");
            foreach (ItemDefinition kind in kinds.Where(kind => window.InBag(kind.Key) == 0))
            {
                stage.Dev($"give {kind.Key}");
            }

            stage.Step(10);
            Assert.All(kinds, kind => Assert.True(window.InBag(kind.Key) > 0, $"R090: {kind.Key} is not in the bag"));
            string[] keys = [.. kinds.Select(kind => kind.Key)];
            HashSet<(string, int)> reached = [];

            if (window.FindKey())
            {
                WindowView view = window.Read();
                for (int i = 0; i < kinds.Count; i++)
                {
                    Drag(kinds[i], i % InventoryConstants.QuickbarSlots);
                }

                for (int slot = 0; slot < InventoryConstants.QuickbarSlots; slot++)
                {
                    Drag(kinds[0], slot);
                }

                window.Close();

                void Drag(ItemDefinition kind, int slot)
                {
                    if (window.DragOnto(view, kind.DisplayName, "item." + kind.Key, slot, QuickbarEntryKind.Item, kind.Key))
                    {
                        reached.Add((kind.Key, slot));
                    }
                }
            }

            if (WindowMeasures.Unreached(keys, reached).Count > 0)
            {
                Click(stage, window, keys, reached);
            }

            List<string> missed = WindowMeasures.Unreached(keys, reached);
            Assert.True(missed.Count == 0, "R090: neither a drag from a skills window nor clicks on the tile with the inventory open put on the server's bar: "
                + string.Join(", ", missed));
        });
    }

    // The first slot goes once round the whole cycle of skills, consumables and the empty slot. The others start on the
    // last skill, put there without the mouse, and are clicked until they hold a consumable.
    private static void Click(Stage stage, SkillsWindow window, string[] keys, HashSet<(string, int)> reached)
    {
        stage.Press(1, Keys.V);
        stage.Step(3);
        int round = SkillsWindow.Skills.Count + keys.Length + 3;
        for (int slot = 0; slot < InventoryConstants.QuickbarSlots; slot++)
        {
            if (slot > 0)
            {
                stage.Bind(slot, SkillsWindow.Skills[^1].Key);
                window.Pause();
            }

            for (int click = 0; click < round && !Done(slot); click++)
            {
                QuickbarSlotSnapshot before = window.Bar()[slot];
                window.Click(window.Tile(slot));
                if (!window.Wait(() => window.Bar()[slot] != before))
                {
                    break;
                }

                QuickbarSlotSnapshot now = window.Bar()[slot];
                if (now.Kind == QuickbarEntryKind.Item)
                {
                    reached.Add((now.Key, slot));
                }

                window.Pause();
                // The scene's own bar, from which the next click starts, follows a frame later.
                stage.StepUntil("the scene's bar", () => window.SceneHolds(slot, now.Key));
            }
        }

        bool Done(int slot) => slot == 0
            ? keys.All(key => reached.Contains((key, 0)))
            : reached.Any(pair => pair.Item2 == slot);
    }
}

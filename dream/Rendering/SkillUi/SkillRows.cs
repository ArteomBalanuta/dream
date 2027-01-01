using System.Globalization;
using Dream.Rendering.Ui;
using Dream.Rendering.Ui.Panels;
using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using Dream.Simulation.Runtime;

namespace Dream.Rendering.SkillUi;

// One skill, or one kind of consumable in the bag, with every text the window shows of it.
internal sealed record SkillsEntry(
    QuickbarEntryKind Kind,
    string Key,
    string Name,
    string Icon,
    string Initials,
    string Number,
    string Cooldown,
    string Summary,
    string Range,
    string Description);

// The texts of all rows of the skills window.
public sealed class SkillRows
{
    private readonly ContentCatalog _content;
    private readonly SkillsEntry[] _skills;
    private SkillsEntry[] _consumables = [];
    private IReadOnlyList<InventorySlotSnapshot>? _bag;

    public SkillRows()
        : this(ContentCatalog.Shipped)
    {
    }

    internal SkillRows(ContentCatalog content)
    {
        _content = content;
        _skills = [.. content.Skills.Select(Describe)];
    }

    public int Count => _skills.Length + _consumables.Length;

    internal IReadOnlyList<SkillsEntry> Skills => _skills;

    // The kinds in the bag, in the order of the bag.
    internal IReadOnlyList<SkillsEntry> Consumables => _consumables;

    // Reads the bag again only when the inventory holds another list of slots.
    internal void Refresh(PlayerInventorySnapshot? inventory)
    {
        IReadOnlyList<InventorySlotSnapshot>? bag = inventory?.Slots;
        if (ReferenceEquals(bag, _bag))
        {
            return;
        }

        _bag = bag;
        List<(ItemDefinition Item, int Count)> kinds = [];
        foreach (InventorySlotSnapshot slot in (bag ?? []).OrderBy(slot => slot.SlotIndex))
        {
            if (slot.Item is not InventoryItemSnapshot item
                || item.ItemInstanceId == 0
                || slot.IsEquipped
                || (uint)slot.SlotIndex >= (uint)BagGrid.CellCount
                || string.IsNullOrEmpty(item.ItemKind)
                || !_content.TryGetItem(item.ItemKind, out ItemDefinition definition)
                || definition.Use is null)
            {
                continue;
            }

            int at = kinds.FindIndex(kind => kind.Item.Key == definition.Key);
            int count = Math.Max(1, item.StackCount);
            if (at < 0)
            {
                kinds.Add((definition, count));
            }
            else
            {
                kinds[at] = (definition, kinds[at].Count + count);
            }
        }

        _consumables = [.. kinds.Select(kind => Describe(kind.Item, kind.Count))];
    }

    // The entry of this kind and key, or null when the window no longer lists it.
    internal SkillsEntry? Find(QuickbarEntryKind kind, string key)
    {
        SkillsEntry[] list = kind == QuickbarEntryKind.Skill ? _skills : _consumables;
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i].Key == key)
            {
                return list[i];
            }
        }

        return null;
    }

    private static SkillsEntry Describe(SkillDefinition skill)
    {
        string mana = skill.ManaCost.ToString(CultureInfo.InvariantCulture);
        string cooldown = Seconds(skill.CooldownTicks);
        return new SkillsEntry(
            QuickbarEntryKind.Skill,
            skill.Key,
            skill.DisplayName,
            skill.IconKey,
            Initials(skill.DisplayName),
            mana,
            cooldown,
            $"{mana} mana  {cooldown}",
            skill.Range > 0f ? $"Range {skill.Range.ToString("0.#", CultureInfo.InvariantCulture)} m" : string.Empty,
            skill.Description);
    }

    // A consumable costs no mana, and nothing is said about it.
    private static SkillsEntry Describe(ItemDefinition item, int count)
    {
        string cooldown = Seconds(item.Use!.CooldownTicks);
        return new SkillsEntry(
            QuickbarEntryKind.Item,
            item.Key,
            item.DisplayName,
            UiSpriteNames.Item(item.Key),
            Initials(item.DisplayName),
            count.ToString(CultureInfo.InvariantCulture),
            cooldown,
            $"Cooldown {cooldown}",
            string.Empty,
            item.Description);
    }

    private static string Seconds(int ticks) =>
        (ticks / (double)SimulationClock.AuthoritativeTicksPerSecond).ToString("0.##", CultureInfo.InvariantCulture) + " s";

    private static string Initials(string name)
    {
        Span<char> letters = stackalloc char[2];
        return new string(letters[..QuickbarPanel.WriteInitials(letters, name)]);
    }
}

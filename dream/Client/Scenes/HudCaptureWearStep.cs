using System.Globalization;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using Dream.Simulation.Runtime;

namespace Dream.Client.Scenes;

// The capture script's wear: step: entries joined by "+", each a visual id, "set.<name>" or "off.<visual id>"
// (the off hand), or "off" alone, which gives the own gear back. Pure, so the grammar is testable without a scene.
internal static class HudCaptureWearStep
{
    private const string StepPrefix = "wear:";
    private const string SetPrefix = "set.";
    private const string OffHandPrefix = "off.";

    // Any wear: text, so that a bad one reaches the step and is logged instead of being dropped.
    public static bool IsStep(string step) => step.StartsWith(StepPrefix, StringComparison.OrdinalIgnoreCase);

    // True: off, or the gear and light to show. False: why says what was refused.
    public static bool TryRead(
        string step, IEquipmentCatalog catalog, Func<string, HeldLightKind> lightOf,
        out bool off, out PlayerEquipmentVisuals gear, out HeldLightKind light, out string why)
    {
        off = false;
        gear = PlayerEquipmentVisuals.Empty;
        light = HeldLightKind.None;
        why = string.Empty;
        if (!IsStep(step))
        {
            why = $"{step} is not a wear step";
            return false;
        }

        string text = step[StepPrefix.Length..].Trim();
        if (text == "off")
        {
            off = true;
            return true;
        }

        if (text.Length == 0)
        {
            why = "no item named";
            return false;
        }

        // Every entry is read before anything is put on, so that a set goes under the single items
        // wherever it stands.
        EquipmentSet? set = null;
        Dictionary<EquipmentSlot, string> singles = [];
        string[] entries = text.Split('+', StringSplitOptions.TrimEntries);
        if (entries.Contains(string.Empty))
        {
            why = $"{text}: empty entry";
            return false;
        }

        foreach (string entry in entries)
        {
            if (entry == "off")
            {
                why = $"{text}: off stands alone";
                return false;
            }

            if (entry.StartsWith(SetPrefix, StringComparison.Ordinal))
            {
                if (!TryReadSet(entry[SetPrefix.Length..], catalog, ref set, out why))
                {
                    return false;
                }
            }
            else if (!TryReadItem(entry, catalog, singles, out why))
            {
                return false;
            }
        }

        Dictionary<EquipmentSlot, string> worn = [];
        if (set is not null)
        {
            // A set's items are sorted by id, so where it has two for a slot the first one stays.
            foreach (EquipmentItem item in set.Items.Span)
            {
                worn.TryAdd(item.Slot, item.VisualId);
            }
        }

        foreach ((EquipmentSlot slot, string id) in singles)
        {
            worn[slot] = id;
        }

        string? Of(EquipmentSlot slot) => worn.GetValueOrDefault(slot);
        gear = new(
            MainHand: Of(EquipmentSlot.MainHand), OffHand: Of(EquipmentSlot.OffHand), Head: Of(EquipmentSlot.Head),
            Body: Of(EquipmentSlot.Body), Hands: Of(EquipmentSlot.Hands), Feet: Of(EquipmentSlot.Feet),
            Legs: Of(EquipmentSlot.Legs), Back: Of(EquipmentSlot.Back), Companion: Of(EquipmentSlot.Companion));
        light = EquipmentSlots.ResolveHeldLight(LightOf(gear.MainHand), LightOf(gear.OffHand));
        return true;

        HeldLightKind LightOf(string? id) => string.IsNullOrEmpty(id) ? HeldLightKind.None : lightOf(id);
    }

    private static bool TryReadSet(string name, IEquipmentCatalog catalog, ref EquipmentSet? set, out string why)
    {
        why = string.Empty;
        if (name.Length == 0)
        {
            why = "set. names no set";
            return false;
        }

        EquipmentSet? named = catalog.Sets.FirstOrDefault(candidate => candidate.Id == name);
        if (named is null)
        {
            why = $"unknown set {name}";
            return false;
        }

        if (set is not null)
        {
            why = $"second set {name}";
            return false;
        }

        set = named;
        return true;
    }

    private static bool TryReadItem(
        string entry, IEquipmentCatalog catalog, Dictionary<EquipmentSlot, string> singles, out string why)
    {
        why = string.Empty;
        bool offHand = entry.StartsWith(OffHandPrefix, StringComparison.Ordinal);
        string id = offHand ? entry[OffHandPrefix.Length..] : entry;
        if (id.Length == 0)
        {
            why = "off. names no item";
            return false;
        }

        if (!catalog.TryGet(id, out EquipmentItem? item))
        {
            why = $"unknown id {id}";
            return false;
        }

        // The catalogue puts shields in the off hand, so without off. the item's own slot is where it shows.
        EquipmentSlot slot = item.Slot;
        if (offHand)
        {
            if (slot is not (EquipmentSlot.MainHand or EquipmentSlot.OffHand))
            {
                why = $"{item.VisualId} is not held";
                return false;
            }

            slot = EquipmentSlot.OffHand;
        }

        if (slot is EquipmentSlot.Neck or EquipmentSlot.RingLeft or EquipmentSlot.RingRight)
        {
            why = $"{item.VisualId}: nothing is drawn in the {slot} slot";
            return false;
        }

        if (!singles.TryAdd(slot, item.VisualId))
        {
            why = $"{slot}: {singles[slot]} and {item.VisualId}";
            return false;
        }

        return true;
    }
}

// The capture script's act: step: "act:<action>[:<milliseconds>]" holds a moment of an action or of a skill
// of the content, "act:off" ends it. Pure.
internal static class HudCaptureActStep
{
    private const string StepPrefix = "act:";
    private const int MaxMilliseconds = 10_000;

    // The times used when the step gives none: each one shows its action under way.
    private const int StandMilliseconds = 2000;
    private const int GaitMilliseconds = 1500;
    private const int AttackMilliseconds = 250;
    private const int UnmarkedSkillMilliseconds = 200;

    public static bool IsStep(string step) => step.StartsWith(StepPrefix, StringComparison.OrdinalIgnoreCase);

    // True: off, or the moment to hold. False: why says what was refused, and nothing else is set.
    public static bool TryRead(
        string step, ContentCatalog content, out bool off, out PreviewMoment moment, out string why)
    {
        off = false;
        moment = default;
        why = string.Empty;
        if (!IsStep(step))
        {
            why = $"{step} is not an act step";
            return false;
        }

        string[] parts = step[StepPrefix.Length..].ToLowerInvariant().Split(':', StringSplitOptions.TrimEntries);
        string word = parts[0];
        if (word.Length == 0)
        {
            why = "no action named";
            return false;
        }

        if (word == "off")
        {
            off = parts.Length == 1;
            why = off ? string.Empty : $"{step} has a part too many";
            return off;
        }

        // Matched word by word: Enum.TryParse would also take none, skill and bare numbers.
        (PreviewAction action, int milliseconds) = word switch
        {
            "stand" => (PreviewAction.Stand, StandMilliseconds),
            "walk" => (PreviewAction.Walk, GaitMilliseconds),
            "run" => (PreviewAction.Run, GaitMilliseconds),
            "sprint" => (PreviewAction.Sprint, GaitMilliseconds),
            "attack" => (PreviewAction.Attack, AttackMilliseconds),
            "runattack" => (PreviewAction.RunAttack, AttackMilliseconds),
            _ => (PreviewAction.None, 0)
        };
        string? skillKey = null;
        if (action == PreviewAction.None)
        {
            if (!content.TryGetSkill(word, out SkillDefinition skill))
            {
                why = $"unknown action {word}";
                return false;
            }

            action = PreviewAction.Skill;
            skillKey = skill.Key;
            milliseconds = skill.Timing.HasMarks
                ? (int)Math.Round(skill.Timing.EndTick * 500.0 / SimulationClock.AuthoritativeTicksPerSecond)
                : UnmarkedSkillMilliseconds;
        }

        if (parts.Length > 2)
        {
            why = $"{step} has a part too many";
            return false;
        }

        if (parts.Length == 2
            && (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out milliseconds)
                || milliseconds > MaxMilliseconds))
        {
            why = $"{parts[1]} is not 0 to {MaxMilliseconds} ms";
            return false;
        }

        moment = new PreviewMoment(action, milliseconds / 1000f, skillKey);
        return true;
    }
}

// The capture script's crowd: step: "crowd:<n>" asks for n added players, 0 for none. Pure.
internal static class HudCaptureCrowdStep
{
    public const int MaxPlayers = 8;

    private const string StepPrefix = "crowd:";

    public static bool IsStep(string step) => step.StartsWith(StepPrefix, StringComparison.OrdinalIgnoreCase);

    public static bool TryRead(string step, out int players, out string why)
    {
        players = 0;
        why = string.Empty;
        if (!IsStep(step))
        {
            why = $"{step} is not a crowd step";
            return false;
        }

        string text = step[StepPrefix.Length..].Trim();
        if (text.Length == 0)
        {
            why = "no number given";
            return false;
        }

        if (text.Contains(':'))
        {
            why = $"{step} has a part too many";
            return false;
        }

        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number > MaxPlayers)
        {
            why = $"{text} is not 0 to {MaxPlayers}";
            return false;
        }

        players = number;
        return true;
    }
}

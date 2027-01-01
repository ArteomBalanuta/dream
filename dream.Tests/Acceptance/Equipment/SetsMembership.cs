namespace Dream.Tests.Acceptance.Equipment;

/// <summary>Holds a catalogue's sets against the four sets of D-28, by ids alone.</summary>
internal static class SetsMembership
{
    public static readonly System.Collections.Generic.IReadOnlyDictionary<string, string[]> Expected =
        new System.Collections.Generic.Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["leather"] =
            [
                "worn.head.leather-cap", "worn.body.leather-vest", "worn.hands.leather-gloves",
                "worn.legs.leather-leggings", "worn.feet.leather-boots", "worn.back.travel-cloak",
            ],
            ["iron"] =
            [
                "worn.head.iron-helm", "worn.body.chain-hauberk", "worn.hands.iron-gauntlets",
                "worn.legs.chain-chausses", "worn.legs.plated-leggings", "worn.feet.iron-boots",
                "worn.back.hooded-cloak",
            ],
            ["plate"] =
            [
                "worn.head.greathelm", "worn.body.plate-cuirass", "worn.hands.plate-gauntlets",
                "worn.legs.plate-greaves", "worn.feet.plate-sabatons", "worn.back.grave-mantle",
            ],
            ["sorcerer"] =
            [
                "worn.head.sorcerer-crown", "worn.body.sorcerer-regalia", "worn.hands.sorcerer-gauntlets",
                "worn.legs.sorcerer-greaves", "worn.feet.sorcerer-sabatons", "worn.back.sorcerer-mantle",
            ],
        };

    /// <summary>
    /// What is wrong with these sets and with the set each item says it belongs to; empty when both are as D-28 says.
    /// </summary>
    public static System.Collections.Generic.List<string> Faults(
        System.Collections.Generic.IReadOnlyList<(string Id, string[] Members)> sets,
        System.Collections.Generic.IReadOnlyList<(string VisualId, string? SetId)> items)
    {
        var faults = new System.Collections.Generic.List<string>();
        var ids = string.Join(", ", sets.Select(set => set.Id).Order(StringComparer.Ordinal));
        if (sets.Count != Expected.Count || !Expected.Keys.All(id => sets.Any(set => set.Id == id)))
        {
            faults.Add($"{Expected.Count} sets expected (iron, leather, plate, sorcerer), {sets.Count} found: [{ids}]");
        }

        foreach (var (id, members) in sets)
        {
            if (!Expected.TryGetValue(id, out var expected)) continue;
            var missing = expected.Except(members).ToArray();
            var extra = members.Except(expected).ToArray();
            if (missing.Length > 0) faults.Add($"set {id} lacks {string.Join(", ", missing)}");
            if (extra.Length > 0) faults.Add($"set {id} has {string.Join(", ", extra)}, which are not its members");
            if (members.Length != members.Distinct().Count()) faults.Add($"set {id} lists an item twice");
        }

        var setOf = Expected.SelectMany(set => set.Value.Select(item => (item, set.Key)))
            .ToDictionary(pair => pair.item, pair => pair.Key, StringComparer.Ordinal);
        foreach (var (visualId, setId) in items)
        {
            var expected = setOf.GetValueOrDefault(visualId);
            if (setId != expected) faults.Add($"{visualId} says set {setId ?? "none"}, {expected ?? "none"} expected");
        }

        var unknown = setOf.Keys.Except(items.Select(item => item.VisualId)).ToArray();
        if (unknown.Length > 0) faults.Add($"the catalogue does not know {string.Join(", ", unknown)}");
        return faults;
    }
}

using Dream.Multiplayer.Protocol;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.Inventory;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Basics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R139: each of the eight is accepted and hits with every kind of weapon that ships and with bare hands.
public sealed class R139_SkillsWorkWithEveryWeaponAndNoneTests
{
    private const string BareHands = "bare hands";
    private const int OffHandSlot = 101;

    // One weapon of each kind in items.json (the author's own reading of "kind": the shape of what is held).
    private static readonly string[] Weapons =
    [
        "gear.iron-dagger", "gear.long-sword", "gear.greatsword", "gear.battle-axe", "gear.flanged-mace",
        "gear.war-hammer", "gear.hunting-spear", "gear.long-bow", "gear.ash-staff", BareHands
    ];

    [NewSkillsAcceptanceFact("R139")]
    public void EachSkillIsAcceptedAndHitsWithEveryKindOfWeaponAndWithNone()
    {
        Basic.None("R139: the measure refuses a good example", Problems("skill.example", "", SkillKind.RingBurst, 1));
        Basic.None("R139: the measure refuses a good example", Problems("skill.example", "", SkillKind.Shout, 0));

        Dictionary<string, List<string>> problems = [];
        Arena.Run("R139", arena =>
        {
            EnemyActor? enemy = null;
            int number = 0;
            foreach (string weapon in Weapons)
            {
                Fighter caster = arena.Join($"r139-{number++}", Basic.Origin);
                Hold(arena, caster, weapon);
                enemy ??= arena.Enemy(Basic.Ground(-20f, 0f));
                foreach ((string key, _) in Basic.Eight)
                {
                    SkillDefinition row = Basic.Row("R139", key);
                    arena.Hold(enemy, Basic.Near(row));
                    caster.Refresh();
                    arena.Hits.Clear();
                    Answer answer = Basic.Cast(caster, row);
                    if (answer.Accepted)
                    {
                        Basic.Finish(arena, row, answer.Start);
                    }

                    foreach (string problem in Problems(key, answer.Accepted ? "" : Basic.Said(answer), row.Kind,
                        arena.HitsOn(enemy).Count()))
                    {
                        if (!problems.TryGetValue(problem, out List<string>? with))
                        {
                            problems[problem] = with = [];
                        }

                        with.Add(weapon);
                    }
                }

                caster.Leave();
            }
        });

        // One line per fault, with the weapons it happened with.
        Basic.None("R139", [.. problems.Select(p => $"{p.Key} (with {string.Join(", ", p.Value)})")]);
    }

    // refused: "" when the server accepted the cast. War Cry strikes nobody.
    private static List<string> Problems(string key, string refused, SkillKind kind, int hits)
    {
        if (refused.Length > 0)
        {
            return [$"{key} was not accepted: {refused}"];
        }

        return kind != SkillKind.Shout && hits == 0 ? [$"{key} hit nothing"] : [];
    }

    // Puts the weapon into the main hand, or empties both hands, and looks that it is so.
    private static void Hold(Arena arena, Fighter fighter, string weapon)
    {
        PlayerInventorySnapshot Bag() => arena.World.TryCaptureInventorySnapshot(fighter.Session)!.Value;
        if (weapon == BareHands)
        {
            if (Bag().EquippedSlot is { Item: not null } main)
            {
                Unequip(arena, fighter, main.SlotIndex);
            }

            if (Bag().Equipment?.Any(slot => slot.SlotIndex == OffHandSlot && slot.Item != null) == true)
            {
                Unequip(arena, fighter, OffHandSlot);
            }

            Assert.True(Bag().EquippedSlot?.Item == null, "R139: the main hand could not be emptied");
            return;
        }

        (bool given, string message) = arena.World.DevGive(fighter.Session, weapon, null, 1);
        Assert.True(given, $"R139: {message}");
        int slot = Bag().Slots.First(s => s.Item?.ItemKind == weapon).SlotIndex;
        Answer answer = fighter.Send((IPlayerActionPayload)arena.Late.Make(arena.Late.Type("InventoryEquipIntent"), slot));
        Assert.True(Bag().EquippedSlot?.Item?.ItemKind == weapon, $"R139: {weapon} could not be put into the hand: {Basic.Said(answer)}");
    }

    private static void Unequip(Arena arena, Fighter fighter, int slot) =>
        fighter.Send((IPlayerActionPayload)arena.Late.Make(arena.Late.Type("InventoryUnequipIntent"), slot));
}

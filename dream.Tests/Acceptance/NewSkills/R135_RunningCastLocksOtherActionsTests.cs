using Dream.Multiplayer.Protocol;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.Inventory;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Lock;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R135, as D-20 decides it: until the last strike (Whirlwind: until its second turn is over) attacks do not start and
// skills are refused as "still casting" and cost nothing; potions and Mend work; in the follow-through both start.
// Bolt, Mend and Cleave lock nothing.
public sealed class R135_RunningCastLocksOtherActionsTests
{
    private const string Id = "R135";

    private const string Potion = "potion.health";

    private static readonly Vector3 From = new(44.5f, 1.5f, 40.5f);

    [NewSkillsAcceptanceFact(Id)]
    public void ARunningWhirlwindLocksAttacksAndSkillsUntilItsTurnsAreOver()
    {
        Measures.Proves(Id, OffStrike([10, 30], [10, 30], 0, 52), OffStrike([10, 17, 30], [10, 30], 0, 52));

        Arena.Run(Id, arena =>
        {
            SkillDefinition whirlwind = Casts.Row(Id, "skill.whirlwind");
            int lockTicks = whirlwind.Timing.LockTicks;
            int[] strikes = [.. whirlwind.Timing.Marks.ToArray().Where(m => m.Kind == SkillMarkKind.Strike).Select(m => m.Tick)];
            arena.Join("watcher", Casts.Aside);
            Fighter caster = arena.Join("caster", From);
            // Within reach of the bare hand that attacks.
            EnemyActor enemy = arena.Enemy(new Vector3(From.X, 1f, From.Z + 1.3f));

            int before = arena.HitsOn(enemy).Count();
            caster.Attack = true;
            arena.Step(8);
            caster.Attack = false;
            Assert.True(arena.HitsOn(enemy).Count() > before, $"{Id}: nothing to look at, an attack without a cast hits nobody");
            arena.Step(128);

            (bool given, string message) = arena.World.DevGive(caster.Session, Potion, null, 1);
            Assert.True(given, $"{Id}: {message}");
            caster.Refresh();
            caster.Combatant.Health.SetAuthoritativeState(caster.Combatant.Health.MaxHealth - 60, caster.Combatant.Health.MaxHealth);
            List<string> wrong = [];

            ulong start = caster.MustCast(whirlwind.Key, Vector3.UnitZ);
            caster.Attack = true;
            foreach (string key in new[] { "skill.bolt", "skill.cleave", "skill.ground-slam" })
            {
                int mana = caster.Combatant.CurrentMana;
                Answer refused = caster.Cast(key, Vector3.UnitZ);
                if (refused.Accepted || refused.Reason != CastChecks.Say(CastRefusal.StillCasting))
                {
                    wrong.Add($"{key} during Whirlwind was {(refused.Accepted ? "accepted" : $"answered \"{refused.Reason}\"")}");
                }
                else if (caster.Combatant.CurrentMana < mana || !caster.IsReady(key))
                {
                    wrong.Add($"the refused {key} cost mana or started a cooldown");
                }
            }

            Answer mend = caster.Cast("skill.mend");
            if (!mend.Accepted)
            {
                wrong.Add($"Mend during Whirlwind was refused: {mend.Reason}");
            }

            int health = caster.Combatant.Health.CurrentHealth;
            Answer drunk = Drink(arena, caster);
            if (!drunk.Accepted || caster.Combatant.Health.CurrentHealth <= health)
            {
                wrong.Add($"a potion during Whirlwind did not work: {drunk.Reason}");
            }

            Assert.True(arena.Tick < start + (ulong)lockTicks, $"{Id}: the answers took longer than Whirlwind's lock");
            Casts.StepTo(arena, start, lockTicks);
            caster.Attack = false;
            arena.Step();
            int[] during = [.. arena.HitsOn(enemy).Where(h => h.Tick > start).Select(h => (int)(h.Tick - start))];
            if (OffStrike(during, strikes, 0, lockTicks) is string attacked)
            {
                wrong.Add(attacked);
            }

            // The follow-through: an attack starts, and so does a skill.
            caster.Attack = true;
            arena.Step(10);
            caster.Attack = false;
            if (!arena.HitsOn(enemy).Any(h => h.Tick > start + (ulong)lockTicks && !strikes.Contains((int)(h.Tick - start))))
            {
                wrong.Add("no attack started in the follow-through");
            }

            Answer after = caster.Cast("skill.bolt", Vector3.UnitZ);
            if (!after.Accepted)
            {
                wrong.Add($"skill.bolt in the follow-through was refused: {after.Reason}");
            }

            // The old three lock nothing: right after a Bolt and a Cleave the next is accepted.
            arena.Step(whirlwind.Timing.EndTick);
            caster.Refresh();
            caster.MustCast("skill.bolt", Vector3.UnitZ);
            Answer next = caster.Cast("skill.cleave", Vector3.UnitZ);
            Answer then = caster.Cast("skill.ground-slam", Vector3.UnitZ);
            if (!next.Accepted || !then.Accepted)
            {
                wrong.Add($"after Bolt and Cleave a skill was refused: {next.Reason}{then.Reason}");
            }

            Assert.True(wrong.Count == 0, $"{Id}: {string.Join("; ", wrong)}");
        });
    }

    // Hits during the lock on a tick that is no strike of the running cast come from an attack.
    private static string? OffStrike(IReadOnlyList<int> hits, IReadOnlyList<int> strikes, int from, int lockTicks)
    {
        int[] other = [.. hits.Where(age => age > from && age <= lockTicks && !strikes.Contains(age))];
        return other.Length == 0 ? null : $"an attack started during the lock and hit on ticks [{string.Join(", ", other)}]";
    }

    private static Answer Drink(Arena arena, Fighter caster)
    {
        object inventory = arena.Late.Get(arena.World, "_inventory")!;
        var snapshot = (PlayerInventorySnapshot)arena.Late.Call(inventory, "BuildSnapshot", caster.Seat.CharacterKey.Value)!;
        InventorySlotSnapshot slot = snapshot.Slots.First(s => s.Item?.ItemKind == Potion);
        return caster.Send((IPlayerActionPayload)arena.Late.Make(typeof(ItemUseIntent), slot.SlotIndex, slot.Item!.Value.ItemInstanceId));
    }
}

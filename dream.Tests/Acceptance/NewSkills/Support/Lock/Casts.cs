using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Lock;

// How a cast is ended before its last mark.
internal enum Cut
{
    Death,
    LeavingCombat,
    Disconnect
}

// What the tests of the lock and of cut casts arrange alike.
internal static class Casts
{
    // Where the watcher stands: the first player, near whom enemies are spawned, out of every skill's way.
    public static readonly Vector3 Aside = new(36.5f, 1.5f, 36.5f);

    // Where enemies wait that no longer matter to a trial.
    public static readonly Vector3 Away = new(50f, 1f, 50f);

    public static SkillDefinition Row(string id, string skill)
    {
        Assert.True(ContentCatalog.Shipped.TryGetSkill(skill, out SkillDefinition row), $"{id}: the content has no {skill}");
        return row;
    }

    // Steps until this many ticks have passed since the start of a cast.
    public static void StepTo(Arena arena, ulong start, int age)
    {
        while (arena.Tick < start + (ulong)age)
        {
            arena.Step();
        }
    }

    public static void Apply(Cut cut, Fighter caster)
    {
        switch (cut)
        {
            case Cut.Death:
                caster.Combatant.Health.ApplyDamage(caster.Combatant.Health.CurrentHealth);
                break;
            case Cut.LeavingCombat:
                caster.Mode = Dream.Simulation.Players.PlayerInteractionMode.Building;
                break;
            default:
                caster.Leave();
                break;
        }
    }

    // A new player casts, is cut at the given age (or not at all), and the ages of the hits on the enemy are returned.
    // The player is gone afterwards.
    public static int[] HitAges(Arena arena, string name, Vector3 at, string skill, EnemyActor enemy, Vector3? target,
        Cut? cut, int cutAge, int watchedTicks)
    {
        Fighter caster = arena.Join(name, at);
        ulong start = caster.MustCast(skill, Vector3.UnitZ, target);
        bool gone = false;
        if (cut is Cut how)
        {
            Assert.True(arena.Tick <= start + (ulong)cutAge, $"{arena.Late.Id}: the answer to {skill} came after tick {cutAge}");
            StepTo(arena, start, cutAge);
            Apply(how, caster);
            gone = how == Cut.Disconnect;
            arena.Step(Measures.CutLeeway);
            if (how == Cut.LeavingCombat)
            {
                Assert.True(caster.Body.InteractionMode != Dream.Simulation.Players.PlayerInteractionMode.Combat,
                    $"{arena.Late.Id}: the server did not take the player out of Combat mode");
            }
        }

        StepTo(arena, start, watchedTicks);
        int[] ages = [.. arena.HitsOn(enemy).Where(hit => hit.Tick >= start).Select(hit => (int)(hit.Tick - start))];
        if (!gone)
        {
            caster.Leave();
        }

        return ages;
    }

    // One way of ending a cast, tried in Whirlwind before its first strike and between its two, against a cast left alone.
    // Returns what was wrong.
    public static List<string> CutWhirlwind(Arena arena, Cut cut)
    {
        SkillDefinition whirlwind = Row(arena.Late.Id, "skill.whirlwind");
        int watched = whirlwind.Timing.EndTick + 8;
        Vector3 at = new(44.5f, 1.5f, 42.5f);
        arena.Join("watcher", Aside);
        EnemyActor enemy = arena.Enemy(new Vector3(at.X, 1f, at.Z + (whirlwind.Radius * 0.6f)));
        int[] control = HitAges(arena, "control", at, whirlwind.Key, enemy, null, null, 0, watched);

        // Between the first strike and the second (ticks 10 and 30 as shipped), and well before the first.
        int[] strikes = [.. whirlwind.Timing.Marks.ToArray()
            .Where(mark => mark.Kind == Dream.Simulation.SkillContracts.SkillMarkKind.Strike).Select(mark => mark.Tick)];
        Assert.True(strikes.Length >= 2, $"{arena.Late.Id}: Whirlwind has fewer than two strikes in the content");
        List<string> wrong = [];
        foreach (int cutAge in new[] { strikes[0] / 2, (strikes[0] + strikes[1]) / 2 })
        {
            int[] ages = HitAges(arena, $"cut{cutAge}", at, whirlwind.Key, enemy, null, cut, cutAge, watched);
            if (Measures.HitsAfterCut(control, ages, cutAge) is string fault)
            {
                wrong.Add(fault);
            }
        }

        return wrong;
    }
}

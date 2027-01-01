using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Strikes;

// A figure that is held still, by the place of its feet. Meant: the cast has to hit it.
internal readonly record struct Spot(string Name, Vector3 Ground, bool Meant);

// What one cast did to one figure: the ticks, counted from the start of the cast, on which it lost health.
internal sealed record Struck(Spot Spot, IReadOnlyList<int> Ages);

// Why the server refused the cast ("" when it took it), and what happened to every figure.
internal sealed record Outcome(string Refusal, IReadOnlyList<Struck> Figures);

// One cast on open ground against figures that stand still, and measures of what it did to them.
internal static class Field
{
    // The shipped ground is flat for more than 8 m on all sides of this point.
    public static readonly Vector3 Ground = new(44.5f, 1f, 44.5f);

    // Every cast aims this way, the direction a command faces unless it is changed.
    public static readonly Vector3 Ahead = Vector3.UnitZ;

    private static readonly Vector3 Side = Vector3.UnitX;

    // The body's centre: half a metre above the ground it stands on.
    private static readonly Vector3 Start = Ground + new Vector3(0f, 0.5f, 0f);

    // Where figures wait that are not to be in place yet: out of reach of every cast made here.
    private static readonly Vector3 Waiting = new(50.5f, 1f, 50.5f);

    // Ticks watched after the last mark, so that a hit that comes too late is seen as one. The author's own.
    private const int Watched = 16;

    public static SkillDefinition Skill(string id, string key)
    {
        Assert.True(ContentCatalog.Shipped.TryGetSkill(key, out SkillDefinition? skill) && skill != null, $"{id}: the content has no {key}");
        return skill!;
    }

    public static Spot At(string name, float ahead, float side = 0f, bool meant = true) =>
        new(name, Ground + (Ahead * ahead) + (Side * side), meant);

    // Eight figures round a place, one every 45 degrees.
    public static IEnumerable<Spot> Around(Vector3 centre, float distance, bool meant)
    {
        for (int i = 0; i < 8; i++)
        {
            float angle = i * MathF.Tau / 8f;
            yield return new Spot(
                $"{distance:0.0} m at {i * 45} degrees",
                centre + new Vector3(MathF.Sin(angle) * distance, 0f, MathF.Cos(angle) * distance),
                meant);
        }
    }

    // Casts once in an arena of its own.
    public static Outcome Cast(string id, SkillDefinition skill, IReadOnlyList<Spot> spots, Vector3? target = null, int inPlaceAt = 0)
    {
        Outcome? outcome = null;
        Arena.Run(id, arena => outcome = CastIn(arena, Caster(arena), skill, spots, target, inPlaceAt));
        return outcome!;
    }

    public static Fighter Caster(Arena arena) => arena.Join("caster", Start);

    // Casts once and watches until well after the last mark. target: the place on the ground a cast names. inPlaceAt:
    // the age at which the figures come to their places, for a cast whose way they must not stand in. The arena can be
    // used again: the caster is put back and made ready first, and the figures are sent away afterwards.
    public static Outcome CastIn(
        Arena arena, Fighter caster, SkillDefinition skill, IReadOnlyList<Spot> spots, Vector3? target = null, int inPlaceAt = 0)
    {
        caster.Refresh();
        caster.Place(Start);
        EnemyActor[] figures = [.. spots.Select(spot => arena.Enemy(inPlaceAt > 0 ? Waiting : spot.Ground))];
        arena.Step(2);
        Answer answer = caster.Cast(skill.Key, Ahead, target);
        Outcome outcome;
        if (!answer.Accepted || answer.Start == 0)
        {
            string why = answer.Raw == null ? "no answer" : answer.Accepted ? "no cooldown began" : answer.Reason;
            outcome = new Outcome(why, [.. spots.Select(spot => new Struck(spot, []))]);
        }
        else
        {
            if (inPlaceAt > 0)
            {
                while (arena.Tick < answer.Start + (ulong)inPlaceAt)
                {
                    arena.Step();
                }

                for (int i = 0; i < figures.Length; i++)
                {
                    arena.Hold(figures[i], spots[i].Ground);
                }
            }

            while (arena.Tick < answer.Start + (ulong)(skill.Timing.EndTick + Watched))
            {
                arena.Step();
            }

            outcome = new Outcome("", [.. spots.Select((spot, i) => new Struck(
                spot, [.. arena.HitsOn(figures[i]).Select(hit => (int)((long)hit.Tick - (long)answer.Start))]))]);
        }

        foreach (EnemyActor figure in figures)
        {
            arena.Hold(figure, Waiting);
        }

        return outcome;
    }

    // The same for a cast that has to be taken.
    public static IReadOnlyList<Struck> MustCast(string id, SkillDefinition skill, IReadOnlyList<Spot> spots, Vector3? target = null, int inPlaceAt = 0)
    {
        Outcome outcome = Cast(id, skill, spots, target, inPlaceAt);
        Assert.True(outcome.Refusal.Length == 0, $"{id}: the server refused {skill.Key}: {outcome.Refusal}");
        return outcome.Figures;
    }

    // Who should have been hit and was not, and the other way round.
    public static List<string> Reach(IReadOnlyList<Struck> figures)
    {
        List<string> faults = [];
        if (!figures.Any(f => f.Spot.Meant))
        {
            faults.Add("no figure stood where the cast has to hit");
        }

        string missed = string.Join(", ", figures.Where(f => f.Spot.Meant && f.Ages.Count == 0).Select(f => f.Spot.Name));
        if (missed.Length > 0)
        {
            faults.Add($"not hit: {missed}");
        }

        string wrong = string.Join(", ", figures.Where(f => !f.Spot.Meant && f.Ages.Count > 0).Select(f => f.Spot.Name));
        if (wrong.Length > 0)
        {
            faults.Add($"hit although out of reach: {wrong}");
        }

        return faults;
    }

    // A made-up result for trying a measure.
    public static Struck Example(bool meant, params int[] ages) =>
        new(new Spot(meant ? "made-up target" : "made-up bystander", Ground, meant), ages);

    public static void NoFaults(string id, IReadOnlyList<string> faults) =>
        Assert.True(faults.Count == 0, $"{id}: {string.Join("; ", faults)}");
}

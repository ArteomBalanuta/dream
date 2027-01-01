using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Lock;

// The judgements of this folder's tests, over plain data: each returns what is wrong, or null. Every test first shows
// that its judgement accepts a made-up good example and refuses a bad one. All bars here are the author's own, lenient.
internal static class Measures
{
    // Ticks a death, a change of mode or a lost connection may take to reach the server's strikes.
    public const int CutLeeway = 2;

    // Share of the free way that a walking caster covers at least.
    private const float WalkShare = 0.8f;

    // Metres by which two bodies may differ and still count as not moved by the input.
    private const float Still = 0.15f;

    // Metres covered in the follow-through that show walking: in 8 ticks a run covers nearly twice this.
    private const float Walked = 0.2f;

    // control: the ticks after the start on which a cast left alone hit; cut: those of the cast that was ended.
    public static string? HitsAfterCut(IReadOnlyList<int> control, IReadOnlyList<int> cut, int cutAge)
    {
        if (!control.Any(age => age > cutAge + CutLeeway))
        {
            return $"nothing to look at: a cast left alone hits on ticks [{string.Join(", ", control)}], none after tick {cutAge}";
        }

        if (control.Any(age => age <= cutAge) && !cut.Any(age => age <= cutAge))
        {
            return $"the cast ended at tick {cutAge} had hit nobody by then, though one left alone had";
        }

        int[] late = [.. cut.Where(age => age > cutAge + CutLeeway)];
        return late.Length == 0 ? null : $"ended at tick {cutAge}, it still hit on ticks [{string.Join(", ", late)}]";
    }

    public static string? WalkTooShort(string how, float casting, float free) =>
        free < 0.5f ? $"nothing to look at: {how} without a cast covered only {free:0.00} m"
        : casting >= free * WalkShare ? null
        : $"{how} during Whirlwind covered {casting:0.00} m, without it {free:0.00} m";

    // idle and pushed: the body by tick after the start, without input and with walking and jumping held.
    public static string? NotHeld(string skill, IReadOnlyDictionary<int, Vector3> idle,
        IReadOnlyDictionary<int, Vector3> pushed, int lockTicks)
    {
        int[] ages = [.. idle.Keys.Where(age => age <= lockTicks && pushed.ContainsKey(age)).Order()];
        if (ages.Length < 2 || !pushed.TryGetValue(lockTicks, out Vector3 free))
        {
            return $"{skill}: nothing to look at, {ages.Length} ticks of the lock were seen";
        }

        float moved = ages.Max(age => (pushed[age] - idle[age]).Length);
        if (moved > Still)
        {
            return $"{skill}: input moved the caster {moved:0.00} m during the lock";
        }

        Vector3 way = pushed.Where(p => p.Key > lockTicks).OrderByDescending(p => p.Key).Select(p => p.Value)
            .DefaultIfEmpty(free).First() - free;
        float walked = new Vector2(way.X, way.Z).Length;
        return walked >= Walked ? null : $"{skill}: the caster walked only {walked:0.00} m after the last strike";
    }

    // What a cast that was ended early left behind. regenerated: the most mana that can have come back by itself.
    public static string? GivenBack(int manaBefore, int manaAfter, int cost, int regenerated, bool cooldownRunning)
    {
        if (manaAfter > manaBefore - cost + regenerated)
        {
            return $"mana went from {manaBefore} to {manaAfter}, the cost of {cost} did not stay spent";
        }

        return cooldownRunning ? null : "the cooldown no longer runs";
    }

    public static void Proves(string id, string? good, string? bad)
    {
        Assert.True(good == null, $"{id}: the measure refuses a good example: {good}");
        Assert.True(bad != null, $"{id}: the measure accepts a bad example");
    }
}

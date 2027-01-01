using Dream.Multiplayer.Sessions;
using Dream.Simulation.Players;
using Dream.Simulation.Enemies;
using Dream.Simulation.Content;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Prediction;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R060 with D-11: a leap whose caster leaves Combat mode in the air goes on to its landing and hits nothing; on death the
// body falls where it is; after a disconnect the saved place is the take-off.
public sealed class R060_LeapWithoutCombatModeLandsWithoutHitsTests
{
    private const string Leap = "skill.leap-slam";

    private static readonly Vector3 TakeOff = new(44.5f, 1.5f, 44.5f);

    // 6 m away, inside the range of 7 m.
    private static readonly Vector3 Landing = new(50.5f, 1f, 44.5f);

    // Beside the landing: inside the strike's radius of 2.5 m, and not in the way.
    private static readonly Vector3 Beside = new(50.5f, 1f, 46f);

    // Own readings, in metres: how near counts as arrived at a place, and how far a body may drift after its push ends.
    private const float Arrived = 0.6f;
    private const float Drift = 1.5f;

    [NewSkillsAcceptanceFact("R060")]
    public void Leaving_Combat_mode_in_the_air_lands_without_a_hit()
    {
        Assert.True(LandedWithoutHits(Landing, hits: 0), "R060: the measure refuses a landing without a hit");
        Assert.False(LandedWithoutHits(Landing, hits: 1), "R060: the measure lets a hit pass");
        Assert.False(LandedWithoutHits(TakeOff + new Vector3(3f, 0f, 0f), hits: 0), "R060: the measure lets a leap stopped half way pass");

        Arena.Run("R060", arena =>
        {
            (Fighter fighter, EnemyActor enemy) = Stand(arena);

            // Uncut, the same leap hits the enemy: otherwise no hit would say nothing.
            ulong start = fighter.MustCast(Leap, target: Landing);
            RunOut(arena, start);
            Assert.True(arena.HitsOn(enemy).Any(), "R060: an uncut leap did not hit the enemy beside its landing, so nothing can be judged");

            fighter.Place(TakeOff);
            fighter.Refresh();
            int before = arena.HitsOn(enemy).Count();
            start = TakeFlight(arena, fighter);
            fighter.Mode = PlayerInteractionMode.Building;
            RunOut(arena, start);

            int hits = arena.HitsOn(enemy).Count() - before;
            Assert.True(LandedWithoutHits(fighter.Position, hits), $"R060: after leaving Combat mode in the air the body is "
                + $"{Measures.Flat(fighter.Position, Landing):0.00} m from the landing and the leap hit {hits} times");
        });
    }

    [NewSkillsAcceptanceFact("R060")]
    public void Death_in_the_air_lets_the_body_fall()
    {
        Vector3 midair = TakeOff + new Vector3(2.5f, 1f, 0f);
        Assert.True(Fell(midair, TakeOff + new Vector3(3f, 0f, 0f)), "R060: the measure refuses a body that fell");
        Assert.False(Fell(midair, Landing), "R060: the measure lets a dead body fly on to the landing");
        Assert.False(Fell(midair, midair), "R060: the measure lets a dead body hang in the air");

        Arena.Run("R060", arena =>
        {
            (Fighter fighter, EnemyActor enemy) = Stand(arena);
            ulong start = TakeFlight(arena, fighter);
            Vector3 died = fighter.Position;
            fighter.Combatant.Health.SetAuthoritativeState(0, fighter.Combatant.Health.MaxHealth);
            RunOut(arena, start);

            Assert.True(!arena.HitsOn(enemy).Any(), $"R060: a caster killed in the air still hit {arena.HitsOn(enemy).Count()} times");
            Assert.True(Fell(died, fighter.Position), $"R060: killed at {died} in the air, the body ended at {fighter.Position} and not below that place");
        });
    }

    [NewSkillsAcceptanceFact("R060")]
    public void A_disconnect_in_the_air_saves_the_take_off()
    {
        Assert.True(Measures.Flat(TakeOff, TakeOff) <= Arrived && Measures.Flat(Landing, TakeOff) > Arrived,
            "R060: the measure does not tell the take-off from the landing");

        Arena.Run("R060", arena =>
        {
            (Fighter fighter, _) = Stand(arena);

            // A second player keeps the server's world busy while the caster is away.
            arena.Join("witness", new Vector3(44.5f, 1.5f, 40.5f));
            TakeFlight(arena, fighter);
            fighter.Leave();
            arena.Step(10);
            Fighter back = arena.Join("leaper");
            arena.Step(20);

            Assert.True(Measures.Flat(back.Position, TakeOff) <= Arrived,
                $"R060: back after a disconnect in the air, the player stands {Measures.Flat(back.Position, TakeOff):0.00} m from the take-off");
        });
    }

    private static (Fighter, EnemyActor) Stand(Arena arena)
    {
        Fighter fighter = arena.Join("leaper", TakeOff);
        fighter.SteadyDamage();
        return (fighter, arena.Enemy(Beside));
    }

    // Casts the leap and steps to the middle of its way. The body must be well under way there.
    private static ulong TakeFlight(Arena arena, Fighter fighter)
    {
        ulong start = fighter.MustCast(Leap, target: Landing);
        SkillTiming timing = SkillTiming.Of(Leap);
        ulong middle = start + (ulong)((timing.TickOf(SkillMarkKind.Depart) + timing.TickOf(SkillMarkKind.Arrive)) / 2);
        while (arena.Tick < middle)
        {
            arena.Step();
        }

        float went = Measures.Flat(fighter.Position, TakeOff);
        Assert.True(went > 1f && went < 5f, $"R060: half way through the leap the body had gone {went:0.00} m of 6, so it is not in the air");
        return start;
    }

    // Past the last mark, and long enough for a falling body.
    private static void RunOut(Arena arena, ulong start)
    {
        ulong end = start + (ulong)SkillTiming.Of(Leap).EndTick + 64;
        while (arena.Tick < end)
        {
            arena.Step();
        }
    }

    private static bool LandedWithoutHits(Vector3 body, int hits) => hits == 0 && Measures.Flat(body, Landing) <= Arrived;

    private static bool Fell(Vector3 died, Vector3 end) =>
        end.Y <= TakeOff.Y + 0.2f && Measures.Flat(end, died) <= Drift && Measures.Flat(end, Landing) > Arrived;
}

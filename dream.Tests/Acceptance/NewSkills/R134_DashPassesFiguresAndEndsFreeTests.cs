using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Prediction;
using Dream.Simulation.Enemies;
using Dream.Simulation.SkillContracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R134 with D-19: a dash passes through enemies and other players, hits each enemy once and ends at a free place.
public sealed class R134_DashPassesFiguresAndEndsFreeTests
{
    private const string Dash = "skill.dash-strike";

    private static readonly Vector3 Home = new(44.5f, 1.5f, 44.5f);

    // Two enemies on the way of 5 m, and another player where it ends.
    private static readonly Vector3 First = new(46f, 1f, 44.5f);
    private static readonly Vector3 Second = new(46.9f, 1f, 44.5f);
    private static readonly Vector3 Other = new(49.5f, 1.5f, 44.5f);

    [NewSkillsAcceptanceFact("R134")]
    public void A_dash_goes_through_figures_hits_each_once_and_ends_free()
    {
        Assert.True(PassedAndFree(new Vector3(48.4f, 1.5f, 44.5f)), "R134: the measure refuses a free place behind the enemies");
        Assert.False(PassedAndFree(new Vector3(45.1f, 1.5f, 44.5f)), "R134: the measure lets a dash that stops at the first enemy pass");
        Assert.False(PassedAndFree(new Vector3(47.3f, 1.5f, 44.5f)), "R134: the measure lets a body inside an enemy pass");
        Assert.False(PassedAndFree(new Vector3(49.2f, 1.5f, 44.5f)), "R134: the measure lets a body inside a player pass");

        Arena.Run("R134", arena =>
        {
            Fighter fighter = arena.Join("dasher", Home);
            Fighter other = arena.Join("bystander", Other);
            fighter.SteadyDamage();
            EnemyActor first = arena.Enemy(First);
            EnemyActor second = arena.Enemy(Second);

            ulong start = fighter.MustCast(Dash, aim: Vector3.UnitX);
            arena.Step(SkillTiming.Of(Dash).EndTick + 1);

            List<string> wrong = [];
            int firstHits = arena.HitsOn(first).Count(h => h.Tick >= start);
            int secondHits = arena.HitsOn(second).Count(h => h.Tick >= start);
            if (firstHits != 1 || secondHits != 1)
            {
                wrong.Add($"the enemies on the way were hit {firstHits} and {secondHits} times");
            }

            if (!PassedAndFree(fighter.Position))
            {
                wrong.Add($"the dash ended at {fighter.Position}; the enemies stand at x {First.X} and {Second.X}, the other player at x {other.Position.X:0.00}");
            }

            Assert.True(wrong.Count == 0, $"R134: {string.Join("; ", wrong)}");
        });
    }

    // Behind the second enemy, and free of all three figures: a circle around each enemy, a box around a player.
    private static bool PassedAndFree(Vector3 end) =>
        end.X > Second.X
        && Measures.Flat(end, First) >= Measures.FigureRoom
        && Measures.Flat(end, Second) >= Measures.FigureRoom
        && MathF.Max(MathF.Abs(end.X - Other.X), MathF.Abs(end.Z - Other.Z)) >= Measures.FigureRoom;
}

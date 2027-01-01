using Dream.Simulation.Content;
using Dream.Simulation.Players;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Prediction;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R054: with leap and dash in the game, a body that moves too fast without a cast is corrected or held back as before,
// also just after a cast. At the base this holds. After a dash or a leap it says something only once the server
// accepts them.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R054_SpeedChecksStayStrictTests
{
    // Metres the client may still be from the server after its correction, and the server from where it stood. Own reading.
    private const float Near = 0.25f;

    // The pushed body must have been this far from the server's for a correction to show anything. Own reading.
    private const float Far = 0.5f;

    // Ticks of walking over which the server's speed is measured: one second.
    private const int Walked = 64;

    [NewSkillsAcceptanceFact("R054")]
    public void A_client_that_moves_as_fast_as_a_dash_without_a_cast_is_corrected()
    {
        Assert.True(Corrected(new Jolt("made up", 2f, 0.05f, 0f)), "R054: the measure refuses a corrected client");
        Assert.False(Corrected(new Jolt("made up", 5f, 5f, 0f)), "R054: the measure lets a client stay where it moved itself");
        Assert.False(Corrected(new Jolt("made up", 5f, 0f, 5f)), "R054: the measure lets the server follow the client");
        Assert.False(Corrected(new Jolt("made up", 0f, 0f, 0f)), "R054: the measure passes a client that never moved");

        StageRuns runs = StageRuns.Moved("R054");
        Assert.True(runs.Jolts.Count == 4, $"R054: {runs.Jolts.Count} of 4 pushes were measured");
        List<string> wrong = [.. runs.Jolts.Where(j => !Corrected(j)).Select(j =>
            $"pushed after {j.After}: got {j.Ahead:0.00} m ahead, {j.Apart:0.00} m apart afterwards, the server's body went {j.ServerMoved:0.00} m")];

        Assert.True(wrong.Count == 0, $"R054: a client moved at dash speed is not corrected: {string.Join("; ", wrong)}");
    }

    [NewSkillsAcceptanceFact("R054")]
    public void The_server_moves_no_one_faster_than_a_sprint_also_just_after_a_leap_or_dash()
    {
        Assert.True(NotFaster(cheat: 6f, honest: 6f), "R054: the measure refuses an honest speed");
        Assert.False(NotFaster(cheat: 12f, honest: 6f), "R054: the measure lets double speed pass");

        Arena.Run("R054", arena =>
        {
            Vector3 home = new(44.5f, 1.5f, 44.5f);
            Fighter fighter = arena.Join("runner", home);
            fighter.Facing = Vector3.UnitX;
            float honest = Sprint(arena, fighter, home, 1f);
            Assert.True(honest > 2f, $"R054: an honest sprint of one second went {honest:0.00} m");

            List<string> wrong = [];
            foreach (string after in new[] { "nothing", "skill.dash-strike", "skill.leap-slam" })
            {
                fighter.Place(home);
                fighter.Refresh();
                if (after != "nothing")
                {
                    // Refused where the skill is not there yet; the commands that follow are judged all the same.
                    Assert.True(ContentCatalog.Shipped.TryGetSkill(after, out _), $"R054: the content has no {after}");
                    fighter.Cast(after, aim: Vector3.UnitX, target: new Vector3(48.5f, 1f, 44.5f));
                    arena.Step(SkillTiming.Of(after).EndTick + 1);
                    fighter.Place(home);
                }

                float cheat = Sprint(arena, fighter, home, 50f);
                if (!NotFaster(cheat, honest))
                {
                    wrong.Add($"after {after} a command with fifty times the throttle went {cheat:0.00} m, an honest sprint {honest:0.00} m");
                }
            }

            Assert.True(wrong.Count == 0, $"R054: the server lets a player move too fast: {string.Join("; ", wrong)}");
        });
    }

    private static float Sprint(Arena arena, Fighter fighter, Vector3 home, float throttle)
    {
        fighter.Place(home);
        Vector3 from = fighter.Position;
        fighter.Move = new PlayerMoveIntent(throttle, 0f, SprintHeld: true);
        arena.Step(Walked);
        fighter.Move = PlayerMoveIntent.None;
        float went = Measures.Flat(from, fighter.Position);
        arena.Step(32);
        return went;
    }

    private static bool Corrected(Jolt jolt) => jolt.Ahead >= Far && jolt.Apart <= Near && jolt.ServerMoved <= Near;

    // A tenth more for rounding and the ramp of the motor. Own reading.
    private static bool NotFaster(float cheat, float honest) => cheat <= (honest * 1.1f) + 0.1f;
}

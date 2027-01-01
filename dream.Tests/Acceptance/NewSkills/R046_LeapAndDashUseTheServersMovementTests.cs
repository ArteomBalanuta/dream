using Dream.Multiplayer.Protocol;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Terrain;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public class R046_LeapAndDashUseTheServersMovementTests
{
    // No tick may make more of the way than a third of the ticks of the travel would need: the author's own, lenient bar
    // against a body that is set to the end at once. The ticks are those of the content.
    private static bool InSteps(IReadOnlyList<Vector3> path, float way, int ticks) =>
        Measure.LongestStep(path) <= way / Math.Max(1, ticks / 3);

    [NewSkillsAcceptanceFact("R046")]
    public void LeapAndDashMoveTheServersBodyInStepsAndTheClientAgrees()
    {
        Vector3[] walked = [.. Enumerable.Range(0, 25).Select(i => new Vector3(0f, 0f, i * 0.25f))];
        Assert.True(InSteps(walked, 6f, 40), "R046: the measure refuses a way made in steps");
        Assert.False(InSteps([Vector3.Zero, new Vector3(0f, 0f, 6f)], 6f, 40), "R046: the measure accepts a single jump");

        Arena.Run("R046", arena =>
        {
            Fighter caster = Site.Caster(arena, 44.5f, 40f);
            foreach (string skill in new[] { Site.Leap, Site.Dash })
            {
                Site.Again(arena, caster, 44.5f, 40f);
                Way way = Way.MustCast(arena, caster, skill, Vector3.UnitZ, skill == Site.Leap ? Site.Ground(44.5f, 46f) : null,
                    // The client keeps pace with every tick, so that the server merges none of its snapshots.
                    _ => caster.Received<ServerSnapshotMessage>());
                float length = Measure.Flat(way.From, way.To);
                // At least 4 m on open ground: under both "about 5 m" of the dash and the point 6 m away (the author's own).
                Assert.True(length >= 4f, $"R046: {skill} moved the server's body only {length:0.00} m");

                SkillMotionSpec? motion = SkillTiming.Of(skill).Motion;
                Assert.True(motion != null, $"R046: the content gives {skill} no travel");
                int ticks = motion!.Value.MoveEndTick - motion.Value.MoveStartTick;
                Assert.True(InSteps(way.Path, length, ticks),
                    $"R046: {skill} moved the body {Measure.LongestStep(way.Path):0.00} m in one tick of a way of {length:0.00} m");

                IReadOnlyList<Vector3> seen = Way.PathSeenByClient(caster, way.Start);
                Assert.True(seen.Count > 1 && InSteps(seen, length, ticks),
                    $"R046: the client was told of {skill} in {seen.Count} places, the longest step {Measure.LongestStep(seen):0.00} m");

                arena.Step(32);
                Vector3 told = Way.SeenByClient(arena, caster);
                // Agreement within 5 cm, and no more than 10 cm of settling afterwards: the author's own.
                Assert.True(Vector3.Distance(told, caster.Position) <= 0.05f,
                    $"R046: after {skill} the client has the body at {told}, the server at {caster.Position}");
                Assert.True(Vector3.Distance(way.To, caster.Position) <= 0.1f,
                    $"R046: after {skill} the body did not stay where the way ended: {way.To}, then {caster.Position}");
            }
        });
    }
}

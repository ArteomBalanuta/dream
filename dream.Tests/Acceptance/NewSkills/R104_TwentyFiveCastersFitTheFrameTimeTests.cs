using System.Diagnostics;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Cost;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R104: with 25 players casting, a server tick and the client's update of casts and looks keep well inside a frame at 144
// FPS. The frame rate itself is measured on the development machine; this asks for the share of the processor.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R104_TwentyFiveCastersFitTheFrameTimeTests
{
    private const string Id = "R104";
    private const int Casters = 25;
    private const int Ticks = 200;

    // Ticks between two casts of one player: longer than any lock of the content.
    private const int Every = 80;

    // Half of the 6.94 ms of a frame at 144 FPS (specification 6.1), each for the server's tick and the scene's update. Own
    // reading, lenient: the rest is for drawing, and the test runs unoptimised beside others.
    private const double Bar = 6.94 / 2;

    [NewSkillsAcceptanceFact(Id)]
    public void TheServerTickAndTheScenesUpdateStayWithinHalfAFrame()
    {
        // The median of made-up times: one long tick does not decide, and many do.
        Assert.True(Median([1, 1, 1, 90]) <= Bar && Median([1, 9, 9, 9]) > Bar, $"{Id}: the median does not judge as meant");
        Skills.RequireCasts(Id, Skills.All);

        List<Fighter> crowd = [];
        Stage.Run(Id, stage =>
        {
            stage.Place(new Vector3(44.5f, 1.5f, 37.5f));
            List<double> server = [];
            List<double> update = [];
            Stopwatch clock = new();
            FrameEventArgs args = new(1d / 64d);
            int accepted = 0;
            // The first round warms up: nothing of it is counted.
            for (int tick = 0; tick < Every + Ticks; tick++)
            {
                List<(Fighter Caster, string Skill)> sent = [];
                for (int i = 0; i < crowd.Count; i++)
                {
                    int turn = tick + (i * Every / Casters);
                    if (turn % Every == 0)
                    {
                        sent.Add((crowd[i], Skills.All[(i + (turn / Every)) % Skills.All.Length]));
                        Crowd.Cast(Id, sent[^1].Caster, sent[^1].Skill);
                    }
                }

                stage.Arena.Step();
                double serverMilliseconds = stage.Arena.Server.Service.LatestPerformance.TickMilliseconds;
                accepted += sent.Count(cast => !cast.Caster.IsReady(cast.Skill));
                clock.Restart();
                stage.Late.Call(stage.Scene, "Update", args, stage.Keys, stage.Mouse);
                double updateMilliseconds = clock.Elapsed.TotalMilliseconds;
                stage.Late.Call(stage.Scene, "Render", args, true, stage.Mouse, (Action<Vector2i>)(_ => { }));
                if (tick >= Every)
                {
                    server.Add(serverMilliseconds);
                    update.Add(updateMilliseconds);
                }
            }

            Assert.True(accepted > Casters, $"{Id}: looked for 25 players casting, the server started only {accepted} casts");
            (double tickTime, double updateTime) = (Median(server), Median(update));
            Assert.True(tickTime <= Bar && updateTime <= Bar,
                $"{Id}: with {Casters} casting, the median server tick took {tickTime:0.00} ms and the scene's update {updateTime:0.00} ms; each may take {Bar:0.00} ms");
        }, before: arena => crowd.AddRange(Enumerable.Range(0, Casters).Select(i => arena.Join($"caster-{i}", Crowd.Place(i)))));
    }

    private static double Median(IReadOnlyList<double> times) => times.Order().ElementAt(times.Count / 2);
}

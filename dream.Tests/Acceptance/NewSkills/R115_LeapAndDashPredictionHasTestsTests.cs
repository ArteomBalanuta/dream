using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Covered;
using Dream.Tests.Support;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R115_LeapAndDashPredictionHasTestsTests
{
    private const string Id = "R115";
    private const string Dash = "skill.dash-strike";

    // 125 ms there and back.
    private const int TicksEachWay = 4;

    // Metres on the ground from which on a body counts as moving (own reading).
    private const float Moved = 0.2f;

    [NewSkillsAcceptanceFact(Id)]
    public void LeapAndDashHaveTestsOfTheirPrediction()
    {
        SkillDefinition[] travelling =
            [.. Eight.Skills(Id).Where(skill => skill.Kind is SkillKind.LeapStrike or SkillKind.DashStrike)];
        string[] every = [@"Predict|Reconcil|Correction|ClientWorldSession|ClientCommandTickStream"];
        TestSources.ShowSearch(Id, travelling[0], "Assert.True(Predicted);", every);

        string[] missing = TestSources.Missing(TestSources.Read(Id), travelling, every);

        Assert.True(missing.Length == 0, $"{Id}: no test outside this folder looks at the prediction of: {string.Join(", ", missing)}");
    }

    [NewSkillsAcceptanceFact(Id)]
    public void TheCastersBodyDashesBeforeTheServersAnswerCanReachIt()
    {
        Assert.True(Predicted(client: 6, server: 9) && !Predicted(client: 13, server: 9),
            $"{Id}: the measure does not tell a predicted dash from one that waited for the server");

        Stage.Run(Id, stage =>
        {
            stage.Place(new Vector3(44.5f, 1.5f, 44.5f));
            stage.Bind(3, Dash);
            stage.Step(4 * TicksEachWay);
            Vector3 clientFrom = stage.Player;
            Vector3 serverFrom = stage.Body.Position;
            int client = -1;
            int server = -1;
            stage.Keys = TestKeyboard.Down(Keys.D4);
            for (int frame = 0; frame < 45 && (client < 0 || server < 0); frame++)
            {
                stage.Step();
                if (frame == 1)
                {
                    stage.Keys = TestKeyboard.Down();
                }

                // What the scene sends arrives in the line's own time.
                Thread.Sleep(1);
                client = client < 0 && Flat(stage.Player - clientFrom) > Moved ? frame : client;
                server = server < 0 && Flat(stage.Body.Position - serverFrom) > Moved ? frame : server;
            }

            Assert.True(server >= 0, $"{Id}: the server never moved the body after the key of Dash Strike");
            Assert.True(client >= 0 && Predicted(client, server),
                $"{Id}: the caster's body moved at frame {client}, the server's at frame {server}, {TicksEachWay} ticks each way");
        }, width: 480, height: 320, ticksEachWay: TicksEachWay);
    }

    // What the server did at a frame can be seen by the client no sooner than the way back later.
    private static bool Predicted(int client, int server) => client < server + TicksEachWay;

    private static float Flat(Vector3 way) => new Vector2(way.X, way.Z).Length;
}

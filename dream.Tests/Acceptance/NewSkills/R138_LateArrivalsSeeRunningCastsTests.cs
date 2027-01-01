using System.Text;
using System.Text.Json;
using Dream.Multiplayer.Protocol;
using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Seen;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R138_LateArrivalsSeeRunningCastsTests
{
    private const string Cry = "skill.war-cry";
    private const string Spin = "skill.whirlwind";

    [NewSkillsAcceptanceFact("R138")]
    public void WhoJoinsDuringAWhirlwindAndAStrengtheningLearnsOfBoth()
    {
        Fighter crier = null!;
        ulong cried = 0;
        List<string> wrong = [];
        Stage.Run("R138", stage =>
        {
            Assert.True(ContentCatalog.Shipped.TryGetSkill(Cry, out SkillDefinition cry), $"R138: the content has no {Cry}");
            Assert.True(ContentCatalog.Shipped.TryGetSkill(Spin, out SkillDefinition spin), $"R138: the content has no {Spin}");
            stage.ShowHour(12f);
            stage.Place(SeenRun.Onlooker);
            SeenFigure.Douse(stage);
            stage.StepUntil("the crier's figure", () => SeenFigure.Instance(stage, crier.ActorId) is not null);

            // The scene came after the cry. Let the shout pass, so that what is left to see is the strengthening.
            stage.Step((int)Math.Max(cry.Timing.EndTick + 64 - (long)(stage.World.CurrentServerTick - cried), 1));
            Shot during = stage.WorldPicture();

            ulong spun = crier.MustCast(Spin, Vector3.UnitZ);
            int strike = spin.Timing.TickOf(SkillMarkKind.Strike);
            stage.Arena.Step((int)Math.Max(strike + 4 - (long)(stage.Arena.Tick - spun), 1));
            Fighter late = stage.Arena.Join("late");
            stage.Arena.Step(3);
            IReadOnlyList<string> told = [.. late.Wire.Frames.Select(f => Encoding.UTF8.GetString(f.PayloadJson))];
            if (!TellsOfCast(told, crier.ActorId, spun, stage.Arena.Tick))
            {
                wrong.Add($"nothing sent to the late client names the Whirlwind of actor {crier.ActorId} and its start {spun}");
            }

            if (!TellsOfStrengthening(told, crier.ActorId, cried, cried + (ulong)(strike + cry.StrengthenTicks)))
            {
                wrong.Add($"nothing sent to the late client names the strengthening of actor {crier.ActorId} and its start {cried}");
            }

            // Past the end of the strengthening the figure is as without it.
            stage.Step(cry.Timing.EndTick + cry.StrengthenTicks + 64 - (int)(stage.World.CurrentServerTick - cried));
            Box around = SeenFigure.Around(stage, SeenRun.Caster, 1.6f);
            Shot[] after = new Shot[10];
            for (int i = 0; i < after.Length; i++)
            {
                stage.Step(23);
                after[i] = stage.WorldPicture();
            }

            HashSet<(int X, int Y)> unsteady = SeenMeasures.Unsteady(after[..^1]);
            int differs = SeenMeasures.Beyond(during, after[0], unsteady, around.Holds);
            int idle = SeenMeasures.Beyond(after[^1], after[0], unsteady, around.Holds);
            if (!SeenAura.Shows(differs, idle))
            {
                wrong.Add($"the late scene shows no aura: {differs} pixels around the figure differ, idle noise {idle}");
            }
        }, SeenRun.Width, SeenRun.Height, before: arena =>
        {
            crier = arena.Join("crier", SeenRun.Caster);
            SeenFigure.Douse(crier, "R138");
            cried = crier.MustCast(Cry, Vector3.UnitZ);
        });

        Assert.True(wrong.Count == 0, $"R138: {string.Join("; ", wrong)}");
    }

    [NewSkillsAcceptanceFact("R138")]
    public void TheMeasureRefusesAJoinThatSaysNothingOfTheCast()
    {
        string good = """{"Casts":[{"ActorId":7,"Kind":3,"StartTick":500}]}""";
        string replayedAsNew = """{"Casts":[{"ActorId":7,"Kind":3,"StartTick":520}]}""";
        string other = """{"Actors":[{"ActorId":7,"CurrentHealth":100}]}""";

        Assert.True(TellsOfCast([good], 7, 500, 520));
        Assert.False(TellsOfCast([replayedAsNew], 7, 500, 520));
        Assert.False(TellsOfCast([other], 7, 500, 520));
        Assert.True(TellsOfStrengthening(["""{"Strengthenings":[{"ActorId":7,"StartTick":300,"EndTick":954,"Percent":25}]}"""], 7, 300, 954));
        Assert.False(TellsOfStrengthening([other], 7, 300, 954));

        // The same entries as the protocol writes them, with names in camel case.
        string sent = """{"runningCasts":[{"actorId":7,"kind":3,"origin":{"x":1,"y":0,"z":2},"direction":{"x":0,"y":0,"z":1},"range":0,"skillKey":"skill.whirlwind","startTick":500}]}""";
        Assert.True(TellsOfCast([sent], 7, 500, 520));
        Assert.False(TellsOfCast([sent.Replace("\"startTick\":500", "\"startTick\":520")], 7, 500, 520));
        Assert.False(TellsOfCast([sent.Replace("\"actorId\":7", "\"actorId\":8")], 7, 500, 520));
        Assert.True(TellsOfStrengthening(["""{"strengthenings":[{"actorId":7,"startTick":314,"endTick":954,"percent":25}]}"""], 7, 300, 954));
        Assert.False(TellsOfStrengthening(["""{"strengthenings":[{"actorId":7,"startTick":514,"endTick":1154,"percent":25}]}"""], 7, 300, 954));
        Assert.False(TellsOfStrengthening([sent], 7, 500, 954));
    }

    // Some message holds an entry for this actor with the Whirlwind and either its start or its age.
    private static bool TellsOfCast(IReadOnlyList<string> messages, int actorId, ulong start, ulong now) =>
        Entries(messages, actorId).Any(entry =>
            (entry.Texts.Contains(Spin) || entry.Numbers.Any(n => n.Name.Contains("Kind") && n.Value == (int)SkillKind.MeleeSpin))
            && entry.Numbers.Any(n => (n.Name.Contains("Start") && Math.Abs(n.Value - start) <= 2)
                || (n.Name.Contains("Age") && Math.Abs(n.Value - (now - start)) <= 4)));

    private static bool TellsOfStrengthening(IReadOnlyList<string> messages, int actorId, ulong start, ulong end) =>
        Entries(messages, actorId).Any(entry => entry.Numbers.Any(n =>
            (n.Name.Contains("Start") && Math.Abs(n.Value - start) <= 2) || (n.Name.Contains("End") && Math.Abs(n.Value - end) <= 24))
            && !entry.Numbers.Any(n => n.Name.Contains("Kind")));

    // Every object in these messages that names this actor, with its own numbers and texts.
    private static IEnumerable<(List<(string Name, double Value)> Numbers, List<string?> Texts)> Entries(
        IReadOnlyList<string> messages, int actorId)
    {
        foreach (string message in messages)
        {
            using JsonDocument document = JsonDocument.Parse(message);
            Stack<JsonElement> open = new([document.RootElement]);
            while (open.TryPop(out JsonElement node))
            {
                if (node.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement item in node.EnumerateArray())
                    {
                        open.Push(item);
                    }
                }
                else if (node.ValueKind == JsonValueKind.Object)
                {
                    List<(string Name, double Value)> numbers = [];
                    List<string?> texts = [];
                    foreach (JsonProperty property in node.EnumerateObject())
                    {
                        open.Push(property.Value);
                        if (property.Value.ValueKind == JsonValueKind.Number)
                        {
                            // The protocol writes names in camel case; the measures ask for them with a capital.
                            numbers.Add((char.ToUpperInvariant(property.Name[0]) + property.Name[1..], property.Value.GetDouble()));
                        }
                        else if (property.Value.ValueKind == JsonValueKind.String)
                        {
                            texts.Add(property.Value.GetString());
                        }
                    }

                    if (numbers.Any(n => n.Name.EndsWith("ActorId", StringComparison.Ordinal) && n.Value == actorId))
                    {
                        yield return (numbers, texts);
                    }
                }
            }
        }
    }
}

using Dream.Simulation.Players;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Seen;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R058_EndedCastBlendsOutOfItsClipTests
{
    // Each is cut before its first strike, so that nothing has left the caster.
    private static readonly (string Skill, int CutAfter)[] Cuts = [("skill.whirlwind", 6), ("skill.ground-slam", 6)];

    // The figure has to be back within this many frames of the cut, a quarter of a second. Left longer, a clip that only
    // runs to its own end would pass: the shorter of the two has 42 ticks left when it is cut. Own reading.
    private const int BlendFrames = 30;

    [NewSkillsAcceptanceFact("R058")]
    public void AfterLeavingCombatTheOnlookersFigureBlendsBackToStanding()
    {
        // There is no clip to cut when the server casts neither, and a scene takes seconds to build.
        string[] refused = [.. Cuts.Where(c => SeenServer.Refusal(c.Skill) is not null).Select(c => $"{c.Skill} ({SeenServer.Refusal(c.Skill)})")];
        Assert.True(refused.Length == 0, $"R058: there was no clip to blend out of, the server refused {string.Join(", ", refused)}");

        List<string> wrong = [];
        Stage.Run("R058", stage =>
        {
            stage.ShowHour(12f);
            stage.Place(SeenRun.Onlooker);
            SeenFigure.Douse(stage);
            List<float[]> standing = [];
            foreach ((string skill, int cutAfter) in Cuts)
            {
                foreach (bool dies in new[] { false, true })
                {
                    wrong.AddRange(Cut(stage, skill, cutAfter, dies, standing));
                }
            }
        }, SeenRun.Width, SeenRun.Height);

        Assert.True(wrong.Count == 0, $"R058: {string.Join("; ", wrong)}");
    }

    [NewSkillsAcceptanceFact("R058")]
    public void TheMeasureRefusesAJumpAndAClipThatGoesOn()
    {
        Assert.NotNull(SeenMeasures.BlendsOut([0.8f, 0.8f, 0f, 0f]));
        Assert.NotNull(SeenMeasures.BlendsOut([0.8f, 0.8f, 0.7f, 0.8f]));
        Assert.NotNull(SeenMeasures.BlendsOut([0f, 0f, 0f]));
        Assert.Null(SeenMeasures.BlendsOut([0.8f, 0.8f, 0.6f, 0.3f, 0.1f, 0f]));
    }

    private static IEnumerable<string> Cut(Stage stage, string skill, int cutAfter, bool dies, List<float[]> standing)
    {
        string what = $"{skill} cut by {(dies ? "death" : "leaving Combat mode")}";
        Fighter caster = stage.Arena.Join($"cut-{skill[6..]}-{(dies ? 1 : 0)}", SeenRun.Caster);
        SeenFigure.Douse(caster);
        stage.StepUntil("the second player's figure", () => SeenFigure.Instance(stage, caster.ActorId) is not null);
        stage.Step(20);
        for (int i = 0; standing.Count < 40; i++)
        {
            stage.Step(4);
            standing.Add(SeenFigure.Pose(SeenFigure.Instance(stage, caster.ActorId)!));
        }

        try
        {
            Answer answer = caster.Cast(skill, caster.Facing);
            if (!answer.Accepted)
            {
                return [$"{what}: there was no clip to blend out of, the server refused it ({(answer.Raw is null ? "no answer" : answer.Reason)})"];
            }

            stage.Step(cutAfter);
            string? clip = SeenFigure.Instance(stage, caster.ActorId)!.CurrentClipName;
            if (dies)
            {
                caster.Protected = false;
                caster.Combatant.Health.SetAuthoritativeState(0, caster.Combatant.Health.MaxHealth);
            }
            else
            {
                caster.Mode = PlayerInteractionMode.Building;
            }

            List<float> away = [];
            string? last = clip;
            for (int frame = 0; frame < BlendFrames; frame++)
            {
                stage.Step();
                if (SeenFigure.Instance(stage, caster.ActorId) is { } figure)
                {
                    away.Add(SeenMeasures.FromNearest(SeenFigure.Pose(figure), standing));
                    last = figure.CurrentClipName;
                }
            }

            // The dead lie down, so only the clip can tell that the skill's one has ended.
            if (dies)
            {
                return last == clip && clip != null ? [$"{what}: the figure still plays {clip}"] : [];
            }

            string? fault = SeenMeasures.BlendsOut(away);
            return fault is null ? [] : [$"{what}: {fault}"];
        }
        finally
        {
            caster.Leave();
            stage.Step(64);
        }
    }
}

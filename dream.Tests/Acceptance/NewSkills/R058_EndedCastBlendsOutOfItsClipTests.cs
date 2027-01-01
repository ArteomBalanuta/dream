using Dream.Rendering.Models;
using Dream.Simulation.Players;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Seen;
using Dream.Tests.Support;
using Dream.Tests.Utilities;
using OpenTK.Windowing.GraphicsLibraryFramework;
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
        RequireServerCasts();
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
    public void AfterLeavingCombatOrDyingTheCastersOwnFigureBlendsBackToStanding()
    {
        RequireServerCasts();

        List<string> wrong = [];
        Stage.Run("R058", stage =>
        {
            stage.ShowHour(12f);
            stage.Place(SeenRun.Onlooker);
            SeenFigure.Douse(stage);
            AnimatedModelInstance own = OwnFigure(stage);

            // How the figure stands in Combat mode and, as the cut leaves it there, out of it.
            List<float[]> standing = [];
            foreach (Keys mode in new[] { Keys.B, Keys.G })
            {
                stage.Press(2, mode);
                stage.Step(30);
                for (int i = 0; i < 40; i++)
                {
                    stage.Step(4);
                    standing.Add(SeenFigure.Pose(own));
                }
            }

            foreach ((string skill, int cutAfter) in Cuts)
            {
                stage.Bind(0, skill);
                foreach (bool dies in new[] { false, true })
                {
                    wrong.AddRange(CutOwn(stage, own, skill, cutAfter, dies, standing));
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

    // There is no clip to cut when the server casts neither, and a scene takes seconds to build.
    private static void RequireServerCasts()
    {
        string[] refused = [.. Cuts.Where(c => SeenServer.Refusal(c.Skill, "R058") is not null).Select(c => $"{c.Skill} ({SeenServer.Refusal(c.Skill, "R058")})")];
        Assert.True(refused.Length == 0, $"R058: there was no clip to blend out of, the server refused {string.Join(", ", refused)}");
    }

    // The animated figure the scene draws for its own player.
    private static AnimatedModelInstance OwnFigure(Stage stage)
    {
        object handle = stage.Late.Get(stage.Render.LocalPlayers, "_model")!;
        Assert.True(stage.Late.Call(handle, "TryGet") is true, "R058: the scene's own figure is not loaded");
        return (AnimatedModelInstance)stage.Late.LastArguments[1]!;
    }

    // The scene's own player casts by key and is cut; the scene is left as it was before.
    private static IEnumerable<string> CutOwn(Stage stage, AnimatedModelInstance own, string skill, int cutAfter, bool dies, List<float[]> standing)
    {
        string what = $"the caster's own {skill} cut by {(dies ? "death" : "leaving Combat mode")}";
        stage.Place(SeenRun.Onlooker);
        stage.Refresh();
        stage.Step(60);
        string? idle = own.CurrentClipName;
        stage.Press(2, Keys.D1);
        bool started = false;
        for (int frame = 0; frame < 60 && !(started && own.CurrentClipName != idle); frame++)
        {
            stage.Step();
            Thread.Sleep(1);
            started = started || !(bool)stage.Late.Call(stage.Seat.Cooldowns, "IsReady", skill, stage.Arena.Tick)!;
        }

        if (!started || own.CurrentClipName == idle)
        {
            return [$"{what}: there was no clip to blend out of, {(started ? "the figure played none" : "the key cast nothing")}"];
        }

        stage.Step(cutAfter);
        string? clip = own.CurrentClipName;
        if (dies)
        {
            stage.Body.Combatant.Health.SetAuthoritativeState(0, stage.Body.Combatant.Health.MaxHealth);
        }
        else
        {
            stage.Keys = TestKeyboard.Down(Keys.B);
        }

        List<float> away = [];
        for (int frame = 0; frame < BlendFrames; frame++)
        {
            stage.Step();
            away.Add(SeenMeasures.FromNearest(SeenFigure.Pose(own), standing));
        }

        string? last = own.CurrentClipName;
        stage.Keys = TestKeyboard.Down();
        if (dies)
        {
            // Up again before the next cast.
            stage.Step(PlayerRespawnRules.DelayTicks + 32);
        }
        else
        {
            stage.Press(2, Keys.G);
        }

        if (dies)
        {
            return last == clip ? [$"{what}: the figure still plays {clip}"] : [];
        }

        string? fault = SeenMeasures.BlendsOut(away);
        return fault is null ? [] : [$"{what}: {fault}"];
    }

    private static IEnumerable<string> Cut(Stage stage, string skill, int cutAfter, bool dies, List<float[]> standing)
    {
        string what = $"{skill} cut by {(dies ? "death" : "leaving Combat mode")}";
        Fighter caster = stage.Arena.Join($"cut-{skill[6..]}-{(dies ? 1 : 0)}", SeenRun.Caster);
        SeenFigure.Douse(caster, "R058");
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

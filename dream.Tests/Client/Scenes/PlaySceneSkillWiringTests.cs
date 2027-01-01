using System.Reflection;
using Dream.Client.Skills;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.SkillContracts;
using Dream.Rendering.SkillUi;
using Dream.Rendering.Ui;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// Where casting, the cast book and the skills window meet in a real PlayScene (no GL).
public sealed class PlaySceneSkillWiringTests
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

    private static void AskFor(PlaySceneSkillCastsTests.Fixture f, PlayerInteractionMode mode, ulong command) =>
        f.Client.World.AdvancePredictionTick(
            command,
            1f / 64f,
            PlayerCommandFrame.CreateIdle(PlayerSessionId.LocalDefault, command) with
            {
                RequestedMode = new PlayerModeSwitchIntent(mode)
            },
            default(PlayerSimulationTuning).WithAuthoritativeMovement());

    [Fact]
    public async Task Leaving_Combat_Mode_Frees_The_Next_Skill()
    {
        await using PlaySceneSkillCastsTests.Fixture f = await PlaySceneSkillCastsTests.Fixture.StartAsync();
        f.Bind(0, "skill.ground-slam");
        f.AdvanceTicks(10);
        f.Press(0);
        f.Scene.AdvanceRunningCasts(0f);
        CastBook book = f.Field<CastBook>("_castBook");
        Assert.False(book[0].Ended);

        // No answer from the server: the request alone ends the cast.
        AskFor(f, PlayerInteractionMode.Building, 12);
        f.Update();
        f.Scene.AdvanceRunningCasts(0f);
        Assert.True(book[0].Ended);

        AskFor(f, PlayerInteractionMode.Combat, 13);
        f.AdvanceTicks(5);
        f.Bind(0, "skill.dash-strike");
        f.Press(0);

        Assert.Null(f.Line);
        Assert.Equal(2UL, f.Requests);
    }

    [Fact]
    public async Task Escape_Ends_The_Aim_Then_Closes_The_Window()
    {
        await using PlaySceneSkillCastsTests.Fixture f = await PlaySceneSkillCastsTests.Fixture.StartAsync();
        try
        {
            f.Scene.UpdateSkillsWindow(false, gateOpen: true, classicHud: true);
            SkillsWindow.TakeDrop(new NullUiInput(), UiLayout.Create(1280, 720, 0f));
            f.Scene.UpdateSkillsWindow(true, gateOpen: true, classicHud: true);
            SkillsWindowState window = SkillsWindow.Current!;
            Assert.True(window.IsOpen);

            f.Bind(0, "skill.leap-slam");
            typeof(Dream.Client.Scenes.PlayScene).GetField("_quickbarKeysDown", Fields)!.SetValue(f.Scene, 1);
            f.Press(0);
            Assert.True(f.Field<AimPreview>("_aimPreview").Visible);

            Assert.True(f.Scene.TryEscapeSkills());
            Assert.Equal(AimPreview.None, f.Field<AimPreview>("_aimPreview"));
            Assert.True(window.IsOpen);

            Assert.True(f.Scene.TryEscapeSkills());
            Assert.False(window.IsOpen);

            Assert.False(f.Scene.TryEscapeSkills());
            Assert.Equal(0UL, f.Requests);
        }
        finally
        {
            SkillsWindow.Current = null;
        }
    }
}

using Dream.Simulation.Players;
using Dream.Simulation.World;
using Dream.Tests.Support;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Pages;

// What one game shows to a player without admin rights: the ImGui windows after each key and moment, and the screen
// layer before and in build mode. AdminControl is the same game with admin rights and the developer window opened, the
// proof that a window would have been seen.
internal sealed record PlayLog(
    Dictionary<string, string[]> Windows,
    List<HudReader.Piece> PiecesAtRest,
    List<HudReader.Piece> PiecesBuilding,
    string[] AdminControl);

internal static class Play
{
    private static readonly object Gate = new();
    private static PlayLog? s_log;

    public static PlayLog Log(string id)
    {
        lock (Gate)
        {
            return s_log ??= Run(id);
        }
    }

    private static PlayLog Run(string id)
    {
        PlayLog? log = null;
        Stage.Run(id, stage =>
        {
            Assert.False(stage.Settings.AdminHudAvailable, $"{id}: the stage has admin rights; unset DREAM_ADMIN_HUD");
            object session = stage.Late.Get(stage.Scene, "_runtime")!;
            Dictionary<string, string[]> windows = [];

            void Press(Keys key)
            {
                stage.Keys = TestKeyboard.Down(key);
                stage.Step(2);
                stage.Keys = TestKeyboard.Down();
                stage.Step(2);
            }

            Press(Keys.F3);
            windows["F3"] = ImGuiWindows.Drawn();
            Press(Keys.Escape);
            Assert.True(stage.Settings.PauseMenuVisible, $"{id}: Esc did not open the pause menu");
            windows["Esc"] = ImGuiWindows.Drawn();
            Press(Keys.Escape);
            Press(Keys.V);
            windows["V"] = ImGuiWindows.Drawn();
            Press(Keys.V);
            stage.Step(30);
            List<HudReader.Piece> atRest = stage.ReadHud().Sprites();
            stage.Step();

            Press(Keys.B);
            stage.StepUntil("build mode after key B",
                () => stage.Late.Get<PlayerInteractionMode>(session, "InteractionMode") == PlayerInteractionMode.Building);
            stage.Step(30);
            windows["B"] = ImGuiWindows.Drawn();
            List<HudReader.Piece> building = stage.ReadHud().Sprites();
            stage.Step();

            stage.Dev("give tool.torch");
            stage.Step(30);
            windows["loot"] = ImGuiWindows.Drawn();
            stage.Dev("hp 1");
            stage.Dev("spawn wolf 1 1");
            object player = stage.Late.Get(session, "Player")!;
            object health = stage.Late.Get(stage.Late.Get(player, "Combatant")!, "Health")!;
            stage.StepUntil("the player's death", () => !stage.Late.Get<bool>(health, "IsAlive"));
            stage.Step(5);
            windows["death"] = ImGuiWindows.Drawn();

            stage.Settings.SetAdminHudAvailable(true);
            stage.Settings.ToggleDeveloperSettings();
            stage.Step(3);
            log = new PlayLog(windows, atRest, building, ImGuiWindows.Drawn());
        });
        return log!;
    }
}

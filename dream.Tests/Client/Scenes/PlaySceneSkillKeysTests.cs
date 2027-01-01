using System.Reflection;
using Dream.Application;
using Dream.Client.Scenes;
using Dream.Multiplayer.Protocol;
using Dream.Rendering.SkillContracts;
using Dream.Rendering.SkillUi;
using Dream.Rendering.Ui;
using Dream.Simulation.Inventory;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// A skill key and Esc with a real PlayScene (no GL) behind a loopback server.
public sealed class PlaySceneSkillKeysTests
{
    private const string Leap = "skill.leap-slam";
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

    private static void Hold(PlaySceneSkillCastsTests.Fixture f, int mask) =>
        typeof(PlayScene).GetField("_quickbarKeysDown", Fields)!.SetValue(f.Scene, mask);

    private static GameSettings Settings(PlaySceneSkillCastsTests.Fixture f) => f.Field<GameSettings>("_settings");

    private static async Task<PlaySceneSkillCastsTests.Fixture> StartAsync()
    {
        PlaySceneSkillCastsTests.Fixture f = await PlaySceneSkillCastsTests.Fixture.StartAsync();
        f.Scene.BeginLoadingScreen(LoadingGateMode.Off);
        return f;
    }

    // As the HUD and the key do it.
    private static SkillsWindowState OpenWindow(PlaySceneSkillCastsTests.Fixture f)
    {
        f.Scene.UpdateSkillsWindow(false, gateOpen: true, classicHud: true);
        SkillsWindow.TakeDrop(new NullUiInput(), UiLayout.Create(1280, 720, 0f));
        f.Scene.UpdateSkillsWindow(true, gateOpen: true, classicHud: true);
        SkillsWindowState window = SkillsWindow.Current!;
        Assert.True(window.IsOpen);
        return window;
    }

    [Fact]
    public async Task The_Pressed_Slot_Holds_The_Aim()
    {
        await using PlaySceneSkillCastsTests.Fixture f = await StartAsync();
        f.Client.Quickbar.ApplyInventory(f.Client.Inventory!.Value with
        {
            Quickbar =
            [
                new QuickbarSlotSnapshot(0, QuickbarEntryKind.Skill, Leap),
                new QuickbarSlotSnapshot(1, QuickbarEntryKind.Skill, Leap)
            ]
        });

        // The first key is still down when the second is pressed.
        Hold(f, 0b11);
        f.Press(1);
        Assert.True(f.Field<AimPreview>("_aimPreview").Visible);
        Assert.Equal(0UL, f.Requests);

        Hold(f, 0b01);
        f.Update();

        Assert.Equal(1UL, f.Requests);
        Assert.Equal(AimPreview.None, f.Field<AimPreview>("_aimPreview"));
    }

    // The bar resolves such a key to an empty slot; this holds the press to that.
    [Fact]
    public async Task An_Unknown_Skill_Sends_Nothing()
    {
        await using PlaySceneSkillCastsTests.Fixture f = await StartAsync();
        f.Bind(0, "skill.not-in-the-content");

        Assert.False(f.Scene.PressQuickbarSlot(0));
        f.Update();

        Assert.Equal(0UL, f.Requests);
    }

    [Fact]
    public async Task Escape_Takes_Back_One_Layer_At_A_Time()
    {
        await using PlaySceneSkillCastsTests.Fixture f = await StartAsync();
        try
        {
            SkillsWindowState window = OpenWindow(f);
            f.Bind(0, Leap);
            Hold(f, 1);
            f.Press(0);
            Assert.True(f.Field<AimPreview>("_aimPreview").Visible);

            f.Scene.PressEscape();
            Assert.Equal(AimPreview.None, f.Field<AimPreview>("_aimPreview"));
            Assert.True(window.IsOpen);
            Assert.False(Settings(f).PauseMenuVisible);

            f.Scene.PressEscape();
            Assert.False(window.IsOpen);
            Assert.False(Settings(f).PauseMenuVisible);

            f.Scene.PressEscape();
            Assert.True(Settings(f).PauseMenuVisible);

            // The key comes up: the cancelled aim casts nothing.
            Hold(f, 0);
            f.Update();
            Assert.Equal(0UL, f.Requests);
        }
        finally
        {
            SkillsWindow.Current = null;
        }
    }

    [Fact]
    public async Task Escape_In_The_Menu_Leaves_The_Window()
    {
        await using PlaySceneSkillCastsTests.Fixture f = await StartAsync();
        try
        {
            SkillsWindowState window = OpenWindow(f);
            Settings(f).ToggleSettings();

            f.Scene.PressEscape();

            Assert.False(Settings(f).PauseMenuVisible);
            Assert.True(window.IsOpen);
        }
        finally
        {
            SkillsWindow.Current = null;
        }
    }

    [Fact]
    public async Task Escape_Closes_The_Window_Before_The_Bag()
    {
        await using PlaySceneSkillCastsTests.Fixture f = await StartAsync();
        try
        {
            SkillsWindowState window = OpenWindow(f);
            Settings(f).ToggleInventory();

            f.Scene.PressEscape();
            Assert.False(window.IsOpen);
            Assert.True(Settings(f).InventoryVisible);

            f.Scene.PressEscape();
            Assert.False(Settings(f).InventoryVisible);
            Assert.False(Settings(f).PauseMenuVisible);
        }
        finally
        {
            SkillsWindow.Current = null;
        }
    }
}

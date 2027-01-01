using System.Reflection;
using OpenTK.Mathematics;
using Xunit;
using Dream.Client.Scenes;
using Dream.Client.World;
using Dream.Multiplayer.Protocol;
using Dream.Rendering.SkillContracts;
using Dream.Simulation.Players;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World.Geometry;

namespace Dream.Tests.Client.Scenes;

// Aiming in a real PlayScene over real cells: a floor whose top is at height 1 with nothing on it, the body at
// (5, 1.5, 5).
public sealed class PlaySceneSkillAimTests
{
    private const string Star = "skill.falling-star";
    private const string Leap = "skill.leap-slam";
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

    private static async Task<PlaySceneSkillCastsTests.Fixture> StartAsync(string skillKey)
    {
        PlaySceneSkillCastsTests.Fixture f = await PlaySceneSkillCastsTests.Fixture.StartAsync();
        f.Bind(0, skillKey);
        f.Client.World.Dispose();
        ClientWorldSession floor = new(32, new Vector3(5f, 1.5f, 5f), f.Scene.Events);
        floor.SetAuthoritativeInteractionMode(PlayerInteractionMode.Combat);
        typeof(PlayScene).GetField("_runtime", Fields)!.SetValue(f.Scene, floor);

        // The generated terrain above the floor goes.
        for (int x = 0; x < 32; x++)
        {
            for (int z = 0; z < 32; z++)
            {
                for (int y = 7; y >= 1; y--)
                {
                    floor.Map.RemoveSourceCell(new GeometryCellKey(x, y, z));
                }
            }
        }
        return f;
    }

    private static void Cube(PlaySceneSkillCastsTests.Fixture f, int x, int y, int z) =>
        Assert.NotNull(f.Client.World.Map.TryAddCube(new Vector3(x, y, z), withPhysics: false));

    private static void Hold(PlaySceneSkillCastsTests.Fixture f, bool down) =>
        typeof(PlayScene).GetField("_quickbarKeysDown", Fields)!.SetValue(f.Scene, down ? 1 : 0);

    private static void Aim(PlaySceneSkillCastsTests.Fixture f, Vector3? pick)
    {
        f.Scene.SkillGroundPick = () => pick;
        Hold(f, true);
        f.Press(0);
    }

    private static AimPreview Preview(PlaySceneSkillCastsTests.Fixture f) => f.Field<AimPreview>("_aimPreview");

    private static async Task<SkillUseIntent> LetGoAsync(PlaySceneSkillCastsTests.Fixture f)
    {
        Hold(f, false);
        f.Update();
        Assert.Equal(AimPreview.None, Preview(f));
        Assert.Equal(1UL, f.Requests);
        return Assert.IsType<SkillUseIntent>((await f.ReadAsync(1)).Payload);
    }

    private static void Refused(PlaySceneSkillCastsTests.Fixture f, CastRefusal reason)
    {
        Assert.Equal(AimVerdict.Blocked, Preview(f).Verdict);
        Assert.Equal(CastChecks.Say(reason), Preview(f).Reason);
        Assert.Null(f.Line);
        Hold(f, false);
        f.Update();
        Assert.Equal(CastChecks.Say(reason), f.Line);
        Assert.Equal(0UL, f.Requests);
    }

    [Fact]
    public async Task Falling_Star_On_Open_Ground()
    {
        await using PlaySceneSkillCastsTests.Fixture f = await StartAsync(Star);

        Aim(f, new Vector3(9f, 1f, 5f));

        Assert.Equal(AimVerdict.Possible, Preview(f).Verdict);
        Assert.Equal(new Vector3(9f, 1f, 5f), Preview(f).Place);
        Assert.Equal(3f, Preview(f).RadiusMetres);
        Assert.Equal(Star, Preview(f).SkillKey);
        SkillUseIntent intent = await LetGoAsync(f);
        Assert.Equal(new Vector3(9f, 1f, 5f), intent.AimPoint);
        Assert.Equal(Vector3.UnitX, intent.AimDirection);
    }

    [Theory]
    [InlineData("no ground", CastRefusal.NoGround)]
    [InlineData("wall", CastRefusal.NoSight)]
    [InlineData("roof", CastRefusal.NotOpenAbove)]
    public async Task Falling_Star_On_Real_Ground(string place, CastRefusal reason)
    {
        await using PlaySceneSkillCastsTests.Fixture f = await StartAsync(Star);
        Vector3 pick = new(9f, 1f, 5f);
        switch (place)
        {
            case "no ground":
                pick = new Vector3(-3f, 1f, 5f);
                break;
            case "wall":
                for (int y = 1; y <= 4; y++)
                {
                    for (int z = 3; z <= 7; z++)
                    {
                        Cube(f, 7, y, z);
                    }
                }

                break;
            default:
                Cube(f, 9, 4, 5);
                break;
        }

        Aim(f, pick);

        Refused(f, reason);
    }

    [Fact]
    public async Task Falling_Star_Clamped_Onto_A_Step_Takes_Its_Height()
    {
        await using PlaySceneSkillCastsTests.Fixture f = await StartAsync(Star);
        Cube(f, 20, 1, 5);

        Aim(f, new Vector3(30f, 1f, 5f));

        Assert.Equal(AimVerdict.Possible, Preview(f).Verdict);
        Assert.Equal(20.95f, Preview(f).Place.X, 3);
        Assert.Equal(2f, Preview(f).Place.Y);
        Vector3 shown = Preview(f).Place;
        Assert.Equal(shown, (await LetGoAsync(f)).AimPoint);
    }

    [Fact]
    public async Task Escape_Ends_The_Aim_Without_A_Cast()
    {
        await using PlaySceneSkillCastsTests.Fixture f = await StartAsync(Leap);
        Assert.False(f.Scene.CancelSkillAim());
        Aim(f, new Vector3(9f, 1f, 5f));
        Assert.True(Preview(f).Visible);

        Assert.True(f.Scene.CancelSkillAim());

        Assert.Equal(AimPreview.None, Preview(f));
        Assert.False(f.Scene.CancelSkillAim());
        Hold(f, false);
        f.Update();
        Assert.Equal(0UL, f.Requests);
        Assert.Null(f.Line);
    }

    [Theory]
    [InlineData(Leap)]
    [InlineData(Star)]
    public async Task Aiming_In_The_Scene_Allocates_Nothing(string skillKey)
    {
        await using PlaySceneSkillCastsTests.Fixture f = await StartAsync(skillKey);
        Aim(f, new Vector3(9f, 1f, 5f));
        for (int i = 0; i < 100; i++)
        {
            f.Update();
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            f.Update();
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(AimVerdict.Possible, Preview(f).Verdict);
    }
}

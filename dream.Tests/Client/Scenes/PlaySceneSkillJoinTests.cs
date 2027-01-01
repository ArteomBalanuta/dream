using System.Reflection;
using OpenTK.Mathematics;
using Xunit;
using Dream.Client.Networking;
using Dream.Client.Presentation;
using Dream.Client.Scenes;
using Dream.Client.Skills;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.SkillContracts;
using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;
using Dream.Tests.Integration;

namespace Dream.Tests.Client.Scenes;

// A join and a new session in a real PlayScene.
public sealed class PlaySceneSkillJoinTests
{
    private const int Other = 9999;
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

    private static void Rejoin(PlaySceneSkillCastsTests.Fixture f, RemoteClientSession session) =>
        typeof(PlayScene).GetField("_remoteClient", Fields)!.SetValue(f.Scene, session);

    private static void Hold(PlaySceneSkillCastsTests.Fixture f, int mask) =>
        typeof(PlayScene).GetField("_quickbarKeysDown", Fields)!.SetValue(f.Scene, mask);

    // A dash in the air and a leap being aimed.
    private static void CastAndAim(PlaySceneSkillCastsTests.Fixture f)
    {
        f.Press(0);
        f.Client.World.EndSkillMotion(1);
        f.AdvanceTicks(60);
        Hold(f, 0b10);
        f.Press(1);
        f.Scene.AdvanceRunningCasts(0f);
        Assert.Equal(1, f.Field<CastBook>("_castBook").Count);
        Assert.True(f.Field<AimPreview>("_aimPreview").Visible);
    }

    [Fact]
    public async Task A_Join_Replaces_What_Was()
    {
        await using PlaySceneSkillCastsTests.Fixture f = await PlaySceneSkillCastsTests.Fixture.StartAsync();
        CastAndAim(f);
        CastBook book = f.Field<CastBook>("_castBook");
        int serial = book[0].Serial;
        ServerTickClock clock = f.Field<ServerTickClock>("_serverTickClock");
        clock.Reset(10_000);
        ulong start = (ulong)clock.RenderTick - 20;
        await using HeadlessPlayScene again = await HeadlessPlayScene.JoinAsync(f.Server, "again");

        // The new session: the join arrives before the next Update.
        Rejoin(f, again.Session);
        f.Scene.ApplyJoinCasts(new JoinAcceptedMessage(
            "again",
            41,
            10_000,
            null,
            RunningCasts:
            [
                new CastEventDelta(Other, SkillKind.DashStrike, Vector3.Zero, Vector3.UnitX, 5f, "skill.dash-strike", start)
            ],
            Strengthenings: [new StrengthenDelta(Other, start, start + 640, 25)]));
        Assert.Equal(AimPreview.None, f.Field<AimPreview>("_aimPreview"));
        f.Update();
        f.Scene.AdvanceRunningCasts(0f);

        Assert.Same(book, f.Field<CastBook>("_castBook"));
        Assert.Equal(1, book.Count);
        Assert.Equal(Other, book[0].CasterActorId);
        Assert.True(book[0].Serial > serial);
        Assert.Equal(20f / 64f, book[0].AgeSeconds, 1);
        Assert.Equal(book[0].AgeSeconds, book[0].PreviousAgeSeconds);
        Assert.Equal(1, book.StrengtheningCount);
    }

    [Fact]
    public async Task A_Join_Is_Heard_Before_Any_Key()
    {
        await using PlaySceneSkillCastsTests.Fixture f = await PlaySceneSkillCastsTests.Fixture.StartAsync();

        f.Scene.ApplyJoinCasts(new JoinAcceptedMessage("skill-casts", 41, 10_000, null));
        f.Scene.Events.Publish(new CastStartReceived(
            new CastEventDelta(Other, SkillKind.DashStrike, Vector3.Zero, Vector3.UnitX, 5f, "skill.dash-strike", 100),
            100,
            true));
        f.Update();
        f.Scene.AdvanceRunningCasts(0f);

        Assert.Equal(1, f.Field<CastBook>("_castBook").Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_New_Session_Starts_Empty(bool lost)
    {
        await using PlaySceneSkillCastsTests.Fixture f = await PlaySceneSkillCastsTests.Fixture.StartAsync();
        CastAndAim(f);
        await using HeadlessPlayScene again = await HeadlessPlayScene.JoinAsync(f.Server, "again");
        if (lost)
        {
            await f.Client.Session.DisposeAsync();
        }
        else
        {
            Rejoin(f, again.Session);
        }

        f.Update();
        f.Scene.AdvanceRunningCasts(0f);

        Assert.Equal(0, f.Field<CastBook>("_castBook").Count);
        Assert.Equal(AimPreview.None, f.Field<AimPreview>("_aimPreview"));
        Assert.False(f.Scene.CancelSkillAim());
    }
}

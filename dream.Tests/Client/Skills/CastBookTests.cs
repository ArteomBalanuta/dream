using Dream.Client.Skills;
using Dream.Multiplayer.Protocol;
using Dream.Rendering.SkillContracts;
using Dream.Simulation.Content;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Skills;

// Ticks are literals of the shipped skills, at 64 a second: Dash Strike marks 5, 9, 11, 21, 42 and locks to 21;
// Leap Slam 10, 16, 40, 50, 75 and locks to 50.
public class CastBookTests
{
    private const int Own = 7;
    private const int Peer = 9;
    private const string Dash = "skill.dash-strike";
    private const string Leap = "skill.leap-slam";
    private static readonly Vector3 Eye = new(4f, 3f, -2f);

    private readonly SceneEventHub _hub = new();
    private readonly CastBook _book = new();

    public CastBookTests() => _book.Subscribe(_hub);

    private static float Seconds(double ticks) => (float)ticks / 64f;

    private void Start(int actor, string key, ulong startTick, ulong? snapshotTick = null, bool resync = false) =>
        _hub.Publish(new CastStartReceived(
            new CastEventDelta(actor, SkillKind.DashStrike, Eye, Vector3.UnitX, 5f, key, startTick),
            snapshotTick ?? startTick,
            resync));

    private void End(int actor, ulong startTick, ulong tick, CastEndReason reason = CastEndReason.Died) =>
        _hub.Publish(new CastEndReceived(new CastEndDelta(actor, startTick, tick, reason)));

    private void Strengthen(int actor, ulong startTick, ulong endTick) =>
        _hub.Publish(new StrengthenReceived(new StrengthenDelta(actor, startTick, endTick, 25)));

    private void At(double renderTick, double localTicks = 0d, double? estimatedTick = null) =>
        _book.Advance(new CastClocks(localTicks, renderTick, estimatedTick ?? renderTick, Own));

    private RunningCast Only()
    {
        Assert.Equal(1, _book.Count);
        return _book[0];
    }

    private RunningCast Of(int actor)
    {
        Assert.True(_book.TryGetNewest(actor, out RunningCast cast));
        return cast;
    }

    [Theory]
    [InlineData(30d)]
    [InlineData(144d)]
    [InlineData(0d)]
    public void Each_Mark_Passes_Once(double framesPerSecond)
    {
        Start(Peer, Leap, 1000);
        _book.StartLocal(Dash, Own, 500, Vector3.Zero, Vector3.UnitX, null);
        double[] uneven = [0.1, 3.7, 0.4, 11, 1, 0.01, 6];
        int[] peer = new int[5];
        int[] own = new int[5];

        double ticks = -3d;
        for (int frame = 0; ticks < 90d; frame++)
        {
            ticks += framesPerSecond > 0d ? 64d / framesPerSecond : uneven[frame % uneven.Length];
            At(1000d + ticks, 500d + ticks);
            for (int i = 0; i < _book.Count; i++)
            {
                RunningCast cast = _book[i];
                int[] seen = cast.IsLocal ? own : peer;
                for (int m = 0; m < cast.Marks.Length; m++)
                {
                    seen[m] += cast.Passed(cast.Marks.Span[m]) ? 1 : 0;
                }
            }
        }

        Assert.Equal([1, 1, 1, 1, 1], peer);
        Assert.Equal([1, 1, 1, 1, 1], own);
    }

    [Fact]
    public void A_Cast_Carries_What_The_Content_And_The_Wire_Say()
    {
        int serial = _book.StartLocal(Leap, Own, 500, new Vector3(1f, 2f, 3f), Vector3.UnitZ, new Vector3(1f, 2f, 9f));
        Start(Peer, Dash, 1000);

        At(1004, 502.5);

        Assert.Equal(2, _book.Count);
        RunningCast own = _book[0];
        Assert.Equal(1, serial);
        Assert.Equal(1, own.Serial);
        Assert.True(own.IsLocal);
        Assert.Equal(Own, own.CasterActorId);
        Assert.Equal(Leap, own.SkillKey);
        Assert.Equal(SkillKind.LeapStrike, own.Kind);
        Assert.Equal(Seconds(2.5), own.AgeSeconds);
        Assert.Equal(new Vector3(1f, 2f, 3f), own.Origin);
        Assert.Equal(new Vector3(1f, 2f, 9f), own.Target);
        Assert.Equal(float.PositiveInfinity, own.EndedAtSeconds);
        Assert.Equal(float.PositiveInfinity, own.BodyStopsAtSeconds);
        Assert.True(own.Marks.Equals(SkillTiming.Of(Leap).MarkSeconds));

        RunningCast peer = _book[1];
        Assert.Equal(2, peer.Serial);
        Assert.False(peer.IsLocal);
        Assert.Equal(SkillKind.DashStrike, peer.Kind);
        Assert.Equal(Seconds(4), peer.AgeSeconds);
        Assert.Equal(3f - 0.85f, peer.Origin.Y, 5);
        Assert.Same(ContentCatalog.Shipped.Skills.Single(s => s.Key == Dash).Key, peer.SkillKey);
    }

    [Fact]
    public void Late_And_Early_Starts()
    {
        Start(Peer, Leap, 1000);
        At(990);
        RunningCast early = Only();
        Assert.Equal(Seconds(-10), early.AgeSeconds);
        Assert.False(early.Passed(Seconds(10)));

        _book.Clear();
        Start(Peer, Leap, 1000, snapshotTick: 1030);
        At(1030);
        RunningCast late = Only();
        Assert.Equal(late.AgeSeconds, late.PreviousAgeSeconds);
        Assert.False(late.Passed(Seconds(10)));
        At(1041);
        Assert.True(Only().Passed(Seconds(40)));

        _book.Clear();
        Start(Peer, Leap, 1000, resync: true);
        At(1012);
        Assert.False(Only().Passed(Seconds(10)));

        _book.Clear();
        Start(Peer, Leap, 1000);
        At(1012);
        Assert.True(Only().Passed(Seconds(10)));
    }

    [Fact]
    public void A_Cast_Past_Its_Last_Mark_Is_Not_Entered()
    {
        Start(Peer, Dash, 1000, snapshotTick: 1100);

        At(1043);

        Assert.Equal(0, _book.Count);
    }

    [Fact]
    public void One_Start_One_Cast()
    {
        Start(Peer, Leap, 1000);
        At(1001);
        int serial = Only().Serial;

        Start(Peer, Leap, 1000, resync: true);
        Start(Peer, Leap, 1000);
        At(1002);
        Assert.Equal(serial, Only().Serial);
        Assert.Equal(Seconds(1), Only().PreviousAgeSeconds);

        End(Peer, 1000, 1002);
        At(1003);
        Start(Peer, Leap, 1000);
        At(1004);
        Assert.True(Only().Ended);
        Assert.Equal(serial, Only().Serial);

        Start(Peer, Leap, 1600);
        At(1600);
        Assert.NotEqual(serial, Only().Serial);
    }

    [Fact]
    public void Casts_Of_One_Actor_Run_Beside_Each_Other()
    {
        Start(Peer, "skill.falling-star", 1000);
        Start(Peer, "skill.frost-nova", 1033);
        Start(Peer, "skill.multishot", 1048);

        At(1050);

        Assert.Equal(3, _book.Count);
        Assert.Equal("skill.multishot", Of(Peer).SkillKey);
        for (int i = 0; i < _book.Count; i++)
        {
            Assert.False(_book[i].Ended);
        }
    }

    [Fact]
    public void The_Old_Three_Are_Never_Listed_And_Their_Ends_Change_Nothing()
    {
        Start(Peer, "skill.cleave", 1000);
        Start(Peer, "skill.bolt", 1000, resync: true);
        Start(Peer, "skill.mend", 1000);
        Assert.Equal(0, _book.StartLocal("skill.cleave", Own, 500, Vector3.Zero, Vector3.UnitX, null));
        At(1001, 501);
        Assert.Equal(0, _book.Count);
        Assert.False(_book.TryGetNewest(Peer, out _));

        Start(Peer, Dash, 1100);
        End(Peer, 1000, 1002);
        At(1102);
        Assert.False(Only().Ended);
        Assert.Equal(float.PositiveInfinity, Only().EndedAtSeconds);
    }

    [Fact]
    public void A_Start_Of_The_Own_Actor_From_The_Wire_Starts_Nothing()
    {
        Start(Own, Leap, 1000);
        At(1001);
        Assert.Equal(0, _book.Count);

        Start(Own, Dash, 1010);
        At(1011);
        Assert.Equal(0, _book.Count);
    }

    [Theory]
    [InlineData(CastEndReason.LeftCombat, 5, 4, 4)]
    [InlineData(CastEndReason.LeftCombat, 10, 9, 9)]
    [InlineData(CastEndReason.LeftCombat, 11, 10, 50)]
    [InlineData(CastEndReason.LeftCombat, 50, 49, 50)]
    [InlineData(CastEndReason.LeftCombat, 51, 50, 50)]
    [InlineData(CastEndReason.Died, 30, 29, 29)]
    [InlineData(CastEndReason.Died, 0, 0, 0)]
    public void Ends_Stop_What_They_Name(CastEndReason reason, int a, int endedAt, int bodyStopsAt)
    {
        Start(Peer, Leap, 1000);
        _book.StartLocal(Leap, Own, 500, Vector3.Zero, Vector3.UnitX, null);
        _book.ConfirmLocal(500, 2000);
        End(Peer, 1000, 1000UL + (ulong)a, reason);
        End(Own, 2000, 2000UL + (ulong)a, reason);
        At(1000 + a, 500 + a);

        for (int i = 0; i < 2; i++)
        {
            RunningCast cast = _book[i];
            Assert.Equal(Seconds(endedAt), cast.EndedAtSeconds);
            Assert.Equal(Seconds(bodyStopsAt), cast.BodyStopsAtSeconds);
            Assert.True(cast.Ended);
        }
    }

    [Fact]
    public void An_End_Ahead_Of_The_Render_Tick_Waits()
    {
        Start(Peer, Leap, 1000);
        At(1045);
        End(Peer, 1000, 1052);

        At(1050);
        Assert.Equal(float.PositiveInfinity, Only().EndedAtSeconds);
        Assert.True(Only().Passed(Seconds(50)));

        At(1052);
        Assert.Equal(Seconds(51), Only().EndedAtSeconds);
    }

    [Fact]
    public void An_Unknown_End_And_A_Second_End_Change_Nothing()
    {
        Start(Peer, Leap, 1000);
        End(Peer, 999, 1002);
        End(Peer + 1, 1000, 1002);
        At(1003);
        Assert.False(Only().Ended);

        End(Peer, 1000, 1004);
        At(1005);
        End(Peer, 1000, 1002);
        At(1006);
        Assert.Equal(Seconds(3), Only().EndedAtSeconds);
    }

    [Fact]
    public void A_Refused_Own_Cast_Ends_At_Its_Present_Age()
    {
        _book.StartLocal(Leap, Own, 500, Vector3.Zero, Vector3.UnitX, null);
        At(0, 520);

        _book.EndLocal(501);
        Assert.False(Only().Ended);

        _book.EndLocal(500);
        Assert.Equal(Seconds(20), Only().EndedAtSeconds);
        Assert.Equal(Seconds(20), Only().BodyStopsAtSeconds);
        Assert.True(Only().Ended);
    }

    [Fact]
    public void A_Finished_Cast_Lingers_With_Its_Age_Running_On()
    {
        Start(Peer, Dash, 1000);
        At(1000);

        At(1073);
        Assert.Equal(Seconds(73), Only().AgeSeconds);
        Assert.False(Only().Ended);
        At(1074);
        Assert.Equal(0, _book.Count);
    }

    [Fact]
    public void An_Ended_Cast_Lingers_After_Its_End_Or_Its_Body()
    {
        Start(Peer, Dash, 1000);
        End(Peer, 1000, 1004);
        At(1034);
        Assert.Equal(1, _book.Count);
        At(1035);
        Assert.Equal(0, _book.Count);

        Start(Peer, Dash, 2000);
        At(2000);
        End(Peer, 2000, 2008, CastEndReason.LeftCombat);
        At(2052);
        Assert.Equal(1, _book.Count);
        At(2053);
        Assert.Equal(0, _book.Count);
    }

    [Fact]
    public void A_Clock_Going_Back_Passes_No_Mark_Again()
    {
        Start(Peer, Leap, 1000);
        At(1000);
        At(1012);
        At(1008);

        Assert.Equal(Seconds(12), Only().AgeSeconds);
        Assert.False(Only().Passed(Seconds(10)));
    }

    [Fact]
    public void The_Own_Cast_Locks_Its_Ticks()
    {
        _book.StartLocal(Dash, Own, 500, Vector3.Zero, Vector3.UnitX, null);

        Assert.False(_book.IsLocalLocked(499));
        Assert.True(_book.IsLocalLocked(500));
        Assert.True(_book.IsLocalLocked(521));
        Assert.False(_book.IsLocalLocked(522));

        _book.EndLocal(500);
        Assert.False(_book.IsLocalLocked(510));

        Start(Peer, Dash, 500);
        At(510);
        Assert.False(_book.IsLocalLocked(510));
    }

    [Fact]
    public void A_Full_Book_Keeps_The_Own_Cast()
    {
        _book.StartLocal(Dash, Own, 500, Vector3.Zero, Vector3.UnitX, null);
        for (int i = 0; i < 127; i++)
        {
            Start(100 + i, Leap, 1000UL + (ulong)i, snapshotTick: 1100);
        }

        End(105, 1005, 1006);
        At(1010, 500);
        Assert.Equal(RunningCast.MaxCasts, _book.Count);

        Start(900, Leap, 1100);
        At(1010, 500);
        Assert.Equal(RunningCast.MaxCasts, _book.Count);
        Assert.False(_book.TryGetNewest(105, out _));
        Assert.True(_book.TryGetNewest(100, out _));

        Start(901, Leap, 1101);
        At(1010, 500);
        Assert.Equal(RunningCast.MaxCasts, _book.Count);
        Assert.False(_book.TryGetNewest(100, out _));
        Assert.True(_book.TryGetNewest(Own, out _));
        Assert.True(_book.TryGetNewest(901, out _));
    }

    [Fact]
    public void Clear_Counts_On()
    {
        _book.StartLocal(Dash, Own, 500, Vector3.Zero, Vector3.UnitX, null);
        Start(Peer, Leap, 1000);
        Strengthen(Peer, 1000, 1640);
        At(1001, 501);

        _book.Clear();
        Assert.Equal(0, _book.Count);
        Assert.Equal(0, _book.StrengtheningCount);
        Assert.False(_book.IsLocalLocked(501));

        Start(Peer, Leap, 10);
        At(11);
        Assert.Equal(3, Only().Serial);
    }

    [Fact]
    public void Subscribing_Twice_Enters_A_Start_Once()
    {
        _book.Subscribe(_hub);

        Start(Peer, Leap, 1000);
        At(1001);

        Assert.Equal(1, Only().Serial);
    }

    [Fact]
    public void A_Join_Replaces_Everything_With_What_Runs()
    {
        Start(Peer + 5, Leap, 10);
        At(11);

        _book.ApplyJoin(new JoinAcceptedMessage(
            "session",
            Own,
            1030,
            null,
            RunningCasts:
            [
                new CastEventDelta(Peer, SkillKind.LeapStrike, Eye, Vector3.UnitX, 7f, Leap, 1000),
                new CastEventDelta(Own, SkillKind.DashStrike, Eye, Vector3.UnitX, 5f, Dash, 1020)
            ],
            Strengthenings: [new StrengthenDelta(Peer, 900, 1540, 25)]));
        At(1030);

        RunningCast cast = Only();
        Assert.Equal(Peer, cast.CasterActorId);
        Assert.Equal(cast.AgeSeconds, cast.PreviousAgeSeconds);
        Assert.Equal(1, _book.StrengtheningCount);
        Assert.Equal(Seconds(130), _book.StrengtheningAt(0).AgeSeconds);
    }

    [Fact]
    public void Another_Players_Strengthening_Is_Listed_From_Its_Start()
    {
        Strengthen(Peer, 1000, 1640);

        At(999, estimatedTick: 1005);
        Assert.Equal(0, _book.StrengtheningCount);
        Assert.False(_book.TryGetStrengthening(Peer, out _));

        At(1000, estimatedTick: 1006);
        Assert.True(_book.TryGetStrengthening(Peer, out Strengthening s));
        Assert.False(s.IsLocal);
        Assert.Equal(0f, s.AgeSeconds);
        Assert.Equal(10f, s.RemainingSeconds);
        Assert.Equal(10f, s.TotalSeconds);
        Assert.Equal(0f, s.EndedForSeconds);
    }

    [Fact]
    public void A_Strengthening_Is_Renewed_Ended_And_Lingers()
    {
        Strengthen(Own, 1000, 1640);
        At(0, estimatedTick: 1100);
        Assert.True(_book.TryGetStrengthening(Own, out Strengthening s));
        Assert.True(s.IsLocal);
        Assert.Equal(Seconds(100), s.AgeSeconds);

        At(0, estimatedTick: 1290);
        Strengthen(Own, 1300, 1940);
        At(0, estimatedTick: 1310);
        Assert.Equal(1, _book.StrengtheningCount);
        Assert.Equal(Seconds(310), _book.StrengtheningAt(0).AgeSeconds);
        Assert.Equal(Seconds(630), _book.StrengtheningAt(0).RemainingSeconds);

        Strengthen(Own, 1300, 1400);
        At(0, estimatedTick: 1410);
        Assert.Equal(0f, _book.StrengtheningAt(0).RemainingSeconds);
        Assert.Equal(Seconds(10), _book.StrengtheningAt(0).EndedForSeconds);

        At(0, estimatedTick: 1431);
        Assert.Equal(1, _book.StrengtheningCount);
        At(0, estimatedTick: 1432);
        Assert.Equal(0, _book.StrengtheningCount);
    }

    [Fact]
    public void At_Most_Sixty_Four_Strengthenings_Are_Kept()
    {
        for (int i = 0; i < 70; i++)
        {
            Strengthen(100 + i, 1000, 1640);
        }

        At(1001);

        Assert.Equal(64, _book.StrengtheningCount);
    }

    [Fact]
    public void An_Index_Outside_The_List_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _book[0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => _book.StrengtheningAt(0));
    }

    [Fact]
    public void Advance_Allocates_Nothing()
    {
        for (int i = 0; i < RunningCast.MaxCasts; i++)
        {
            Start(100 + i, Leap, 1000);
        }

        Strengthen(Peer, 1000, 1640);
        At(1000);
        double tick = 1000d;

        AllocationAssert.AtMost(0, () => At(tick += 0.001));

        Assert.Equal(RunningCast.MaxCasts, _book.Count);
    }
}

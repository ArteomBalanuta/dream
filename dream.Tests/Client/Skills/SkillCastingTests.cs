using Dream.Client.Skills;
using Dream.Multiplayer.Protocol;
using Dream.Rendering.SkillContracts;
using Dream.Simulation.Content;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Skills;

public class SkillCastingTests
{
    private const int Own = 7;
    private const string Dash = "skill.dash-strike";
    private const string Leap = "skill.leap-slam";

    private sealed class FakeHost : ISkillCastingHost
    {
        public int LocalActorId { get; set; } = Own;

        public ulong NextCommand { get; set; } = 40;

        public Vector3 Feet { get; set; } = new(1f, 0f, 1f);

        public Vector3 Facing { get; set; } = Vector3.UnitZ;

        public Vector3? Ground { get; set; } = new Vector3(4f, 0f, 1f);

        public CastRefusal Refusal { get; set; }

        public CastRefusal Motion { get; set; }

        public LandingProblem Landing { get; set; }

        // Where the landing check puts the body instead of above the asked point.
        public Vector3? Shortened { get; set; }

        public PlayerInteractionMode Mode { get; set; } = PlayerInteractionMode.Combat;

        public List<(string Key, SkillAimData Aim, ulong Command)> Sent { get; } = [];

        public List<(string Key, SkillAimData Aim, ulong Command)> Begun { get; } = [];

        public List<ulong> Ended { get; } = [];

        public List<string> Shown { get; } = [];

        public bool TryPickGround(out Vector3 point)
        {
            point = Ground ?? default;
            return Ground.HasValue;
        }

        public CastRefusal? Check(string skillKey, in SkillAimData aim, ulong command) =>
            Refusal == CastRefusal.None ? null : Refusal;

        public LandingResult CheckLanding(Vector3 target, float range) =>
            new(Landing, Shortened ?? (target + new Vector3(0f, 0.5f, 0f)), Shortened.HasValue);

        public ulong Send(string skillKey, in SkillAimData aim, ulong command)
        {
            Sent.Add((skillKey, aim, command));
            return (ulong)Sent.Count;
        }

        public CastRefusal BeginLocalMove(string skillKey, in SkillAimData aim, ulong command)
        {
            if (Motion == CastRefusal.None)
            {
                Begun.Add((skillKey, aim, command));
            }

            return Motion;
        }

        public void EndLocalMove(ulong command) => Ended.Add(command);

        public void ShowReason(string reason) => Shown.Add(reason);
    }

    private readonly FakeHost _host = new();
    private readonly SceneEventHub _hub = new();
    private readonly CastBook _book = new();
    private readonly SkillCasting _casting;

    public SkillCastingTests()
    {
        _book.Subscribe(_hub);
        _casting = new SkillCasting(_host, _book);
    }

    private void Cast(string key, int slot = 0)
    {
        Assert.True(_casting.Press(slot, key));
        _casting.Update(gateOpen: true);
    }

    private void At(double localTicks) => _book.Advance(new CastClocks(localTicks, localTicks, localTicks, Own));

    private static AuthoritativeActionResult Result(ulong sequence, bool accepted, ulong tick = 100) =>
        new("s", sequence, tick, accepted, null);

    private void NothingHappened(string reason)
    {
        Assert.Empty(_host.Sent);
        Assert.Empty(_host.Begun);
        At(40);
        Assert.Equal(0, _book.Count);
        Assert.Equal([reason], _host.Shown);
    }

    [Fact]
    public void A_Dash_Goes_Along_The_Facing_And_Waits_For_Update()
    {
        _host.Facing = new Vector3(3f, 0f, 0f);

        Assert.True(_casting.Press(0, Dash));
        Assert.Empty(_host.Sent);
        _casting.Update(gateOpen: true);

        (string key, SkillAimData aim, ulong command) = Assert.Single(_host.Sent);
        Assert.Equal((Dash, 40UL), (key, command));
        Assert.Equal(Vector3.UnitX, aim.Direction);
        Assert.Null(aim.Target);
        Assert.Equal(_host.Sent, _host.Begun);
        At(41);
        Assert.Equal(1, _book.Count);
        Assert.True(_book[0].IsLocal);
        Assert.Equal(Own, _book[0].CasterActorId);
        Assert.Equal(_host.Feet, _book[0].Origin);
        Assert.Equal(Vector3.UnitX, _book[0].Direction);
        Assert.Empty(_host.Shown);
    }

    [Fact]
    public void Where_A_Leap_Goes()
    {
        Cast(Leap);

        SkillAimData aim = Assert.Single(_host.Sent).Aim;
        Assert.Equal(new Vector3(4f, 0f, 1f), aim.Target);
        Assert.Equal(new Vector3(4f, 0.5f, 1f), aim.LeapPlace);
        Assert.Equal(Vector3.UnitX, aim.Direction);
        At(41);
        Assert.Equal(aim.Target, _book[0].Target);
    }

    [Fact]
    public void A_Far_Leap_Is_Moved_Into_Range()
    {
        _host.Ground = new Vector3(13f, 0f, 1f);

        Cast(Leap);

        Assert.Equal(7.95f, Assert.Single(_host.Sent).Aim.Target!.Value.X, 3);
    }

    [Fact]
    public void A_Shortened_Leap_Sends_The_Place_Where_It_Comes_Down()
    {
        _host.Shortened = new Vector3(2f, 0.5f, 1f);

        Cast(Leap);

        SkillAimData aim = Assert.Single(_host.Sent).Aim;
        Assert.Equal(new Vector3(2f, 0f, 1f), aim.Target);
        Assert.Equal(new Vector3(2f, 0.5f, 1f), aim.LeapPlace);
    }

    [Fact]
    public void No_Ground_No_Leap()
    {
        _host.Ground = null;

        Cast(Leap);

        NothingHappened(CastChecks.Say(CastRefusal.NoGround));
    }

    [Fact]
    public void A_Leap_Outside_Combat_Mode_Says_So_Before_It_Looks_For_Ground()
    {
        _host.Mode = PlayerInteractionMode.Building;
        _host.Ground = null;

        Cast(Leap);

        NothingHappened(CastChecks.Say(CastRefusal.NotInCombat));
    }

    [Fact]
    public void A_Landing_That_Cannot_Be_Is_Shown()
    {
        _host.Landing = LandingProblem.TooHigh;

        Cast(Leap);

        NothingHappened(CastChecks.Say(CastRefusal.TooHigh));
    }

    [Theory]
    [InlineData(CastRefusal.Dead)]
    [InlineData(CastRefusal.NotInCombat)]
    [InlineData(CastRefusal.NotEnoughMana)]
    [InlineData(CastRefusal.OnCooldown)]
    [InlineData(CastRefusal.StillCasting)]
    public void Each_Refusal_Is_Shown_And_Not_Sent(CastRefusal refusal)
    {
        _host.Refusal = refusal;

        Cast(Dash);

        NothingHappened(CastChecks.Say(refusal));
    }

    [Theory]
    [InlineData(CastRefusal.StillCasting)]
    [InlineData(CastRefusal.Flying)]
    public void A_Motion_That_Will_Not_Begin_Sends_Nothing(CastRefusal refusal)
    {
        _host.Motion = refusal;

        Cast(Dash);

        NothingHappened(CastChecks.Say(refusal));
    }

    [Fact]
    public void Without_The_Servers_Actor_Id_Nothing_Starts_Or_Is_Sent()
    {
        _host.LocalActorId = 0;

        Cast(Dash);
        Cast(Leap, 1);

        Assert.Empty(_host.Sent);
        Assert.Empty(_host.Begun);
        At(41);
        Assert.Equal(0, _book.Count);
    }

    [Fact]
    public void The_Own_Copy_And_The_Servers_Entry_Are_One_Cast()
    {
        Cast(Dash);
        At(41);

        _hub.Publish(new CastStartReceived(
            new CastEventDelta(Own, SkillKind.DashStrike, Vector3.Zero, Vector3.UnitZ, 5f, Dash, 100), 100, false));
        At(42);

        Assert.Equal(1, _book.Count);
        Assert.True(_book[0].IsLocal);
    }

    [Fact]
    public void An_Accepted_Cast_Goes_On_And_Takes_The_Servers_Tick()
    {
        Cast(Dash);
        At(41);

        _casting.ObserveResult(Result(1, accepted: true, tick: 100));
        At(42);

        Assert.False(_book[0].Ended);
        Assert.Empty(_host.Ended);
        // Only a cast that knows its server tick can be named by an end.
        _hub.Publish(new CastEndReceived(new CastEndDelta(Own, 100, 102, CastEndReason.Died)));
        At(43);
        Assert.True(_book[0].Ended);
    }

    [Fact]
    public void A_Refused_Cast_Ends_Its_Copy_And_Its_Motion()
    {
        Cast(Dash);
        At(41);

        _casting.ObserveResult(Result(1, accepted: false));
        At(42);

        Assert.True(_book[0].Ended);
        Assert.Equal([40UL], _host.Ended);
    }

    [Fact]
    public void An_Answer_For_Another_Request_Changes_Nothing()
    {
        Cast(Dash);
        At(41);

        _casting.ObserveResult(Result(99, accepted: false));
        At(42);

        Assert.False(_book[0].Ended);
        Assert.Empty(_host.Ended);
    }

    [Fact]
    public void Without_An_Answer_The_Copy_Ends_By_Its_Marks()
    {
        Cast(Dash);

        At(41);
        At(200);

        Assert.Equal(0, _book.Count);
        Assert.Empty(_host.Ended);
    }

    [Fact]
    public void Only_The_Last_Eight_Requests_Wait_For_An_Answer()
    {
        for (int i = 0; i < 9; i++)
        {
            _host.NextCommand = 40 + (ulong)i;
            Cast(Dash);
        }

        _casting.ObserveResult(Result(1, accepted: false));
        Assert.Empty(_host.Ended);

        _casting.ObserveResult(Result(2, accepted: false));
        Assert.Equal([41UL], _host.Ended);
    }

    [Theory]
    [InlineData("skill.cleave")]
    [InlineData("skill.bolt")]
    [InlineData("skill.mend")]
    [InlineData("skill.whirlwind")]
    [InlineData("skill.ground-slam")]
    [InlineData("skill.multishot")]
    [InlineData("skill.falling-star")]
    [InlineData("skill.frost-nova")]
    [InlineData("skill.war-cry")]
    public void The_Others_Go_Out_As_Before(string key)
    {
        // Also while the server's id is unknown: they have no copy.
        _host.LocalActorId = 0;

        Assert.True(_casting.Press(2, key));

        (string sent, SkillAimData aim, ulong command) = Assert.Single(_host.Sent);
        Assert.Equal((key, 0UL), (sent, command));
        Assert.Equal(default, aim);
        _casting.Update(gateOpen: true);
        Assert.Single(_host.Sent);
        Assert.Empty(_host.Begun);
        At(41);
        Assert.Equal(0, _book.Count);
    }

    [Fact]
    public void A_Key_That_Is_No_Skill_Is_Refused()
    {
        Assert.False(_casting.Press(0, "skill.nothing"));
        _casting.Update(gateOpen: true);

        Assert.Empty(_host.Sent);
    }

    [Fact]
    public void Presses_Of_One_Frame_Go_In_Slot_Order()
    {
        Assert.True(_casting.Press(3, Leap));
        Assert.True(_casting.Press(1, Dash));

        _casting.Update(gateOpen: true);
        _casting.Update(gateOpen: true);

        Assert.Equal([Dash, Leap], _host.Sent.Select(sent => sent.Key));
    }

    [Fact]
    public void A_Closed_Gate_Drops_The_Press()
    {
        Assert.True(_casting.Press(0, Dash));
        _casting.Update(gateOpen: false);
        _casting.Update(gateOpen: true);

        Assert.Empty(_host.Sent);
        Assert.Empty(_host.Shown);
    }

    [Fact]
    public void Clear_Drops_Copies_Presses_And_Requests()
    {
        Cast(Dash);
        At(41);
        Assert.True(_casting.Press(1, Leap));

        _casting.Clear();
        _casting.Update(gateOpen: true);
        _casting.ObserveResult(Result(1, accepted: false));

        At(42);
        Assert.Equal(0, _book.Count);
        Assert.Single(_host.Sent);
        Assert.Empty(_host.Ended);
    }
}

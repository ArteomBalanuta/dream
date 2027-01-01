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
    private const string Whirlwind = "skill.whirlwind";
    private const string Leap = "skill.leap-slam";
    private const string Slam = "skill.ground-slam";
    private const string Dash = "skill.dash-strike";
    private const string Multishot = "skill.multishot";
    private const string Star = "skill.falling-star";
    private const string Frost = "skill.frost-nova";
    private const string Shout = "skill.war-cry";
    private const string Bolt = "skill.bolt";

    private sealed class FakeHost : ISkillCastingHost
    {
        public int LocalActorId { get; set; } = Own;

        public ulong NextCommand { get; set; } = 40;

        public Vector3 Feet { get; set; } = new(1f, 0f, 1f);

        public Vector3 Facing { get; set; } = Vector3.UnitZ;

        public Vector3? Ground { get; set; } = new Vector3(4f, 0f, 1f);

        public HashSet<int> Held { get; } = [];

        public bool IsAlive { get; set; } = true;

        // The height OnGround finds; null: no ground.
        public float? Height { get; set; }

        public List<Vector3> Asked { get; } = [];

        public CastRefusal Refusal { get; set; }

        // With a value, mana and cooldown are judged as the scene does.
        public int? Mana { get; set; }

        public int LastManaHeld { get; private set; }

        public CastRefusal Motion { get; set; }

        public LandingProblem Landing { get; set; }

        // Where the landing check puts the body instead of above the asked point.
        public Vector3? Shortened { get; set; }

        public CastRefusal StarRefusal { get; set; }

        public PlayerInteractionMode Mode { get; set; } = PlayerInteractionMode.Combat;

        public List<(string Key, SkillAimData Aim, ulong Command)> Sent { get; } = [];

        public List<(string Key, SkillAimData Aim, ulong Command)> Begun { get; } = [];

        public List<ulong> Ended { get; } = [];

        public List<string> Shown { get; } = [];

        public bool IsHeld(int slot) => Held.Contains(slot);

        public bool TryPickGround(out Vector3 point)
        {
            point = Ground ?? default;
            return Ground.HasValue;
        }

        public Vector3 OnGround(Vector3 point)
        {
            Asked.Add(point);
            return Height is { } height ? new Vector3(point.X, height, point.Z) : point;
        }

        public CastRefusal? Check(string skillKey, in SkillAimData aim, ulong command, int manaHeld, bool unanswered)
        {
            LastManaHeld = manaHeld;
            if (Refusal != CastRefusal.None)
            {
                return Refusal;
            }

            if (Mana is not { } mana)
            {
                return null;
            }

            Assert.True(ContentCatalog.Shipped.TryGetSkill(skillKey, out SkillDefinition skill));
            if (unanswered)
            {
                return CastRefusal.OnCooldown;
            }

            return mana - manaHeld < skill.ManaCost ? CastRefusal.NotEnoughMana : null;
        }

        public LandingResult CheckLanding(Vector3 target, float range) =>
            new(Landing, Shortened ?? (target + new Vector3(0f, 0.5f, 0f)), Shortened.HasValue);

        public CastRefusal CheckStarPlace(string skillKey, Vector3 target, out Vector3 place)
        {
            place = StarRefusal == CastRefusal.None ? target : default;
            return StarRefusal;
        }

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

    private void Update() => _casting.Update(gateOpen: true);

    private void Cast(string key, int slot = 0)
    {
        Assert.True(_casting.Press(slot, key));
        Update();
    }

    private void BeginAim(string key = Leap, int slot = 0)
    {
        _host.Held.Add(slot);
        Cast(key, slot);
    }

    private void At(double localTicks) => _book.Advance(new CastClocks(localTicks, localTicks, localTicks, Own));

    private static AuthoritativeActionResult Result(
        ulong sequence, bool accepted, ulong tick = 100, string? used = null) =>
        new("s", sequence, tick, accepted, used is null ? null : new AbilityUsedResult(used, 0, 0, 0));

    private IEnumerable<string> SentKeys => _host.Sent.Select(sent => sent.Key);

    private void NothingHappened(CastRefusal reason)
    {
        Assert.Empty(_host.Sent);
        Assert.Empty(_host.Begun);
        At(40);
        Assert.Equal(0, _book.Count);
        Assert.Equal([CastChecks.Say(reason)], _host.Shown);
    }

    [Theory]
    [InlineData(Whirlwind, false)]
    [InlineData(Leap, true)]
    [InlineData(Slam, false)]
    [InlineData(Dash, false)]
    [InlineData(Multishot, false)]
    [InlineData(Star, true)]
    [InlineData(Frost, false)]
    [InlineData(Shout, false)]
    public void Each_Of_The_Eight_Starts_A_Copy(string key, bool atAPoint)
    {
        Assert.True(_casting.Press(0, key));
        Assert.Empty(_host.Sent);
        Update();

        (string sent, SkillAimData aim, ulong command) = Assert.Single(_host.Sent);
        Assert.Equal((key, 40UL), (sent, command));
        Assert.Equal(atAPoint ? Vector3.UnitX : Vector3.UnitZ, aim.Direction);
        Assert.Equal(atAPoint ? new Vector3(4f, 0f, 1f) : (Vector3?)null, aim.Target);
        Assert.Equal(_host.Sent, _host.Begun);
        At(41);
        Assert.Equal(1, _book.Count);
        Assert.Equal(key, _book[0].SkillKey);
        Assert.True(_book[0].IsLocal);
        Assert.Equal(Own, _book[0].CasterActorId);
        Assert.Equal(_host.Feet, _book[0].Origin);
        Assert.Equal(aim.Direction, _book[0].Direction);
        Assert.Equal(aim.Target, _book[0].Target);
        Assert.Empty(_host.Shown);
    }

    [Theory]
    [InlineData("skill.cleave")]
    [InlineData(Bolt)]
    [InlineData("skill.mend")]
    public void The_Old_Three_Go_Out_As_Before(string key)
    {
        // Also while the server's id is unknown: they have no copy.
        _host.LocalActorId = 0;

        Assert.True(_casting.Press(2, key));

        (string sent, SkillAimData aim, ulong command) = Assert.Single(_host.Sent);
        Assert.Equal((key, 0UL), (sent, command));
        Assert.Equal(default, aim);
        Update();
        Assert.Single(_host.Sent);
        Assert.Empty(_host.Begun);
        At(41);
        Assert.Equal(0, _book.Count);
    }

    [Theory]
    [InlineData(Leap, 2.5f)]
    [InlineData(Star, 3f)]
    public void Holding_Aims_And_Letting_Go_Casts(string key, float radius)
    {
        BeginAim(key);
        for (int frame = 0; frame < 20; frame++)
        {
            Update();

            AimPreview preview = _casting.Preview;
            Assert.True(preview.Visible);
            Assert.Equal(key, preview.SkillKey);
            Assert.Equal(new Vector3(4f, 0f, 1f), preview.Place);
            Assert.Equal(radius, preview.RadiusMetres);
            Assert.Equal(AimVerdict.Possible, preview.Verdict);
            Assert.Null(preview.Reason);
        }

        Assert.Empty(_host.Sent);
        Assert.Empty(_host.Begun);

        _host.Held.Clear();
        Update();

        Assert.Equal([key], SentKeys);
        Assert.Equal(AimPreview.None, _casting.Preview);
        Update();
        Assert.Single(_host.Sent);
    }

    [Theory]
    [InlineData(Leap, -1)]
    [InlineData(Star, -1)]
    [InlineData(Leap, 2)]
    [InlineData(Star, 5)]
    public void A_Press_Without_A_Key_Casts_At_Once(string key, int slot)
    {
        // Another key being down is none of this press's business.
        _host.Held.Add(0);

        Cast(key, slot);

        Assert.Equal([key], SentKeys);
        Assert.Equal(AimPreview.None, _casting.Preview);
    }

    [Theory]
    [InlineData("gate")]
    [InlineData("cancel")]
    [InlineData("other")]
    [InlineData("old")]
    [InlineData("death")]
    [InlineData("mode")]
    [InlineData("clear")]
    public void Every_Way_To_End_An_Aim(string way)
    {
        BeginAim();
        Assert.True(_casting.Preview.Visible);

        switch (way)
        {
            case "gate":
                _casting.Update(gateOpen: false);
                break;
            case "cancel":
                Assert.True(_casting.CancelAim());
                Assert.Equal(AimPreview.None, _casting.Preview);
                Update();
                break;
            case "other":
                Cast(Frost, 1);
                break;
            case "old":
                Cast(Bolt, 1);
                break;
            case "death":
                _host.IsAlive = false;
                Update();
                break;
            case "mode":
                _host.Mode = PlayerInteractionMode.Building;
                Update();
                break;
            default:
                _casting.Clear();
                Update();
                break;
        }

        Assert.Equal(AimPreview.None, _casting.Preview);
        Assert.False(_casting.CancelAim());
        _host.Held.Clear();
        Update();

        string[] sent = way == "other" ? [Frost] : way == "old" ? [Bolt] : [];
        Assert.Equal(sent, SentKeys);
        Assert.Empty(_host.Shown);
    }

    [Fact]
    public void Keys_Of_One_Frame_Go_In_Slot_Order()
    {
        Assert.True(_casting.Press(3, Frost));
        Assert.True(_casting.Press(1, Dash));
        Update();
        Update();
        Assert.Equal([Dash, Frost], SentKeys);

        _host.Sent.Clear();
        Assert.True(_casting.Press(0, Frost));
        Assert.True(_casting.Press(-1, Dash));
        Assert.True(_casting.Press(-1, Shout));
        Update();
        Assert.Equal([Dash, Shout, Frost], SentKeys);
    }

    [Fact]
    public void A_Later_Slot_Of_The_Same_Frame_Ends_An_Aim_And_An_Earlier_One_Does_Not()
    {
        _host.Held.Add(0);
        Assert.True(_casting.Press(1, Frost));
        Assert.True(_casting.Press(0, Leap));
        Update();
        Assert.Equal([Frost], SentKeys);
        Assert.Equal(AimPreview.None, _casting.Preview);

        _host.Sent.Clear();
        Assert.True(_casting.Press(1, Bolt));
        Assert.True(_casting.Press(0, Leap));
        Update();
        Assert.Equal([Bolt], SentKeys);
        Assert.Equal(AimPreview.None, _casting.Preview);

        _host.Sent.Clear();
        _host.Held.Clear();
        _host.Held.Add(2);
        Assert.True(_casting.Press(2, Leap));
        Assert.True(_casting.Press(1, Frost));
        Assert.True(_casting.Press(0, Bolt));
        Update();
        Assert.Equal([Bolt, Frost], SentKeys);
        Assert.Equal(Leap, _casting.Preview.SkillKey);
    }

    [Fact]
    public void No_Aim_Outside_Combat_Mode()
    {
        _host.Mode = PlayerInteractionMode.Building;
        _host.Ground = null;

        BeginAim();
        Update();
        Update();
        Assert.Equal(AimPreview.None, _casting.Preview);
        _host.Held.Clear();
        Update();

        NothingHappened(CastRefusal.NotInCombat);
    }

    [Fact]
    public void A_Dead_Player_Aims_Nothing_And_Is_Told()
    {
        _host.IsAlive = false;
        _host.Ground = null;

        BeginAim();

        Assert.Equal(AimPreview.None, _casting.Preview);
        NothingHappened(CastRefusal.Dead);
    }

    [Fact]
    public void Without_The_Servers_Actor_Id_Nothing_Starts_Or_Is_Sent()
    {
        _host.LocalActorId = 0;

        Cast(Dash);
        BeginAim(Leap, 1);

        Assert.Equal(AimPreview.None, _casting.Preview);
        Assert.Empty(_host.Sent);
        Assert.Empty(_host.Begun);
        At(41);
        Assert.Equal(0, _book.Count);
    }

    [Theory]
    [InlineData(Leap, 6.95f)]
    [InlineData(Star, 15.95f)]
    public void The_Preview_Is_What_Is_Sent(string key, float reach)
    {
        // No ground under the cursor.
        _host.Ground = null;
        BeginAim(key);
        Assert.Equal(AimPreview.None, _casting.Preview);

        // In range: the point as it is.
        _host.Ground = new Vector3(3f, 0f, 1f);
        Update();
        Assert.Equal(new Vector3(3f, 0f, 1f), _casting.Preview.Place);
        Assert.Empty(_host.Asked);

        // Out of range: clamped, and the height read again from above the higher of feet and point.
        _host.Ground = new Vector3(61f, 3f, 1f);
        _host.Height = 2f;
        Update();
        Assert.Equal(1f + reach, _casting.Preview.Place.X, 3);
        Assert.Equal(2f, _casting.Preview.Place.Y);
        Assert.Equal(3f + LandingCheck.MaxRise, _host.Asked[^1].Y, 3);
        Vector3 shown = _casting.Preview.Place;

        _host.Held.Clear();
        Update();

        SkillAimData aim = Assert.Single(_host.Sent).Aim;
        Assert.Equal(shown, aim.Target);
        Assert.Equal(Vector3.UnitX, aim.Direction);
        Assert.Equal(key == Leap ? shown + new Vector3(0f, 0.5f, 0f) : default, aim.LeapPlace);
        At(41);
        Assert.Equal(shown, _book[0].Target);
    }

    [Fact]
    public void A_Shortened_Leap_Shows_And_Sends_The_Place_Where_It_Comes_Down()
    {
        _host.Shortened = new Vector3(2f, 0.5f, 1f);
        BeginAim();

        Assert.Equal(AimVerdict.Shortened, _casting.Preview.Verdict);
        Assert.Equal(new Vector3(2f, 0f, 1f), _casting.Preview.Place);
        Assert.Null(_casting.Preview.Reason);
        _host.Held.Clear();
        Update();

        SkillAimData aim = Assert.Single(_host.Sent).Aim;
        Assert.Equal(new Vector3(2f, 0f, 1f), aim.Target);
        Assert.Equal(new Vector3(2f, 0.5f, 1f), aim.LeapPlace);
    }

    [Theory]
    [InlineData(Leap, CastRefusal.TooHigh)]
    [InlineData(Star, CastRefusal.NoSight)]
    public void A_Blocked_Place_Shows_The_Asked_Point_And_Sends_Nothing(string key, CastRefusal reason)
    {
        _host.Landing = LandingProblem.TooHigh;
        _host.StarRefusal = CastRefusal.NoSight;
        BeginAim(key);

        Assert.Equal(AimVerdict.Blocked, _casting.Preview.Verdict);
        Assert.Equal(new Vector3(4f, 0f, 1f), _casting.Preview.Place);
        Assert.Equal(CastChecks.Say(reason), _casting.Preview.Reason);
        Assert.Empty(_host.Shown);
        _host.Held.Clear();
        Update();

        NothingHappened(reason);
    }

    [Fact]
    public void Mana_And_Cooldown_Are_Said_On_Letting_Go()
    {
        _host.Refusal = CastRefusal.NotEnoughMana;
        BeginAim();

        Assert.Equal(AimVerdict.Possible, _casting.Preview.Verdict);
        Assert.Empty(_host.Shown);
        _host.Held.Clear();
        Update();

        NothingHappened(CastRefusal.NotEnoughMana);
    }

    [Fact]
    public void An_Unanswered_Cast_Holds_Its_Mana()
    {
        _host.Mana = 30;
        Cast(Star, 1);

        // 30 less the 25 of the star leaves too little for the 15 of Whirlwind; the star itself is cooling.
        Cast(Whirlwind);
        Assert.Equal(25, _host.LastManaHeld);
        Cast(Star, 1);
        Assert.Equal([CastChecks.Say(CastRefusal.NotEnoughMana), CastChecks.Say(CastRefusal.OnCooldown)], _host.Shown);
        Assert.Single(_host.Sent);

        _host.NextCommand = 40 + 640;
        Cast(Whirlwind);
        Assert.Equal(25, _host.LastManaHeld);
        _host.NextCommand = 40 + 641;
        Cast(Whirlwind);
        Assert.Equal(0, _host.LastManaHeld);
        Assert.Equal([Star, Whirlwind], SentKeys);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_Answered_Cast_Holds_Nothing(bool accepted)
    {
        _host.Mana = 30;
        Cast(Star);

        _casting.ObserveResult(Result(1, accepted));
        Cast(Whirlwind);

        Assert.Equal(0, _host.LastManaHeld);
        Assert.Equal([Star, Whirlwind], SentKeys);
    }

    [Theory]
    [InlineData(Dash, CastRefusal.Dead)]
    [InlineData(Dash, CastRefusal.NotInCombat)]
    [InlineData(Dash, CastRefusal.BadAim)]
    [InlineData(Dash, CastRefusal.NotEnoughMana)]
    [InlineData(Dash, CastRefusal.OnCooldown)]
    [InlineData(Dash, CastRefusal.StillCasting)]
    [InlineData(Leap, CastRefusal.OnCooldown)]
    [InlineData(Star, CastRefusal.StillCasting)]
    public void A_Refusal_Leaves_Nothing_Behind(string key, CastRefusal refusal)
    {
        _host.Refusal = refusal;

        Cast(key);

        NothingHappened(refusal);
        _host.Refusal = CastRefusal.None;
        Cast(Frost);
        Assert.Equal(0, _host.LastManaHeld);
    }

    [Theory]
    [InlineData(CastRefusal.StillCasting)]
    [InlineData(CastRefusal.Flying)]
    public void A_Motion_That_Will_Not_Begin_Sends_Nothing(CastRefusal refusal)
    {
        _host.Motion = refusal;

        Cast(Dash);

        NothingHappened(refusal);
    }

    [Theory]
    [InlineData(Leap)]
    [InlineData(Star)]
    public void No_Ground_No_Cast_At_A_Point(string key)
    {
        _host.Ground = null;

        Cast(key);

        NothingHappened(CastRefusal.NoGround);
    }

    [Fact]
    public void Each_Answer()
    {
        // Accepted: the copy runs on and can be named by the server's tick.
        Cast(Dash);
        At(41);
        _casting.ObserveResult(Result(1, accepted: true, tick: 100));
        At(42);
        Assert.False(_book[0].Ended);
        _hub.Publish(new CastEndReceived(new CastEndDelta(Own, 100, 102, CastEndReason.Died)));
        At(43);
        Assert.True(_book[0].Ended);
        Assert.Empty(_host.Ended);

        // Refused before the take-off and after it.
        foreach (int age in new[] { 2, 12 })
        {
            _casting.Clear();
            _host.Sent.Clear();
            _host.Ended.Clear();
            Cast(Dash);
            At(40 + age);
            _casting.ObserveResult(Result(1, accepted: false));
            At(41 + age);
            Assert.True(_book[0].Ended);
            Assert.Equal([40UL], _host.Ended);
        }

        // Late: the copy is long gone, the motion is still taken back.
        _casting.Clear();
        _host.Sent.Clear();
        _host.Ended.Clear();
        Cast(Dash);
        At(41);
        At(400);
        _casting.ObserveResult(Result(1, accepted: false));
        Assert.Equal(0, _book.Count);
        Assert.Equal([40UL], _host.Ended);

        // Missing: the copy ends by its marks.
        _host.Ended.Clear();
        Cast(Dash);
        At(41);
        At(400);
        Assert.Equal(0, _book.Count);
        Assert.Empty(_host.Ended);
    }

    [Fact]
    public void An_Answer_For_Another_Request_Changes_Nothing()
    {
        Cast(Dash);
        At(41);

        _casting.ObserveResult(Result(99, accepted: false));
        _casting.ObserveResult(Result(98, accepted: true, used: Bolt));
        _casting.ObserveResult(Result(97, accepted: true, used: "potion.health"));
        _casting.ObserveResult(Result(96, accepted: false, used: Frost));
        At(42);

        Assert.Equal(1, _book.Count);
        Assert.False(_book[0].Ended);
        Assert.Empty(_host.Ended);
    }

    [Fact]
    public void An_Accepted_Cast_Without_A_Request_Of_Ours_Gets_A_Copy_Without_Motion()
    {
        _casting.ObserveResult(Result(9, accepted: true, tick: 100, used: Frost));

        At(41);
        Assert.Equal(1, _book.Count);
        Assert.True(_book[0].IsLocal);
        Assert.Equal(Frost, _book[0].SkillKey);
        Assert.Equal(_host.Feet, _book[0].Origin);
        Assert.Equal(_host.Facing, _book[0].Direction);
        Assert.Null(_book[0].Target);
        Assert.Empty(_host.Begun);
        Assert.Empty(_host.Sent);

        // While it runs, a second answer starts nothing.
        int serial = _book[0].Serial;
        _casting.ObserveResult(Result(10, accepted: true, tick: 101, used: Frost));
        At(42);
        Assert.Equal(serial, _book[0].Serial);

        // It is named by the result's tick.
        _hub.Publish(new CastEndReceived(new CastEndDelta(Own, 100, 102, CastEndReason.Died)));
        At(43);
        Assert.True(_book[0].Ended);
    }

    [Fact]
    public void An_Accepted_Old_Style_Answer_For_A_Cast_Just_Begun_Starts_No_Second_Copy()
    {
        // Not yet in the list the book shows.
        Cast(Dash);

        _casting.ObserveResult(Result(9, accepted: true, used: Dash));
        At(41);

        Assert.Equal(1, _book.Count);
        _casting.ObserveResult(Result(1, accepted: false));
        At(42);
        Assert.True(_book[0].Ended);
    }

    [Fact]
    public void The_Ninth_Request_Drops_The_Oldest()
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

    [Fact]
    public void A_Key_That_Is_No_Skill_Is_Refused()
    {
        Assert.False(_casting.Press(0, "skill.nothing"));
        Assert.False(_casting.Press(6, Dash));
        Assert.False(_casting.Press(-2, Dash));
        Update();

        Assert.Empty(_host.Sent);
    }

    [Fact]
    public void A_Closed_Gate_Drops_The_Press()
    {
        Assert.True(_casting.Press(0, Dash));
        _casting.Update(gateOpen: false);
        Update();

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
        Update();
        _casting.ObserveResult(Result(1, accepted: false));

        At(42);
        Assert.Equal(0, _book.Count);
        Assert.Single(_host.Sent);
        Assert.Empty(_host.Ended);
    }
}

using System.Diagnostics;
using Dream.Client.World;
using Dream.Simulation.Content;
using Dream.Simulation.Players;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Prediction;

// One cast from a key on the scene. Own: the scene's own body per frame, from the frame of the key press on.
internal sealed record Cast(string Skill, int TicksEachWay, Vector3 From, List<Vector3> Own, bool Accepted, float ServerMoved);

// A client that was moved by hand as fast as a dash. Ahead: how far the scene's body got from the server's at most.
// Apart: how far they are apart half a second and more later. ServerMoved: how far the server's body went meanwhile.
internal sealed record Jolt(string After, float Ahead, float Apart, float ServerMoved);

// The unit's two recordings of the scene: every cast with 0, 2 and 4 ticks of delay each way (0, 62 and 125 ms there and
// back), which two classes share, and the pushes without delay. Two, as the runner ends a test that is silent for long.
internal sealed class StageRuns
{
    public const string Dash = "skill.dash-strike";
    public const string Leap = "skill.leap-slam";
    private const string Cleave = "skill.cleave";

    public static readonly int[] Delays = [0, 2, 4];

    // On the flat ground of the shipped map, more than 8 m of it on all sides.
    private static readonly Vector3 Home = new(44.5f, 1.5f, 44.5f);

    // Past the last mark of the longest of the casts (75) and a round trip.
    private const int CastFrames = 96;

    // A round trip, a snapshot and the blend of a correction. Own reading.
    private const int SettleFrames = 30;

    private static readonly Lazy<StageRuns> Predicted = new(() => Measure("R052", Delays[^1], runs => runs.PlayCasts));
    private static readonly Lazy<StageRuns> Pushed = new(() => Measure("R054", 0, runs => runs.PlayPushes));

    public List<Cast> Casts { get; } = [];

    public List<Jolt> Jolts { get; } = [];

    private string? Failure { get; set; }

    // The casts from the keys with each delay.
    public static StageRuns Delayed(string id) => Checked(id, Predicted.Value);

    // The pushes of a client without delay.
    public static StageRuns Moved(string id) => Checked(id, Pushed.Value);

    private static StageRuns Checked(string id, StageRuns runs)
    {
        Assert.True(runs.Failure == null, $"{id}: the scene could not be measured: {runs.Failure}");
        return runs;
    }

    private static StageRuns Measure(string id, int ticksEachWay, Func<StageRuns, Action<Stage>> play)
    {
        StageRuns runs = new();
        try
        {
            // A small picture: nothing here is read from it.
            Stage.Run(id, play(runs), width: 480, height: 320, ticksEachWay: ticksEachWay);
        }
        catch (Exception ex)
        {
            runs.Failure = ex.Message;
        }

        return runs;
    }

    private void PlayCasts(Stage stage)
    {
        DelayLine line = stage.Late.Get<DelayLine>(stage, "_line");
        stage.Bind(0, Dash);
        stage.Bind(1, Leap);
        foreach (int delay in Delays)
        {
            line.TicksEachWay = delay;
            Cast(stage, Dash, Keys.D1, delay);
            Cast(stage, Leap, Keys.D2, delay);
        }
    }

    private void PlayPushes(Stage stage)
    {
        stage.Bind(0, Dash);
        stage.Bind(1, Leap);
        stage.Bind(2, Cleave);
        Jolts.Add(Push(stage, "standing"));
        foreach ((string skill, Keys key) in new[] { (Cleave, Keys.D3), (Dash, Keys.D1), (Leap, Keys.D2) })
        {
            Cast(stage, skill, key, 0);
            Jolts.Add(Push(stage, skill));
        }
    }

    private static void Settle(Stage stage)
    {
        stage.Refresh();
        stage.Place(Home);
        Frames(stage, SettleFrames);
    }

    // A frame at a time, with a short pause: the server does not wait for the scene's commands as it does for a scripted
    // player's, and a command that comes too late would be a correction of its own. A sleep would last 15 ms.
    private static void Frames(Stage stage, int frames, List<Vector3>? own = null)
    {
        for (int i = 0; i < frames; i++)
        {
            stage.Step();
            own?.Add(stage.Player);
            long until = Stopwatch.GetTimestamp() + (Stopwatch.Frequency / 500);
            while (Stopwatch.GetTimestamp() < until)
            {
                Thread.Yield();
            }
        }
    }

    private void Cast(Stage stage, string skill, Keys key, int delay)
    {
        Settle(stage);
        stage.Keys = TestKeyboard.Down();

        // Aim 5 m along X: inside the reach of the leap (7 m), and the length of the dash.
        Vector2 pixel = stage.ToPixel(Home + new Vector3(5f, -0.5f, 0f));
        stage.Point(pixel.X, pixel.Y);
        Frames(stage, 2);

        Vector3 from = stage.Player;
        Vector3 serverFrom = stage.Body.Position;
        List<Vector3> own = [];
        stage.Keys = TestKeyboard.Down(key);
        Frames(stage, 1, own);
        stage.Keys = TestKeyboard.Down();
        Frames(stage, CastFrames, own);
        // Every cooldown of the three is longer than the frames watched.
        bool accepted = !(bool)stage.Late.Call(stage.Seat.Cooldowns, "IsReady", skill, stage.Arena.Tick)!;
        Casts.Add(new Cast(skill, delay, from, own, accepted, Measures.Flat(serverFrom, stage.Body.Position)));
    }

    // The scene's body is moved by hand at the speed of a dash, for as long as a dash travels, with no cast.
    private static Jolt Push(Stage stage, string after)
    {
        Settle(stage);
        Assert.True(ContentCatalog.Shipped.TryGetSkill(Dash, out SkillDefinition dash), "R054: the content has no Dash Strike");
        SkillTiming timing = SkillTiming.Of(Dash);
        int travel = timing.TickOf(SkillMarkKind.Arrive) - timing.TickOf(SkillMarkKind.Depart);
        Assert.True(travel > 0 && dash.Range > 0f, "R054: the content gives a dash no way and no time");

        Player player = stage.Late.Get<ClientWorldSession>(stage.Scene, "_runtime").Player;
        Vector3 start = stage.Body.Position;
        float ahead = 0f;
        for (int i = 0; i < travel; i++)
        {
            player.NudgeWorldPosition(new Vector3(dash.Range / travel, 0f, 0f));
            ahead = MathF.Max(ahead, Measures.Flat(stage.Player, stage.Body.Position));
            Frames(stage, 1);
        }

        Frames(stage, SettleFrames);
        return new Jolt(after, ahead, Measures.Flat(stage.Player, stage.Body.Position), Measures.Flat(start, stage.Body.Position));
    }
}

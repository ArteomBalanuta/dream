using Dream.Simulation.Content;
using Dream.Simulation.Players;
using Dream.Simulation.SkillContracts;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Dream.Tests.Support;

namespace Dream.Tests.Acceptance.NewSkills.Support.Seen;

// What one client showed around a figure that cried, walked on and was looked at again after the strengthening.
internal sealed record AuraSeen
{
    public string Problem { get; set; } = "";

    // Pixels around the figure that differ between half of the strengthening and after it, against the difference an idle
    // figure shows between two pictures.
    public int During { get; set; }
    public int Idle { get; set; }

    // Pixels that are still different, back where the cry was, once it is all over.
    public int Left { get; set; }
    public float Walked { get; set; }
}

// One scene: its own player cries from the key, then a second player cries in front of it.
internal static class SeenAura
{
    public const string Key = "skill.war-cry";

    // Wider than the figure, as an aura may reach beyond it.
    private const float Reach = 1.6f;
    private const int Pictures = 10;

    // An aura that can be seen covers at least this many pixels around the figure. Own reading: about the figure itself;
    // an idle figure without one differs by up to about 250 over such a span.
    private const int LeastAura = 300;

    private static readonly Lazy<(AuraSeen Own, AuraSeen Other)> Shared = new(Look);

    public static (AuraSeen Own, AuraSeen Other) Both(string id)
    {
        try
        {
            return Shared.Value;
        }
        catch (Exception ex)
        {
            Xunit.Assert.Fail($"{id}: the war cry could not be watched: {ex.Message}");
            return default;
        }
    }

    private static (AuraSeen, AuraSeen) Look()
    {
        AuraSeen own = new();
        AuraSeen other = new();
        if (SeenServer.Refusal(Key, SeenRun.Id) is { } reason)
        {
            own.Problem = other.Problem = $"the server refused War Cry: {reason}";
            return (own, other);
        }

        Stage.Run(SeenRun.Id, stage =>
        {
            Xunit.Assert.True(ContentCatalog.Shipped.TryGetSkill(Key, out SkillDefinition cry), $"the content has no {Key}");
            stage.ShowHour(12f);
            stage.Dev("clear 100");
            stage.Place(SeenRun.Onlooker);
            SeenFigure.Douse(stage);
            WatchOwn(stage, cry, own);
            WatchOther(stage, cry, other);
        }, SeenRun.Width, SeenRun.Height);
        return (own, other);
    }

    // From the start of a cast to a moment at which nothing of the strengthening is left.
    private static int After(SkillDefinition cry) => Math.Max(cry.Timing.TickOf(SkillMarkKind.Strike), 0) + cry.StrengthenTicks + 96;

    private static int Half(SkillDefinition cry) => Math.Max(cry.Timing.TickOf(SkillMarkKind.Strike), 0) + (cry.StrengthenTicks / 2);

    private static void WatchOwn(Stage stage, SkillDefinition cry, AuraSeen seen)
    {
        Vector3 from = stage.Player;
        stage.Bind(0, Key);
        stage.Step(30);
        Shot[] before = Sample(stage);
        stage.Press(2, Keys.D1);
        ulong start = stage.World.CurrentServerTick;
        stage.Step(12);
        if ((bool)stage.Late.Call(stage.Seat.Cooldowns, "IsReady", Key, stage.World.CurrentServerTick)!)
        {
            seen.Problem = "the server accepted no War Cry from the key";
            return;
        }

        stage.Step(Half(cry) - 12 - 48);
        stage.Keys = TestKeyboard.Down(Keys.W);
        stage.Step(48);
        stage.Keys = TestKeyboard.Down();
        stage.Step(16);
        Vector3 there = stage.Player;
        seen.Walked = (there - from).Length;
        Shot during = stage.WorldPicture();
        stage.Step((int)Math.Max(After(cry) - (long)(stage.World.CurrentServerTick - start), 1));
        Shot[] after = Sample(stage);
        Compare(stage, during, after, stage.Player, seen);
        stage.Place(from);
        stage.Step(30);
        seen.Left = Differs(stage, stage.WorldPicture(), before, from);
    }

    private static void WatchOther(Stage stage, SkillDefinition cry, AuraSeen seen)
    {
        stage.Place(SeenRun.Onlooker);
        Fighter caster = stage.Arena.Join("seen-aura", SeenRun.Caster);
        SeenFigure.Douse(caster, SeenRun.Id);
        stage.StepUntil("the second player's figure", () => SeenFigure.Instance(stage, caster.ActorId) is not null);
        stage.Step(30);
        Shot[] before = Sample(stage);
        Answer answer = caster.Cast(Key, Vector3.UnitZ);
        if (!answer.Accepted)
        {
            seen.Problem = $"the server refused War Cry: {(answer.Raw is null ? "no answer" : answer.Reason)}";
            caster.Leave();
            return;
        }

        stage.Step((int)Math.Max(Half(cry) - (long)(stage.World.CurrentServerTick - answer.Start) - 48, 1));
        caster.Move = new PlayerMoveIntent(1f, 0f);
        stage.Step(48);
        caster.Move = PlayerMoveIntent.None;
        stage.Step(16);
        Vector3 there = caster.Position;
        seen.Walked = (there - SeenRun.Caster).Length;
        Shot during = stage.WorldPicture();
        stage.Step((int)Math.Max(After(cry) - (long)(stage.World.CurrentServerTick - answer.Start), 1));
        Shot[] after = Sample(stage);
        Compare(stage, during, after, there, seen);
        caster.Place(SeenRun.Caster);
        stage.Step(60);
        seen.Left = Differs(stage, stage.WorldPicture(), before, SeenRun.Caster);
        caster.Leave();
    }

    // Pictures spread over the idle loop.
    private static Shot[] Sample(Stage stage)
    {
        Shot[] shots = new Shot[Pictures];
        for (int i = 0; i < Pictures; i++)
        {
            stage.Step(23);
            shots[i] = stage.WorldPicture();
        }

        return shots;
    }

    private static void Compare(Stage stage, Shot during, Shot[] after, Vector3 body, AuraSeen seen)
    {
        Box around = SeenFigure.Around(stage, body, Reach);
        HashSet<(int X, int Y)> unsteady = SeenMeasures.Unsteady(after[..^1]);
        seen.During = SeenMeasures.Beyond(during, after[0], unsteady, around.Holds);
        seen.Idle = SeenMeasures.Beyond(after[^1], after[0], unsteady, around.Holds);
    }

    // How many pixels around the figure differ from these pictures of it, beyond what moves by itself.
    public static int Differs(Stage stage, Shot shot, Shot[] others, Vector3 body) =>
        SeenMeasures.Beyond(shot, others[0], SeenMeasures.Unsteady(others), SeenFigure.Around(stage, body, Reach).Holds);

    public static bool Shows(int changed, int idle) => changed > (2 * idle) + LeastAura;

    // Fails for what was not as it has to be: an aura half way through, at the place walked to, and nothing afterwards.
    public static void Assert(string id, string who, AuraSeen seen)
    {
        Xunit.Assert.True(seen.Problem.Length == 0, $"{id}: no aura to look for on {who}: {seen.Problem}");
        Xunit.Assert.True(seen.Walked > 0.5f, $"{id}: {who} walked only {seen.Walked:0.00} m, so nothing shows that an aura follows");
        Xunit.Assert.True(Shows(seen.During, seen.Idle),
            $"{id}: no aura on {who} half way through the strengthening: {seen.During} pixels around the figure differ from after it, idle noise {seen.Idle}");
        Xunit.Assert.True(!Shows(seen.Left, seen.Idle),
            $"{id}: something stays on {who} after the strengthening: {seen.Left} pixels differ from before the cry, idle noise {seen.Idle}");
    }
}

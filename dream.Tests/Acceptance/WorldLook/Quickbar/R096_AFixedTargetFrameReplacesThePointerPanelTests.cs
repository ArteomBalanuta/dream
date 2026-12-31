using Dream.Client.World;
using Dream.Rendering.Ui;
using Dream.Simulation.Enemies;
using OpenTK.Mathematics;
using Xunit;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Tests.Acceptance.WorldLook.Quickbar;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R096_AFixedTargetFrameReplacesThePointerPanelTests
{
    // Around the frame's name, in pixels of a 960x640 window: room for a health bar or number with it (own reading).
    private const float Beside = 100f;
    private const float Below = 50f;

    [WorldLookFact("R096")]
    public void The_Target_Frame_Keeps_Its_Place_And_Shows_Name_And_Health()
    {
        RefusesWhatIsNoFrame();

        Stage.Run("R096", stage =>
        {
            stage.Dev("clear 100");
            HashSet<EnemyActor> before = [.. stage.World.Enemies.ActiveActors];
            stage.Dev("spawn wolf 1 3");
            EnemyActor wolf = Assert.Single(stage.World.Enemies.ActiveActors, actor => !before.Contains(actor));
            string name = HudReader.Squeeze(wolf.DisplayName);

            // Words that named a wolf before there was one to target, such as a quest's, are no frame.
            stage.Step();
            List<UiRect> already = [.. stage.ReadHud().Lines()
                .Where(line => line.Text.Contains(name, StringComparison.OrdinalIgnoreCase))
                .Select(line => line.Rect)];
            int full = wolf.Combatant.Health.MaxHealth;
            int health = full;
            Vector3 spot = wolf.Position;

            // Held still before every tick, so that only the test moves it.
            stage.BeforeTick = () =>
            {
                wolf.SetPosition(spot);
                wolf.Combatant.Health.SetAuthoritativeState(health, full);
            };
            stage.Step(60);
            EnemyRegistry seen = stage.Late.Get<ClientWorldSession>(stage.Scene, "_runtime").Enemies;
            Assert.True(seen.TryGetEnemyByActorId(wolf.Combatant.Actor.Id, out EnemyActor? shown) && shown != null,
                "R096: the client has no spawned wolf to point at");

            (FrameLook Look, Vector2 Pointer) Hover(float aside)
            {
                Vector2 pointer = stage.ToPixel(shown!.Position + new Vector3(0f, WolfDefinition.CombatAnchorHeight, 0f))
                    + new Vector2(aside, 0f);
                stage.Point(pointer.X, pointer.Y);
                stage.Step(60);
                List<UiRect> named = [.. stage.ReadHud().Lines()
                    .Where(line => line.Text.Contains(name, StringComparison.OrdinalIgnoreCase))
                    .Select(line => line.Rect)
                    .Where(rect => !already.Contains(rect))];
                return (new FrameLook(named, pointer), pointer);
            }

            FrameLook first = Hover(-6f).Look;
            FrameLook moved = Hover(8f).Look;
            spot += new Vector3(1.5f, 0f, 0f);
            stage.Step(60);
            FrameLook elsewhere = Hover(0f).Look;

            (UiRect? frame, string? fault) = FrameMeasures.Find(first, moved, elsewhere);
            Assert.True(frame != null, $"R096: {fault}.");

            UiRect by = frame!.Value;
            bool Beneath(UiRect rect) =>
                Math.Abs(rect.X + (rect.W * 0.5f) - (by.X + (by.W * 0.5f))) <= (by.W * 0.5f) + Beside
                && Math.Abs(rect.Y + (rect.H * 0.5f) - (by.Y + (by.H * 0.5f))) <= Below;
            string Around() => string.Join(";", stage.ReadHud().Quads.Where(quad => Beneath(quad.Rect)).Select(quad => quad.ToString()));

            // Reading the words above drew probe letters into the HUD's batch.
            List<string> unhurt = [];
            for (int i = 0; i < 20; i++)
            {
                stage.Step();
                unhurt.Add(Around());
            }

            health = Math.Max(1, full / 4);
            stage.StepUntil("the hurt wolf on the client", () => shown!.Combatant.Health.CurrentHealth == health);
            stage.Step(60);
            string hurt = Around();
            bool number = stage.ReadHud().Lines()
                .Any(line => Beneath(line.Rect) && line.Text.Contains($"{health}", StringComparison.Ordinal));

            Assert.True(FrameMeasures.ShowsHealth(number, unhurt, hurt),
                $"R096: looked for the target's health by its name, as the number {health} or a change of a still drawing; " +
                $"measured no number and {unhurt.Distinct().Count()} looks unhurt, changed by hurting: {hurt != unhurt[^1]}.");
        });
    }

    private static void RefusesWhatIsNoFrame()
    {
        // Health is a number or a bar by the name; a drawing that stays the same shows none.
        Assert.True(FrameMeasures.ShowsHealth(false, ["bar full"], "bar quarter"));
        Assert.False(FrameMeasures.ShowsHealth(false, ["name"], "name"));

        static FrameLook Look(float x, float y, float pointer) => new([new UiRect(x, y, 40f, 10f)], new Vector2(pointer, 300f));

        // A made-up frame at the top of the screen is taken.
        Assert.Null(FrameMeasures.Find(Look(460, 12, 500), Look(460, 12, 514), Look(460, 12, 620)).Fault);
        // A panel at the pointer, and a plate over the enemy, are not.
        Assert.NotNull(FrameMeasures.Find(Look(510, 310, 500), Look(524, 310, 514), Look(630, 310, 620)).Fault);
        Assert.NotNull(FrameMeasures.Find(Look(480, 200, 500), Look(480, 200, 514), Look(600, 200, 620)).Fault);
    }
}

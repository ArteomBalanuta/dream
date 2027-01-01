using System.Globalization;
using Dream.Client.Input;
using Dream.Client.World;
using Dream.Rendering.Effects;
using Dream.Rendering.LookContracts;
using Dream.Simulation.Combat;
using Dream.Simulation.Enemies;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Kick;

// What can move the picture. All of them are published on the client's event hub, as the game itself does.
internal enum Cause
{
    HeavyHit,   // a critical hit on an enemy
    Cleave,     // the cast, and its hit a tenth of a second later
    Hurt,       // a hit on the player
    AllAtOnce   // scenario 2: four critical hits and a hurt in one frame
}

internal enum Act
{
    Watch,      // the pointer goes round the edges of an enemy
    Walk,       // W is held
    Click       // a right click on the ground while the picture moves
}

// What the player's inputs and the HUD gave in one frame.
internal sealed record Seen(
    Vector3 AimPoint,
    Vector3 Facing,
    string Hover,
    Vector3 Player,
    string Goal,
    HudReader.Quad[] Hud,
    Vector2 HudShift);

internal sealed record Disturbance(Moved[] Frames, Seen[] Seen);

// One stage for all ids of this folder: the same causes with the shake setting at 1 and at 0, taken once.
internal sealed class KickRecording
{
    private const int Width = 960;
    private const int Settle = 75;

    // The click's place, straight up the screen from the player, so that the walk there is a straight line.
    private const float ClickX = 480f;
    private const float ClickY = 180f;
    private const int FramesPerProbe = 2;
    private const int HoverForgets = 8;

    private static readonly Lazy<KickRecording> Shared = new(Take);

    private readonly Dictionary<(Cause, float), Moved[]> _causes = [];
    private readonly Dictionary<(Act, float), Disturbance> _acts = [];
    private string? _error;

    public static KickRecording For(string id)
    {
        KickRecording recording = Shared.Value;
        Assert.True(recording._error == null, $"{id}: the scene could not be staged: {recording._error}");
        return recording;
    }

    public Moved[] After(Cause cause, float shake) => _causes[(cause, shake)];

    public Disturbance While(Act act, float shake) => _acts[(act, shake)];

    private static KickRecording Take()
    {
        KickRecording recording = new();
        try
        {
            Stage.Run("kick", recording.Record, width: Width, height: KickRules.Height);
        }
        catch (Exception ex)
        {
            recording._error = ex.Message;
        }

        return recording;
    }

    private void Record(Stage stage) => new Session(stage, this).Run();

    private sealed class Session(Stage stage, KickRecording into)
    {
        private readonly ClientWorldSession _runtime = stage.Late.Get<ClientWorldSession>(stage.Scene, "_runtime");
        private Vector3 _start;
        private Vector3 _enemyHeld;
        private Vector2[] _probes = [];
        private Vector2 _parked;

        public void Run()
        {
            stage.ShowHour(12f);
            stage.Dev("clear");
            stage.Dev("spawn wolf 1 4");
            EnemyActor enemy = Assert.Single(stage.World.Enemies.ActiveActors);
            _enemyHeld = enemy.Position;
            Vector3 toPlayer = stage.Player - _enemyHeld;

            // Held out of its reach, so that it never bites: the only hits are the ones the test publishes.
            stage.BeforeTick = () =>
            {
                foreach (EnemyActor actor in stage.World.Enemies.ActiveActors)
                {
                    actor.SetPosition(_enemyHeld);
                    actor.SetFacing(toPlayer);
                }
            };
            stage.StepUntil("the enemy reaches the client", () => _runtime.Enemies.ActiveActors.Count == 1);
            // The middle of a cell: from near a cell's edge the same click can be planned as two different ways.
            _start = new Vector3(MathF.Floor(stage.Player.X) + 0.5f, stage.Player.Y, MathF.Floor(stage.Player.Z) + 0.5f);
            _parked = new Vector2(330f, 250f);
            Rest(1f);
            _probes = EdgeProbes();

            foreach (float shake in new[] { 1f, 0f })
            {
                foreach (Cause cause in Enum.GetValues<Cause>())
                {
                    Rest(shake);
                    into._causes[(cause, shake)] = Frames(cause, null).Frames;
                }
            }

            foreach (Act act in Enum.GetValues<Act>())
            {
                // The click falls where the movement was largest, or early in it when nothing moved.
                int click = 3;
                if (act == Act.Click)
                {
                    Moved[] seen = into._acts[(Act.Watch, 1f)].Frames;
                    int peak = Array.IndexOf(seen, seen.MaxBy(f => f.Picture.Length));
                    click = seen[peak].Picture.Length > 0.25f ? Math.Min(peak + 1, KickRules.Frames - 1) : click;
                }

                foreach (float shake in new[] { 1f, 0f })
                {
                    Rest(shake);
                    into._acts[(act, shake)] = Frames(Cause.AllAtOnce, act, click);
                }
            }
        }

        // The player back at the start, everything from before gone, and the setting in force.
        private void Rest(float shake)
        {
            LookSettings.Publish(LookSettings.Create(shake, 1f, 0f, LookPass.None, false));
            stage.Keys = TestKeyboard.Down();
            stage.Point(_parked.X, _parked.Y);
            // A click's walk that is still under way would carry the player off the start.
            stage.Late.Call(stage.Late.Get<ClickMoveController>(stage.Scene, "_clickMove"), "Cancel");
            stage.Dev(string.Create(CultureInfo.InvariantCulture, $"tp {_start.X:0.00} {_start.Z:0.00}"));
            stage.Step(Settle);
        }

        private Disturbance Frames(Cause cause, Act? act, int click = 0)
        {
            Moved[] frames = new Moved[KickRules.Frames];
            List<Seen> seen = [];
            float[] hudAtRest = [];
            (int, int)[] hudTiles = [];
            if (act != null)
            {
                hudTiles = HudTiles(stage.ReadHud());
                stage.Step();
                hudAtRest = PictureShift.Luma(stage.Picture(), hudTiles);
            }

            ScreenKick kick = stage.Late.Get<ScreenKick>(stage.Scene, "_screenKick");
            for (int i = 0; i < frames.Length; i++)
            {
                if (act == Act.Walk)
                {
                    stage.Keys = TestKeyboard.Down(Keys.W);
                }
                else if (act == Act.Watch)
                {
                    Vector2 probe = _probes[i / FramesPerProbe % _probes.Length];
                    stage.Point(probe.X, probe.Y);
                }
                else if (act == Act.Click)
                {
                    stage.Point(ClickX, ClickY, i == click ? [MouseButton.Right] : []);
                }

                if (i == 0)
                {
                    Publish(cause);
                }
                else if (i == 6 && cause == Cause.Cleave)
                {
                    Hit(EnemyHandle(), 12, FloatingCombatTextKind.Regular);
                }

                stage.Step();

                Shot picture = stage.Picture();
                (int, int)[] middle = PictureShift.MiddleTiles(picture.Width, picture.Height);
                Vector2? shift = PictureShift.Between(
                    PictureShift.Luma(stage.WorldPicture(), middle), PictureShift.Luma(picture, middle), picture.Width,
                    picture.Height, middle);
                Assert.True(shift != null, "the picture is flat: there is nothing that could be seen to move");
                frames[i] = new Moved(shift!.Value, kick.Shift);
                if (act != null)
                {
                    seen.Add(Look(hudAtRest, picture, hudTiles));
                }
            }

            return new Disturbance(frames, [.. seen]);
        }

        private Seen Look(float[] hudAtRest, Shot picture, (int, int)[] hudTiles)
        {
            CursorAimController aim = stage.Late.Get<CursorAimController>(stage.Scene, "_cursorAim");
            ClickMoveController clicks = stage.Late.Get<ClickMoveController>(stage.Scene, "_clickMove");
            object hover = stage.Late.Get(stage.Scene, "_hover")!;
            Vector2? hud = PictureShift.Between(
                hudAtRest, PictureShift.Luma(picture, hudTiles), picture.Width, picture.Height, hudTiles);
            Assert.True(hud != null, "the HUD's bar is flat: there is nothing that could be seen to move");
            return new Seen(
                aim.AimPoint,
                _runtime.Player.Camera.Front,
                stage.Late.Get(hover, "Current")!.ToString()!,
                stage.Player,
                $"{clicks.Goal} {clicks.GoalCell}",
                [.. stage.ReadHud().Quads],
                hud!.Value);
        }

        // Tiles over the bar at the foot of the screen.
        private static (int, int)[] HudTiles(HudReader hud)
        {
            HudReader.Quad[] low = [.. hud.Quads.Where(q => q.Rect.Y > KickRules.Height * 0.85f)];
            Assert.True(low.Length > 0, "no HUD was found at the foot of the screen");
            return PictureShift.TilesOver(
                (int)low.Min(q => q.Rect.X),
                (int)low.Min(q => q.Rect.Y),
                (int)low.Max(q => q.Rect.Right),
                (int)low.Max(q => q.Rect.Bottom),
                Width,
                KickRules.Height);
        }

        private void Publish(Cause cause)
        {
            switch (cause)
            {
                case Cause.HeavyHit:
                    Hit(EnemyHandle(), 40, FloatingCombatTextKind.Critical);
                    break;
                case Cause.Cleave:
                    Vector3 toEnemy = _enemyHeld - stage.Player;
                    toEnemy.Y = 0f;
                    // Through Late: a later slice owns the file of the event. 3.5 m is Cleave's range in skills.json.
                    stage.Events.Publish((SkillCastEvent)stage.Late.Make(
                        typeof(SkillCastEvent), SkillFxKind.Arc, stage.Player, toEnemy.Normalized(), 3.5f, LocalActorId));
                    break;
                case Cause.Hurt:
                    Hit(PlayerHandle(), 10, FloatingCombatTextKind.Incoming);
                    break;
                default:
                    for (int i = 0; i < 4; i++)
                    {
                        Hit(EnemyHandle(), 40, FloatingCombatTextKind.Critical);
                    }

                    Hit(PlayerHandle(), 10, FloatingCombatTextKind.Incoming);
                    break;
            }
        }

        private void Hit(CombatActorHandle actor, int amount, FloatingCombatTextKind kind) =>
            stage.Events.Publish(new DamageAppliedEvent(actor, amount, kind));

        private int LocalActorId => stage.Late.Get<int>(stage.Scene, "LocalActorId");

        private CombatActorHandle PlayerHandle() => _runtime.Player.Combatant.Actor;

        private CombatActorHandle EnemyHandle()
        {
            EnemyActor enemy = _runtime.Enemies.ActiveActors[0];
            Assert.True(_runtime.TryResolveCombatActor(enemy.Combatant.Actor.Id, out CombatActorHandle handle), "the client has no actor for the enemy");
            return handle;
        }

        // Two pointer places at each of the four edges of what picks the enemy: a pixel inside and three outside, so that
        // a pick that followed the shifted picture (up to 3.8 px at this height) would answer differently.
        private Vector2[] EdgeProbes()
        {
            Vector2 middle = stage.ToPixel(_runtime.Enemies.ActiveActors[0].Position + new Vector3(0f, 0.3f, 0f));
            List<Vector2> probes = [];
            foreach (Vector2 way in new[] { -Vector2.UnitY, Vector2.UnitY, -Vector2.UnitX, Vector2.UnitX })
            {
                Assert.True(OnEnemy(middle), $"the pointer on the enemy at {middle} picks nothing");
                int inside = 0;
                int outside = 160;
                Assert.False(OnEnemy(middle + (way * outside)), "no edge of the enemy was found");
                while (outside - inside > 1)
                {
                    int half = (inside + outside) / 2;
                    (inside, outside) = OnEnemy(middle + (way * half)) ? (half, outside) : (inside, half);
                }

                probes.Add(middle + (way * Math.Max(inside - 1, 0)));
                probes.Add(middle + (way * (inside + 3)));
            }

            stage.Point(_parked.X, _parked.Y);

            // Each place is come to from off the enemy: the hover keeps a pick it already has a quarter beyond its size.
            return [.. probes.SelectMany(probe => new[] { _parked, probe })];
        }

        // The pointer comes from off the enemy here too, so the edge is that of a fresh pick.
        private bool OnEnemy(Vector2 pixel)
        {
            stage.Point(_parked.X, _parked.Y);
            stage.Step(HoverForgets);
            stage.Point(pixel.X, pixel.Y);
            stage.Step(3);
            object hover = stage.Late.Get(stage.Scene, "_hover")!;
            return stage.Late.Get(hover, "Current")!.ToString()!.Contains("Enemy", StringComparison.Ordinal);
        }
    }
}

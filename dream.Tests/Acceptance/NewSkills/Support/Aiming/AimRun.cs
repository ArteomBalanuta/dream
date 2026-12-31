using Dream.Client.CameraControl;
using Dream.Rendering.SkillContracts;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Aiming;

// One key held over one place and let go, as the scene saw and the server answered it.
internal sealed class Aimed
{
    public string Skill = "";
    public Vector3 Start;                 // the ground under the caster
    public Vector3 Pointed;               // where the cursor was
    public bool Held;                     // something behind the scene holds an AimPreview
    public AimPreview Preview;            // while the key was held
    public bool SentWhileHeld;            // the cooldown or the mana moved before the key was let go
    public bool Accepted;                 // by the server, after it
    public Vector3 Landed;                // the ground under the caster when all was over
    public Mark AtPlace, BesidePlace;     // the mark where it belongs (see Aim), and in the same patch well beside it
    public List<Vector3> Struck = [];     // of the enemies set up for it, where those stood that lost health
}

// A cast of Falling Star by another player, seen by the scene.
internal sealed class Onlooked
{
    public Vector3 Target;
    public float Radius;
    public ulong ImpactTick;
    public readonly List<(int Tick, Mark At, Mark Beside)> Frames = [];
    public readonly List<(Vector3 Offset, ulong Tick)> Hits = [];    // of the second cast, with enemies around
}

// Everything the six aiming requirements look at, recorded in one scene, as a scene takes seconds to build. Each part is
// recorded on its own: what fails in one is told by the tests that read it and by no other.
internal sealed class AimRun
{
    public const string Star = "skill.falling-star";
    public const string Leap = "skill.leap-slam";

    private const int HoldFrames = 30;
    private const float Beside = 8f;

    // How far beyond the range of the star the cursor is put: well over the 0.25 m that D-08 allows for rounding.
    public const float BeyondRange = 2f;

    // Flat ground at height 1 for 20 m to all four sides.
    private static readonly Vector3 Start = new(36.5f, 1f, 36.5f);
    private static readonly Vector3 Body = new(0f, 0.5f, 0f);

    private static readonly Lazy<AimRun> Shared = new(Record);

    private readonly Dictionary<string, (object? Value, string? Failure)> _parts = [];
    private string? _failure;

    public static T Part<T>(string id, string name)
    {
        AimRun run = Shared.Value;
        Assert.True(run._failure == null, $"{id}: the aiming scene could not be run: {run._failure}");
        (object? value, string? failure) = run._parts[name];
        Assert.True(failure == null, $"{id}: {name} could not be tried: {failure}");
        return (T)value!;
    }

    private static AimRun Record()
    {
        AimRun run = new();
        try
        {
            Stage.Run("Aiming", run.Play, width: 1280, height: 720);
        }
        catch (Exception ex)
        {
            run._failure = ex.Message;
        }

        return run;
    }

    private void Play(Stage stage)
    {
        stage.Seat.ProtectedThroughTick = ulong.MaxValue;
        // At noon no torch flickers on the ground.
        stage.ShowHour(12f);
        stage.Place(Start + Body);
        // Only the far place needs it: without it that case alone says that its place is not in the picture.
        Try("zooming out", () =>
        {
            ZoomOut(stage);
            return true;
        });

        // Before any block stands, and before the scene's player has aimed at anything.
        Try("the star of another player", () => Onlook(stage));

        Try("binding the keys", () =>
        {
            stage.Bind(0, Star);
            stage.Bind(1, Leap);
            return true;
        });

        float starRange = Row(Star).Range;
        Try("a star on a free place", () => Aim(stage, Star, Start + new Vector3(-6f, 0f, 0f), struck: true));
        Try("a star beyond the range", () => Aim(stage, Star, Start + new Vector3(-(starRange + BeyondRange), 0f, 0f), struck: true,
            place: Start + new Vector3(-starRange, 0f, 0f)));
        Try("a star under a roof", () =>
        {
            // 5 m above the ground: within the 6 m that D-18 asks to be free.
            stage.Block(new Vector3(36f, 6f, 29f));
            return Aim(stage, Star, Start + new Vector3(0f, 0f, -7f));
        });
        Try("a star behind a wall", () =>
        {
            stage.Block(Wall(x: 38, z: null));
            return Aim(stage, Star, Start + new Vector3(7f, 0f, 0f));
        });

        Try("a leap to a free place", () => Aim(stage, Leap, Start + new Vector3(0f, 0f, 5f)));
        Try("a leap with a wall in the way", () =>
        {
            stage.Block(Wall(x: null, z: 33));
            return Aim(stage, Leap, Start + new Vector3(0f, 0f, -6.5f));
        });
        Try("a leap onto a pillar", () =>
        {
            // 2 m high: more than LandingCheck.MaxRise, so nobody can leap onto it.
            stage.Block(new Vector3(31f, 1f, 36f), new Vector3(31f, 2f, 36f));
            return Aim(stage, Leap, new Vector3(31.5f, 3f, 36.5f));
        });
    }

    // Three cells wide and two high, across the way from the start.
    private static Vector3[] Wall(int? x, int? z) =>
        [.. from across in Enumerable.Range(35, 3)
            from up in Enumerable.Range(1, 2)
            select x is int column ? new Vector3(column, up, across) : new Vector3(across, up, z!.Value)];

    private void Try<T>(string name, Func<T> part)
    {
        try
        {
            _parts[name] = (part(), null);
        }
        catch (Exception ex)
        {
            _parts[name] = (null, ex.Message);
        }
    }

    private static SkillDefinition Row(string skill)
    {
        Assert.True(ContentCatalog.Shipped.TryGetSkill(skill, out SkillDefinition row), $"the content has no {skill}");
        return row;
    }

    // As far out as the mouse wheel goes, so that the whole range of the star is in the picture. The wheel itself does
    // nothing in a window that never had the focus.
    private static void ZoomOut(Stage stage)
    {
        object rig = stage.Late.Get(stage.Scene, "_cameraRig")!;
        stage.Late.Set(rig, "_goalDistance", TacticalCameraLimits.MaxDistance);
        stage.Late.Set(rig, "_currentDistance", TacticalCameraLimits.MaxDistance);
        stage.Step(10);
    }

    // place: where the mark belongs when not under the cursor. For a leap it is where the caster came down.
    private static Aimed Aim(Stage stage, string skill, Vector3 pointed, bool struck = false, Vector3? place = null)
    {
        Keys key = skill == Star ? Keys.D1 : Keys.D2;
        float radius = Row(skill).Radius;
        stage.Keys = TestKeyboard.Down();
        stage.Refresh();
        stage.Place(Start + Body);
        stage.Step(30);

        Vector2 cursor = stage.ToPixel(pointed);
        Assert.True(cursor.X >= 0 && cursor.Y >= 0 && cursor.X < stage.Render.ViewportSize.X && cursor.Y < stage.Render.ViewportSize.Y,
            $"the place {pointed} is not in the picture: it would be at {cursor}");
        stage.Point(cursor.X, cursor.Y);
        stage.Step(20);

        List<Shot> without = Pictures(stage);
        int mana = stage.Body.Combatant.CurrentMana;
        stage.Keys = TestKeyboard.Down(key);
        stage.Step(HoldFrames);

        Aimed aimed = new() { Skill = skill, Start = Start, Pointed = pointed };
        (aimed.Held, aimed.Preview) = PreviewReader.Read(stage.Scene);
        aimed.SentWhileHeld = !Ready(stage, skill) || stage.Body.Combatant.CurrentMana < mana;
        Shot with = stage.WorldPicture();
        Func<Vector3, Vector2> toPixel = Projection(stage, with);

        // Enemies come only now, so that they do not move in the pictures: one 2 m from the place, inside the radius of
        // the star, and one 6 m from it, outside.
        List<(EnemyActor Enemy, Vector3 At)> enemies = [];
        if (struck)
        {
            Vector3 around = place ?? pointed;
            enemies.Add(Enemy(stage, around + new Vector3(0f, 0f, 2f)));
            enemies.Add(Enemy(stage, around + new Vector3(0f, 0f, -6f)));
        }

        stage.Keys = TestKeyboard.Down();
        for (int frame = 0; frame < 60 && Ready(stage, skill); frame++)
        {
            stage.Step();
            Thread.Sleep(1);
        }

        aimed.Accepted = !Ready(stage, skill);
        stage.Step(SkillTiming.Of(skill).EndTick + 10);
        aimed.Landed = stage.Body.Position - Body;
        aimed.Struck = [.. enemies.Where(e => stage.Arena.HitsOn(e.Enemy).Any()).Select(e => e.At)];
        if (struck)
        {
            stage.Dev("clear");
        }

        Vector3 belongs = place ?? (skill == Leap && aimed.Accepted ? aimed.Landed : pointed);
        (aimed.AtPlace, aimed.BesidePlace) = Marks(without, with, toPixel, belongs, radius);
        return aimed;
    }

    private static Onlooked Onlook(Stage stage)
    {
        SkillDefinition row = Row(Star);
        Onlooked seen = new() { Target = Start + new Vector3(0f, 0f, -5f), Radius = row.Radius };
        Fighter caster = stage.Arena.Join("caster", Start + new Vector3(5f, 0.5f, 0f));
        stage.Step(60);
        try
        {
            Watch(stage, caster, row, seen);
        }
        finally
        {
            stage.Dev("clear");
            caster.Leave();
            stage.Step(30);
        }

        return seen;
    }

    private static void Watch(Stage stage, Fighter caster, SkillDefinition row, Onlooked seen)
    {
        List<Shot> without = Pictures(stage);
        ulong start = caster.MustCast(Star, target: seen.Target);
        int impact = row.Timing.TickOf(SkillMarkKind.Impact);

        // Ticks of the cast at which the scene is looked at: just after it, around the release and just before the impact.
        foreach (int tick in new[] { 12, row.Timing.TickOf(SkillMarkKind.Release) - 4, impact - 12, impact - 4 })
        {
            while (stage.Arena.Tick < start + (ulong)tick)
            {
                stage.Step();
            }

            Shot with = stage.WorldPicture();
            Func<Vector3, Vector2> toPixel = Projection(stage, with);
            (Mark at, Mark beside) = Marks(without, with, toPixel, seen.Target, seen.Radius);
            seen.Frames.Add((tick, at, beside));
        }

        stage.Step(200);

        // The same again with enemies at the place, inside the radius, and outside it on four sides.
        caster.Refresh();
        Vector3[] offsets =
        [
            Vector3.Zero, new(row.Radius * 0.7f, 0f, 0f),
            new(row.Radius + 1.5f, 0f, 0f), new(-(row.Radius + 1.5f), 0f, 0f), new(0f, 0f, row.Radius + 1.5f), new(0f, 0f, -(row.Radius + 1.5f))
        ];
        List<(EnemyActor Enemy, Vector3 Offset)> enemies = [.. offsets.Select(o => (Enemy(stage, seen.Target + o).Enemy, o))];
        ulong second = caster.MustCast(Star, target: seen.Target);
        seen.ImpactTick = second + (ulong)impact;
        stage.Step(row.Timing.EndTick + 10);
        foreach ((EnemyActor enemy, Vector3 offset) in enemies)
        {
            seen.Hits.AddRange(stage.Arena.HitsOn(enemy).Select(hit => (offset, hit.Tick)));
        }
    }

    private static bool Ready(Stage stage, string skill) =>
        (bool)stage.Late.Call(stage.Seat.Cooldowns, "IsReady", skill, stage.Arena.Tick)!;

    // Three pictures without a mark, some frames apart, to tell what moves by itself.
    private static List<Shot> Pictures(Stage stage)
    {
        List<Shot> pictures = [];
        for (int i = 0; i < 3; i++)
        {
            pictures.Add(stage.WorldPicture());
            stage.Step(7);
        }

        return pictures;
    }

    // Kept for later, as the camera follows a leap away.
    private static Func<Vector3, Vector2> Projection(Stage stage, Shot picture)
    {
        Matrix4 matrix = stage.Render.LastWorldCamera!.GetViewMatrix() * stage.Render.ProjectionMatrix;
        return point =>
        {
            Vector4 clip = new Vector4(point, 1f) * matrix;
            return new Vector2(((clip.X / clip.W * 0.5f) + 0.5f) * picture.Width, (0.5f - (clip.Y / clip.W * 0.5f)) * picture.Height);
        };
    }

    // The mark within the radius of the strike around a place, and in the same patch well beside it: to the side away
    // from the line from the start to the place.
    private static (Mark At, Mark Beside) Marks(List<Shot> without, Shot with, Func<Vector3, Vector2> toPixel, Vector3 place, float radius)
    {
        Vector3 way = place - Start;
        Vector3 side = Math.Abs(way.X) >= Math.Abs(way.Z) ? new Vector3(0f, 0f, Beside) : new Vector3(Beside, 0f, 0f);
        return (
            MarkMeasure.Read(without, with, MarkMeasure.Disc(place, radius + 0.25f).Select(toPixel)),
            MarkMeasure.Read(without, with, MarkMeasure.Disc(place + side, radius + 0.25f).Select(toPixel)));
    }

    // A wolf that stands still there. It is spawned by the chat's command, as the arena's own way needs a second player.
    private static (EnemyActor Enemy, Vector3 At) Enemy(Stage stage, Vector3 ground)
    {
        HashSet<int> before = [.. stage.World.Enemies.ActiveActors.Select(e => e.Combatant.Actor.Id)];
        stage.Dev("spawn wolf 1 3");
        EnemyActor enemy = stage.World.Enemies.ActiveActors.Single(e => !before.Contains(e.Combatant.Actor.Id));
        enemy.Combatant.Health.SetAuthoritativeState(100_000, 100_000);
        stage.Arena.Hold(enemy, ground);
        return (enemy, ground);
    }
}

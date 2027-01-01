using Dream.Client.Audio;
using Dream.Rendering.Effects;
using Dream.Simulation.Combat;
using Dream.Simulation.Enemies;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Skills;

// What the scene showed and played in one stretch of frames.
internal sealed record Take(List<FxInstance[]> Frames, List<Vector3[]> Lights, HashSet<SoundId> Sounds);

// One stage for all eight tests: a quiet stretch without a cast, each skill cast at nothing, and Cleave and Bolt cast
// again with a wolf held in front of the player. Every cast goes through its quickbar key and the server.
internal sealed class SkillRecording
{
    // Frames of one take: 1.5 s at the stage's 60 frames a second, longer than any effect of a cast at the base.
    private const int TakeFrames = 90;

    // Frames between two casts, for particles to die and for the cooldowns that matter: with the take before them, more
    // than the 96 ticks of Cleave and the 64 of Bolt (skills.json). Mend is cast once.
    private const int RestFrames = 100;

    // Where the wolf is held, in metres along the aim: within Cleave's range of 3.5 m.
    private const float TargetDistance = 2.5f;

    private static readonly Lazy<SkillRecording> Shared = new(Record);

    private string? _failure;

    public Take Quiet { get; private set; } = null!;

    public Take CleaveMiss { get; private set; } = null!;

    public Take CleaveHit { get; private set; } = null!;

    public Take BoltMiss { get; private set; } = null!;

    public Take BoltHit { get; private set; } = null!;

    public Take Mend { get; private set; } = null!;

    public Vector3 Caster { get; private set; }

    public Vector3 Aim { get; private set; }

    public Vector3 Target => Caster + (Aim * TargetDistance);

    public static SkillRecording Read(string id)
    {
        SkillRecording recording = Shared.Value;
        Assert.True(recording._failure == null, $"{id}: the casts could not be recorded: {recording._failure}");
        return recording;
    }

    private static SkillRecording Record()
    {
        SkillRecording recording = new();
        try
        {
            Stage.Run("skills", recording.Play);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            recording._failure = ex.Message;
        }

        return recording;
    }

    private void Play(Stage stage)
    {
        SkillCastEvent? cast = null;
        int wounds = 0;
        using IDisposable casts = stage.Events.Subscribe<SkillCastEvent>(e => cast = e);
        using IDisposable damage = stage.Events.Subscribe<DamageAppliedEvent>(e =>
        {
            if (e.Actor.Kind == CreatureKind.Enemy)
            {
                wounds++;
            }
        });

        stage.Step(RestFrames);
        Quiet = QuietTake(stage);
        Caster = stage.Player;

        CleaveMiss = Cast(stage, Keys.D1, () => cast = null, () => cast != null, () => true);
        Vector3 aim = cast!.Value.Direction;
        Assert.True(aim.LengthSquared > 0.5f, $"the Cleave was cast without a direction: {aim}");
        Aim = aim.Normalized();

        stage.Step(RestFrames);
        BoltMiss = Cast(stage, Keys.D2, () => cast = null, () => cast != null, () => true);

        stage.Step(RestFrames);
        stage.Dev("hp 20");
        Mend = Cast(stage, Keys.D3, () => cast = null, () => cast != null, () => true);

        stage.Step(RestFrames);
        stage.Dev("heal");
        EnemyActor wolf = HoldWolf(stage);
        stage.Step(RestFrames);
        CleaveHit = Cast(stage, Keys.D1, () => wounds = 0, () => wounds > 0, () => wolf.IsActive);

        stage.Step(RestFrames);
        stage.Dev("heal");
        if (!wolf.IsActive)
        {
            wolf = HoldWolf(stage);
            stage.Step(RestFrames);
        }

        BoltHit = Cast(stage, Keys.D2, () => wounds = 0, () => wounds > 0, () => true);
    }

    private EnemyActor HoldWolf(Stage stage)
    {
        HashSet<EnemyActor> before = [.. Enemies(stage)];
        stage.Dev("spawn wolf 1 3");
        EnemyActor wolf = Enemies(stage).Single(e => !before.Contains(e));
        stage.BeforeTick = () =>
        {
            Vector3 spot = new(Target.X, wolf.Position.Y, Target.Z);
            stage.Late.Call(wolf, "SetAuthoritativeState", spot, -Aim, EnemyBehaviorState.Idle);
        };
        return wolf;
    }

    private static IEnumerable<EnemyActor> Enemies(Stage stage) =>
        stage.Late.Get<IReadOnlyList<EnemyActor>>(stage.Late.Get(stage.World, "_enemies")!, "ActiveActors");

    // Presses the key of a slot and records from that moment until the answer is in and the take is full.
    private static Take Cast(Stage stage, Keys key, Action arm, Func<bool> answered, Func<bool> ready)
    {
        Assert.True(ready(), $"the stage was not ready for the key {key}");
        stage.Dev("mana 100");
        arm();
        stage.Keys = TestKeyboard.Down(key);
        return Watch(stage, $"the answer to the key {key}", answered, () => stage.Keys = TestKeyboard.Down());
    }

    private static Take QuietTake(Stage stage)
    {
        Take take = new([], [], []);
        stage.Sounds.Clear();
        for (int frame = 0; frame < TakeFrames; frame++)
        {
            stage.Step();
            Keep(stage, take);
        }

        Hear(stage, take);
        return take;
    }

    // The frames until the answer is in come in their own time over loopback; from there on the frames are counted.
    private static Take Watch(Stage stage, string what, Func<bool> answered, Action? afterFirstFrame = null)
    {
        Take take = new([], [], []);
        stage.Sounds.Clear();
        bool started = false;
        stage.StepUntil(what, () =>
        {
            if (started)
            {
                Keep(stage, take);
                afterFirstFrame?.Invoke();
            }

            started = true;
            return take.Frames.Count > 0 && answered();
        });

        for (int frame = 0; frame < TakeFrames; frame++)
        {
            stage.Step();
            Keep(stage, take);
        }

        Hear(stage, take);
        return take;
    }

    private static void Keep(Stage stage, Take take)
    {
        take.Frames.Add(stage.Effects);
        take.Lights.Add([.. stage.Lights.Select(light => light.Position)]);
    }

    private static void Hear(Stage stage, Take take)
    {
        foreach ((SoundId sound, Vector3? _, float volume) in stage.Sounds)
        {
            if (volume > 0f)
            {
                take.Sounds.Add(sound);
            }
        }
    }
}

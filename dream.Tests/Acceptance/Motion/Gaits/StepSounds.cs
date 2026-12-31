using System.Reflection;
using System.Runtime.CompilerServices;
using Dream.Application;
using Dream.Client.Audio;
using Dream.Client.Scenes;
using Dream.Client.World;
using Dream.Rendering.Core;
using Dream.Rendering.Effects;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Gaits;

/// <summary>
/// The scene's own step audio over a motion system, without a window: a scene and a renderer made without their
/// constructors, and a recorder for the sounds. No contract carries a step, so this file alone reaches the scene's
/// members by name, and says which one it could not find.
/// </summary>
internal sealed class StepSounds : IDisposable
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    private readonly PlayScene _scene;
    private readonly ClientWorldSession _world;
    private readonly MethodInfo _audioStep;
    private readonly Recorder _recorder = new();
    private readonly Vector3 _start;

    public StepSounds(MotionStage stage)
    {
        GameSettings settings = new(new Vector2i(1440, 1024));
        SceneEventHub events = new();
        _world = new ClientWorldSession(100, new Vector3(0f, 2f, 0f), events);
        _start = LevelStart(_world.Map);

        _scene = (PlayScene)RuntimeHelpers.GetUninitializedObject(typeof(PlayScene));
        Set(_scene, "_settings", settings);
        Set(_scene, "_events", events);
        Set(_scene, "_runtime", _world);
        object render = RuntimeHelpers.GetUninitializedObject(typeof(Render));
        Set(render, "<ActorMotion>k__BackingField", Field(typeof(MotionStage), "_poses").GetValue(stage)!);
        Set(_scene, "_render", render);
        // What the constructor would have made of the fields that need no argument.
        foreach (FieldInfo field in typeof(PlayScene).GetFields(Members))
        {
            if (field.GetValue(_scene) is null && field.FieldType.IsClass && field.FieldType != typeof(string)
                && field.FieldType.Namespace?.StartsWith("Dream.Rendering", StringComparison.Ordinal) != true
                && Array.Find(field.FieldType.GetConstructors(), c => c.GetParameters().All(p => p.IsOptional)) is { } constructor)
            {
                field.SetValue(_scene, constructor.Invoke([.. constructor.GetParameters().Select(p => p.DefaultValue)]));
            }
        }

        MethodInfo? step = typeof(PlayScene).GetMethod("UpdateLocalMovementAudio", Members);
        Assert.True(step is not null, "a landing and its sound cannot be observed together: PlayScene has no UpdateLocalMovementAudio");
        _audioStep = step!;
    }

    public int Heard => _recorder.Steps;

    // A place from which the walks of the tests stay on level ground: 22 units ahead, 10 to the left and 10 back.
    private static Vector3 LevelStart(Map map)
    {
        // From the middle of a cell, so a rounding error does not put the feet into the next column.
        for (float x = -39.5f; x <= 30f; x++)
        {
            for (float z = -34.5f; z <= 20f; z++)
            {
                if (!FxGroundProbe.TryFindGroundY(map, new Vector3(x, 8f, z), out float ground)) continue;
                bool Level(float dx, float dz) => FxGroundProbe.TryFindGroundY(map, new Vector3(x + dx, ground + .2f, z + dz), out float y)
                    && MathF.Abs(y - ground) < .01f;
                if (Enumerable.Range(0, 89).All(i => Level(0f, i * .25f))
                    && Enumerable.Range(0, 41).All(i => Level(i * .25f, 0f) && Level(0f, -i * .25f)))
                {
                    return new Vector3(x, ground, z);
                }
            }
        }

        throw new Xunit.Sdk.XunitException("the test world has no level ground to walk on");
    }

    /// <summary>One frame of the scene's step audio for a body whose feet stand at <paramref name="feet"/> from the start.</summary>
    public void Frame(Vector3 feet, float seconds)
    {
        object?[] arguments = [.. _audioStep.GetParameters().Select(object? (p) =>
            p.ParameterType == typeof(IGameAudio) ? _recorder
            : p.ParameterType == typeof(Vector3) ? _start + feet
            : p.ParameterType == typeof(float) ? seconds
            : p.ParameterType == typeof(bool) ? false
            : throw new Xunit.Sdk.XunitException($"a landing and its sound cannot be observed together: {_audioStep.Name} takes {p}"))];
        _audioStep.Invoke(_scene, arguments);
    }

    public void Dispose() => _world.Dispose();

    private static FieldInfo Field(Type type, string name)
    {
        FieldInfo? field = type.GetField(name, Members);
        Assert.True(field is not null, $"a landing and its sound cannot be observed together: {type.Name} has no {name}");
        return field!;
    }

    private static void Set(object target, string name, object value) => Field(target.GetType(), name).SetValue(target, value);

    private sealed class Recorder : IGameAudio
    {
        public int Steps { get; private set; }

        public bool IsActive => true;

        public AudioVolumes Volumes => AudioVolumes.Default;

        public void Play(SoundId id, float volume = 1f, float pitch = 1f) => Steps += id == SoundId.Footstep ? 1 : 0;

        public void PlayAt(SoundId id, Vector3 position, float volume = 1f, float pitch = 1f) => Play(id, volume, pitch);

        public void SetListener(Vector3 position, Vector3 right)
        {
        }

        public void SetMusic(MusicTrack track)
        {
        }

        public void SetAmbience(float night01)
        {
        }

        public void SetVolumes(AudioVolumes volumes)
        {
        }

        public void Dispose()
        {
        }
    }
}

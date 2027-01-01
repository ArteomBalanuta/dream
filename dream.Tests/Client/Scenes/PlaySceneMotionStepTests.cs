using System.Reflection;
using System.Runtime.CompilerServices;
using Dream.Application;
using Dream.Assets;
using Dream.Client.Audio;
using Dream.Client.Presentation;
using Dream.Client.Scenes;
using Dream.Rendering.Actors;
using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// When a player's step sounds: with the new figure as its feet come down, with the old one by the way walked.
// Both run here, as the switch is handed to the scene.
public sealed class PlaySceneMotionStepTests(PlaySceneMotionStepTests.SharedScene shared)
    : IClassFixture<PlaySceneMotionStepTests.SharedScene>
{
    public sealed class SharedScene : IAsyncLifetime
    {
        internal PlaySceneMotionInputsTests.Fixture Scene { get; private set; } = null!;

        public async Task InitializeAsync() => Scene = await PlaySceneMotionInputsTests.Fixture.StartAsync();

        public async Task DisposeAsync() => await Scene.DisposeAsync();
    }

    private const float Frame = 1f / 60f;
    private const float WalkSpeed = 1.72f;
    private const float SprintSpeed = 4f;
    private const int Frames = 240;

    private static readonly ActorKey LocalKey = new(ActorKind.LocalPlayer, 0);
    private static readonly ActorKey RemoteKey = new(ActorKind.RemotePlayer, 7);

    private PlayScene Scene => shared.Scene.Client.Scene;

    [Fact]
    public void WithTheNewFigure_TheOwnStepsSound_OnTheFramesInWhichTheFeetLand()
    {
        ActorMotionSystem motion = UseShippedClips();
        Recorder audio = new();
        int landed = 0;

        for (int i = 0; i < Frames; i++)
        {
            motion.Advance([Walker(LocalKey, WalkSpeed, i)], Frame);
            int feet = Landed(motion, ActorKind.LocalPlayer).Count;
            audio.Heard.Clear();

            // The feet handed over stand still: the way walked gives no step.
            Scene.PlayLocalSteps(true, audio, Vector3.Zero, grounded: true, dead: false, Frame);

            Assert.Equal(feet, audio.Heard.Count);
            Assert.All(audio.Heard, sound => Assert.Equal((SoundId.Footstep, (Vector3?)null), (sound.Id, sound.Position)));
            landed += feet;
        }

        Assert.True(landed >= 4, $"Only {landed} feet landed in {Frames} frames of walking.");
    }

    [Fact]
    public void ContactsOfOneFrame_SoundOnceForEachPlayer_AndNotForOtherActors()
    {
        ActorMotionSystem motion = UseShippedClips();
        Recorder own = new();
        Recorder others = new();
        int[] landed = new int[2];

        for (int i = 0; i < Frames; i++)
        {
            motion.Advance(
                [
                    Walker(LocalKey, WalkSpeed, i),
                    Walker(RemoteKey, WalkSpeed, i),
                    Walker(new ActorKey(ActorKind.Enemy, 3), WalkSpeed, i),
                    Walker(new ActorKey(ActorKind.Villager, 4), WalkSpeed, i),
                ],
                Frame);
            List<FootContact> local = Landed(motion, ActorKind.LocalPlayer);
            List<FootContact> remote = Landed(motion, ActorKind.RemotePlayer);
            own.Heard.Clear();
            others.Heard.Clear();

            Scene.PlayLocalSteps(true, own, Vector3.Zero, grounded: true, dead: false, Frame);
            Scene.PlayRemoteSteps(true, others, [], Frame);

            Assert.Equal(local.Count, own.Heard.Count);
            // The others are heard where their feet came down.
            Assert.Equal(remote.Select(foot => (Vector3?)foot.Position), others.Heard.Select(sound => sound.Position));
            landed[0] += local.Count;
            landed[1] += remote.Count;
        }

        Assert.True(landed[0] >= 4 && landed[1] >= 4, $"{landed[0]} local and {landed[1]} remote feet landed.");
    }

    [Theory]
    [InlineData(0f, true, true)]
    [InlineData(WalkSpeed, false, true)]
    [InlineData(WalkSpeed, true, false)]
    public void AtRest_InTheAir_AndDead_NoStepSounds(float speed, bool grounded, bool alive)
    {
        ActorMotionSystem motion = UseShippedClips();
        Recorder audio = new();

        for (int i = 0; i < Frames; i++)
        {
            motion.Advance(
                [
                    Walker(LocalKey, speed, i) with { Grounded = grounded, IsAlive = alive },
                    Walker(RemoteKey, speed, i) with { Grounded = grounded, IsAlive = alive },
                ],
                Frame);
            // A way that would give the old figure its steps.
            Scene.PlayLocalSteps(true, audio, new Vector3(0f, 0f, i * .05f), grounded: true, dead: false, Frame);
            Scene.PlayRemoteSteps(true, audio, [Remote(i * .05f)], Frame);
        }

        Assert.Empty(audio.Heard);
    }

    [Fact]
    public void AFasterStep_IsLouder()
    {
        float[] slow = Volumes(.8f);
        float[] fast = Volumes(4f);

        Assert.NotEmpty(slow);
        Assert.NotEmpty(fast);
        Assert.All(slow.Concat(fast), volume => Assert.InRange(volume, .05f, 1f));
        Assert.True(slow.Max() < fast.Min(), $"slow up to {slow.Max()}, fast from {fast.Min()}");
    }

    [Fact]
    public void WithoutARenderer_TheNewFigureIsSilent()
    {
        shared.Scene.Set("_render", null!);
        Prepare();
        Recorder audio = new();

        for (int i = 0; i < Frames; i++)
        {
            Scene.PlayLocalSteps(true, audio, new Vector3(0f, 0f, i * .05f), grounded: true, dead: false, Frame);
            Scene.PlayRemoteSteps(true, audio, [Remote(i * .05f)], Frame);
        }

        Assert.Empty(audio.Heard);
    }

    [Fact]
    public void WithTheOldFigure_StepsComeFromTheWayWalked_AndNotFromTheContacts()
    {
        ActorMotionSystem motion = UseShippedClips();
        Recorder standing = new();
        Recorder own = new();
        Recorder others = new();

        for (int i = 0; i < Frames; i++)
        {
            motion.Advance([Walker(LocalKey, WalkSpeed, i), Walker(RemoteKey, WalkSpeed, i)], Frame);
            Scene.PlayLocalSteps(false, standing, Vector3.Zero, grounded: true, dead: false, Frame);
            Scene.PlayRemoteSteps(false, standing, [Remote(0f)], Frame);
        }

        Prepare();
        for (int i = 0; i < 100; i++)
        {
            Scene.PlayLocalSteps(false, own, new Vector3(0f, 0f, i * .02f), grounded: true, dead: false, Frame);
            Scene.PlayRemoteSteps(false, others, [Remote(i * .02f)], Frame);
        }

        Assert.Empty(standing.Heard);
        // Just under two units walked, at a stride of .64.
        Assert.Equal(3, own.Heard.Count);
        Assert.All(own.Heard, sound => Assert.Equal((.8f, (Vector3?)null), (sound.Volume, sound.Position)));
        Assert.Equal(3, others.Heard.Count);
        Assert.All(others.Heard, sound => Assert.Equal((.7f, true), (sound.Volume, sound.Position.HasValue)));
    }

    // The view asked for decides nothing about the feet: there is one view, and a sprint drawn fast loses no step.
    [Fact]
    public void AskedForFirstPerson_ASprintAt144FramesSoundsAsManyStepsAsInTheIsometricView()
    {
        GameSettings settings = (GameSettings)typeof(PlayScene)
            .GetField("_settings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Scene)!;
        int first = Sprint(settings, CameraViewMode.FirstPerson, 1f / 144f);
        int isometric = Sprint(settings, CameraViewMode.Isometric, 1f / 144f);
        int slow = Sprint(settings, CameraViewMode.Isometric, Frame);

        Assert.True(isometric >= 8, $"Only {isometric} steps in four seconds of sprinting.");
        Assert.InRange(first, isometric - 1, isometric + 1);
        Assert.InRange(isometric, slow - 1, slow + 1);
    }

    private int Sprint(GameSettings settings, CameraViewMode view, float seconds)
    {
        settings.SetCameraViewMode(view);
        ActorMotionSystem motion = UseShippedClips();
        Recorder audio = new();
        for (int i = 0; i * seconds < 4f; i++)
        {
            motion.Advance(
                [Walker(LocalKey, SprintSpeed, 0) with { Position = new Vector3(0f, 1f, SprintSpeed * i * seconds) }], seconds);
            Scene.PlayLocalSteps(true, audio, Vector3.Zero, grounded: true, dead: false, seconds);
        }

        return audio.Heard.Count;
    }

    private float[] Volumes(float speed)
    {
        ActorMotionSystem motion = UseShippedClips();
        Recorder audio = new();
        for (int i = 0; i < Frames; i++)
        {
            motion.Advance([Walker(LocalKey, speed, i)], Frame);
            Scene.PlayLocalSteps(true, audio, Vector3.Zero, grounded: true, dead: false, Frame);
        }

        return [.. audio.Heard.Select(sound => sound.Volume)];
    }

    // Hands the scene a renderer that has nothing but actor motion, with the shipped clips.
    private ActorMotionSystem UseShippedClips()
    {
        ActorMotionSystem motion = new(AssetPaths.AnimationsDirectory, line => Assert.Fail(line));
        Assert.True(SpinWait.SpinUntil(() => motion.PendingClips == 0, TimeSpan.FromSeconds(30)), "The clips are still loading.");
        object render = RuntimeHelpers.GetUninitializedObject(typeof(Render));
        typeof(Render).GetField("<ActorMotion>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(render, motion);
        shared.Scene.Set("_render", render);
        Prepare();
        return motion;
    }

    // What the scene's constructor makes, fresh for each use.
    private void Prepare()
    {
        shared.Scene.Set("_localFootsteps", new FootstepCadence());
        shared.Scene.Set("_audioRandom", new Random(1));
        FieldInfo walkers = typeof(PlayScene).GetField("_audioRemoteWalkers", BindingFlags.Instance | BindingFlags.NonPublic)!;
        walkers.SetValue(Scene, Activator.CreateInstance(walkers.FieldType));
    }

    private static List<FootContact> Landed(ActorMotionSystem motion, ActorKind kind) =>
        [.. motion.Contacts.ToArray().Where(foot => foot.Actor.Kind == kind)];

    private static ActorMotionInputs Walker(ActorKey key, float speed, int frame) => new(
        key,
        $"{key.Kind}-{key.Id}",
        new Vector3(key.Id, 1f, speed * frame * Frame),
        Vector3.UnitZ,
        new Vector3(0f, 0f, speed),
        MoveIntent: speed > 0f,
        Grounded: true,
        IsAlive: true,
        Discontinuity: false);

    private static RemotePlayerPresentationState Remote(float z) => new(
        RemoteKey.Id,
        "session-7",
        "Player 7",
        new InterpolatedActorPose(new Vector3(0f, 1f, z), Vector3.UnitZ),
        CurrentHealth: 100,
        MaxHealth: 100,
        IsAlive: true);

    private sealed class Recorder : IGameAudio
    {
        public List<(SoundId Id, Vector3? Position, float Volume)> Heard { get; } = [];

        public bool IsActive => true;

        public AudioVolumes Volumes => AudioVolumes.Default;

        public void Play(SoundId id, float volume = 1f, float pitch = 1f) => Heard.Add((id, null, volume));

        public void PlayAt(SoundId id, Vector3 position, float volume = 1f, float pitch = 1f) => Heard.Add((id, position, volume));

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

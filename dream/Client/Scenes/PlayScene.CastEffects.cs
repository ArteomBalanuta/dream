using Dream.Client.Audio;
using Dream.Client.Presentation;
using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using Dream.Simulation.World;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Client.Scenes;

// The effects and sounds of the running casts, and what they may ask of the scene.
public partial class PlayScene
{
    private const float FreeLineStep = 0.25f;

    // Longer than any skill reaches; it bounds the steps of a nonsense range.
    private const float MaxFreeLine = 64f;

    private SkillStandIns? _skillStandIns;

    partial void AdvanceCastEffectStandIns() =>
        (_skillStandIns ??= new SkillStandIns(_events, new SkillFxWorld(this), new StandInAudio())).Advance(_castBook!);

    // Once a frame, before the effects are advanced, so that a push of the picture acts in the same frame.
    internal void UpdateCastEffects(in WorldSessionPresentationState presentation, float night, float dt)
    {
    }

    // The held pictures of the casts, before the particles. Returns the end index of what was written.
    internal int WriteCastEffects(FxInstance[] destination, int start) => start;

    // True while the actor's main hand shows a bow.
    private bool ActorHoldsBow(int actorId)
    {
        if (actorId == _serverLocalActorId)
        {
            return IsBow(_localEquipmentVisuals.MainHand);
        }

        IReadOnlyList<RemotePlayerPresentationState>? players = _fxRemotePlayers;
        for (int i = 0; i < (players?.Count ?? 0); i++)
        {
            if (players![i].ActorId == actorId)
            {
                return IsBow(players[i].Equipment.MainHand);
            }
        }

        return false;
    }

    private static bool IsBow(string? visual) => visual is "held.weapon.bow" or "held.weapon.short-bow";

    private sealed class SkillFxWorld(PlayScene scene) : ISkillFxWorld
    {
        public bool TryBody(int actorId, out Vector3 centre)
        {
            if (actorId == scene._serverLocalActorId)
            {
                centre = scene._runtime.LocalRenderPose.Position;
                return true;
            }

            return scene._scenePresenter.TryGetRemotePlayerPosition(actorId, scene.RemotePlayerRenderTick, out centre);
        }

        public bool TryGround(Vector3 near, out float y) => FxGroundProbe.TryFindGroundY(scene._runtime.Map, near, out y);

        public float FreeLength(Vector3 origin, Vector3 direction, float range)
        {
            float length = direction.Length;
            if (!float.IsFinite(length) || length <= 0f || !float.IsFinite(range) || range <= 0f
                || !float.IsFinite(origin.LengthSquared))
            {
                return 0f;
            }

            range = MathF.Min(range, MaxFreeLine);
            Vector3 along = direction / length;
            Map map = scene._runtime.Map;
            for (float at = FreeLineStep; at <= range; at += FreeLineStep)
            {
                Vector3 point = origin + (along * at);
                if (map.TryGetGeometryCellAtCell(
                        (int)MathF.Floor(point.X), (int)MathF.Floor(point.Y), (int)MathF.Floor(point.Z)) is not null)
                {
                    return at - FreeLineStep;
                }
            }

            return range;
        }

        public bool HoldsBow(int actorId) => scene.ActorHoldsBow(actorId);
    }

    // What a stand-in sound is among the sounds the game has.
    internal static SoundId SoundOf(StandInSound sound) => sound switch
    {
        StandInSound.Swing => SoundId.Swing,
        StandInSound.Jump => SoundId.Jump,
        StandInSound.BlockBreak => SoundId.BlockBreak,
        StandInSound.Land => SoundId.Land,
        StandInSound.BlockCrack => SoundId.BlockCrack,
        StandInSound.Respawn => SoundId.Respawn,
        _ => throw new ArgumentOutOfRangeException(nameof(sound), sound, "No sound for this stand-in.")
    };

    private sealed class StandInAudio : IStandInSounds
    {
        public void Play(StandInSound sound, Vector3 place, float volume, float pitch) =>
            CurrentGameAudio.Instance.PlayAt(SoundOf(sound), place, volume, pitch);
    }
}

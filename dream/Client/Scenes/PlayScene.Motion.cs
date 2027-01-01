using Dream.Client.Presentation;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Effects;
using Dream.Simulation.Enemies;
using Dream.Simulation.Physics;
using Dream.Simulation.Players;
using OpenTK.Mathematics;

namespace Dream.Client.Scenes;

// The scene's two hand-overs to actor motion, and the facts it collects for both players. With the old
// figure both return at once. Neither needs Render, so a scene without a window can run them.
public partial class PlayScene
{
    // Feet this close above the ground stand on it.
    private const float GroundedHeight = 0.3f;

    // Reused each frame; grows to the largest number of players seen.
    private ActorMotionInputs[]? _motionInputs;

    // The local player's casts that motion has not taken yet, and the one it took last.
    private readonly SkillCastLine _localCasts = new();
    private SkillCast _localCast;
    private int _localSkillSerial;

    // What the last collected frame saw of the local player, to tell where not to blend from before.
    private bool _motionSeen;
    private bool _motionWasAlive;
    private bool _motionWasNoclip;
    private Vector3 _motionPosition;

    // Once per drawn frame, after the remote players are placed and before audio, lights and shadows.
    private void AdvanceActorMotion(
        in WorldSessionPresentationState presentation,
        IReadOnlyList<RemotePlayerPresentationState> remotePlayers,
        float seconds)
    {
        ReadOnlySpan<ActorMotionInputs> actors = CollectActorInputs(FigureSwitch.UseNew, remotePlayers);
        if (!actors.IsEmpty)
        {
            _render?.ActorMotion.Advance(actors, seconds);
        }
    }

    // Once for each accepted cast of the local player, with its skill key and the direction of its effect.
    internal void OnLocalSkill(string skillKey, Vector3 direction) =>
        QueueLocalCast(FigureSwitch.UseNew, skillKey, direction);

    // What the scene knows about the local player in one frame.
    internal readonly record struct LocalMotionFacts(
        string? Identity,
        Vector3 Position,
        Vector3 Facing,
        Vector3 Velocity,
        bool MoveIntent,
        bool Grounded,
        bool IsAlive,
        bool Discontinuity,
        int AttackSerial,
        float AttackIntervalSeconds,
        int HitSerial,
        bool InCombat,
        PlayerEquipmentVisuals Shown,
        int SkillSerial,
        SkillCast Cast,
        float CastAgeSeconds);

    internal static ActorMotionInputs LocalInputs(in LocalMotionFacts facts)
    {
        SkillCast cast = facts.Cast;
        bool hasCast = cast.Key is not null;
        return new ActorMotionInputs(
            new ActorKey(ActorKind.LocalPlayer, 0),
            facts.Identity,
            facts.Position,
            facts.Facing,
            facts.Velocity,
            facts.MoveIntent,
            facts.Grounded,
            facts.IsAlive,
            facts.Discontinuity,
            AttackSerial: facts.AttackSerial,
            AttackIntervalSeconds: facts.AttackIntervalSeconds,
            SkillSerial: facts.SkillSerial,
            SkillKey: cast.Key,
            SkillAgeSeconds: hasCast ? facts.CastAgeSeconds : float.PositiveInfinity,
            SkillDirection: cast.Direction,
            SkillMarks: cast.Marks,
            SkillNeedsCombat: hasCast && SkillCastFacts.NeedsCombat(cast.Key!),
            InCombat: facts.InCombat,
            HitSerial: facts.HitSerial,
            MainHand: facts.Shown.MainHand,
            OffHand: facts.Shown.OffHand,
            WearsCloth: WearsCloth(facts.Shown));
    }

    // Remote casts are not handed over yet: the presenter keeps no line of them.
    internal static ActorMotionInputs RemoteInputs(in RemotePlayerPresentationState remote, bool grounded) => new(
        new ActorKey(ActorKind.RemotePlayer, remote.ActorId),
        remote.SessionId,
        remote.Pose.Position,
        remote.Pose.Facing,
        remote.DrawnMotion.Velocity,
        MoveIntent: remote.DrawnMotion.StillMovingAtNewest,
        Grounded: grounded,
        IsAlive: remote.IsAlive,
        Discontinuity: false,
        AttackSerial: remote.AttackSerial,
        HitSerial: remote.HitSerial,
        MainHand: remote.Equipment.MainHand,
        OffHand: remote.Equipment.OffHand,
        WearsCloth: WearsCloth(remote.Equipment));

    // This frame's facts of the local player, first, and of every remote one; none with the old figure.
    internal ReadOnlySpan<ActorMotionInputs> CollectActorInputs(
        bool newFigure, IReadOnlyList<RemotePlayerPresentationState> remotePlayers, IReadOnlyList<EnemyActor>? enemies = null)
    {
        if (!newFigure)
        {
            return default;
        }

        int count = remotePlayers.Count + 1;
        if (_motionInputs is null || _motionInputs.Length < count)
        {
            _motionInputs = new ActorMotionInputs[count];
        }

        _motionInputs[0] = LocalInputs(CollectLocalFacts());
        // Indexed, not foreach: the list is an interface here, and its enumerator would box.
        for (int i = 0; i < remotePlayers.Count; i++)
        {
            RemotePlayerPresentationState remote = remotePlayers[i];
            _motionInputs[i + 1] = RemoteInputs(in remote, IsGrounded(remote.Pose.Position));
        }

        return _motionInputs.AsSpan(0, count);
    }

    internal void QueueLocalCast(bool newFigure, string skillKey, Vector3 direction)
    {
        if (newFigure)
        {
            _localCasts.Add(skillKey, direction, SkillCastFacts.MarksOf(skillKey), _clientPresentationTimeSeconds);
        }
    }

    private LocalMotionFacts CollectLocalFacts()
    {
        Player player = _runtime.Player;
        CountLocalActionSerials(player);

        Vector3 position = _runtime.LocalRenderPose.Position;
        bool alive = player.Combatant.Health.IsAlive;
        bool noclip = player.IsNoclipEnabled;
        bool respawned = _motionSeen && alive && !_motionWasAlive;
        // Joining, respawning, switching noclip and a snap: nothing to blend from.
        bool discontinuity = !_motionSeen || respawned || noclip != _motionWasNoclip
            || (position.Xz - _motionPosition.Xz).LengthSquared
                > LocalPlayerRenderSmoother.SnapDistance * LocalPlayerRenderSmoother.SnapDistance;
        _motionSeen = true;
        _motionWasAlive = alive;
        _motionWasNoclip = noclip;
        _motionPosition = position;

        bool inCombat = _runtime.InteractionMode == PlayerInteractionMode.Combat;
        if (!alive || respawned)
        {
            _localCasts.Clear();
            _localCast = default;
        }

        if (!inCombat)
        {
            _localCasts.DropCombatCasts();
        }

        if (alive && _localCasts.TryTake(out SkillCast next))
        {
            _localCast = next;
            _localSkillSerial++;
        }

        return new LocalMotionFacts(
            _remoteClient.SessionId,
            position,
            _runtime.LocalRenderPose.Facing,
            player.PhysicsBody.LinearVelocity.ToOpenTK(),
            _localPlayerWasMoving,
            IsGrounded(position),
            alive,
            discontinuity,
            _localAttackSerial,
            (float)player.Combatant.DerivedStats.AttackIntervalSeconds,
            _localHitSerial,
            inCombat,
            ResolveShownGear().Equipment,
            _localSkillSerial,
            _localCast,
            (float)(_clientPresentationTimeSeconds - _localCast.ArrivedSeconds));
    }

    // Whether the feet of a player drawn here stand on the ground.
    private bool IsGrounded(Vector3 position)
    {
        Vector3 feet = FxShadowRules.PlayerFeet(position);
        return FxGroundProbe.TryFindGroundY(_runtime.Map, feet, out float groundY) && feet.Y - groundY < GroundedHeight;
    }

    private static bool WearsCloth(in PlayerEquipmentVisuals shown) =>
        shown.Back is not null || shown.Body is not null || shown.Legs is not null;
}

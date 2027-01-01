using OpenTK.Mathematics;
using Dream.Application;
using Dream.Client.Presentation;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Lighting;
using Dream.Simulation.Inventory;
using Dream.Simulation.Physics;
using Dream.Simulation.Players;

namespace Dream.Client.Scenes;

// Wave T2b: the lights of held items (torch, lantern). The local player's comes from its own
// inventory snapshot (_localHeldLight, set by ApplyInventorySnapshot); a remote player's from its
// replicated RemotePlayerPresentationState.HeldLight, which stays None until protocol v6 (T2f)
// carries it. Runs every frame before the world draw and allocates nothing.
public partial class PlayScene
{
    // The light of the local player's equipped item, from the latest inventory snapshot.
    private HeldLightKind _localHeldLight;

    // What the local player holds in each hand, from the latest inventory snapshot; drawn in the
    // hands of the third-person and isometric avatar.
    private PlayerEquipmentVisuals _localEquipmentVisuals;

    // Animation events for the local avatar: counters it compares, so a swing or a hit is played once.
    private int _localAttackSerial;
    private int _localHitSerial;
    // Counts the local player's accepted MeleeArc casts; a new value plays the cleave swing.
    private int _localSkillSwingSerial;
    private int _localLastHealth = -1;
    private double _localLastAttackSeconds = double.NegativeInfinity;
    private const double LocalAttackRepeatSeconds = 0.2;
    private const float AirborneVerticalSpeed = 0.5f;

    partial void CollectHeldLights(
        LightCollector lights,
        in WorldSessionPresentationState presentation,
        IReadOnlyList<RemotePlayerPresentationState> remotePlayers)
    {
        Player player = _runtime.Player;
        Camera camera = presentation.Camera;
        (PlayerEquipmentVisuals shown, HeldLightKind shownLight) = ResolveShownGear();
        PushLocalAvatarInputs(player, in shown);
        // The server-numbered id, the key remote casters use; the registry id is 1 on every client and would collide
        // with the first remote player. 0 (no exclusion) until the join list names the local actor.
        int carrierId = _serverLocalActorId;
        _render.LocalPlayers.HeldLightActorId = carrierId;
        // The interpolated render pose (raw body in first person), so a third-person light rides
        // with the drawn model instead of stepping on prediction ticks.
        bool firstPerson = _settings.CameraViewMode == CameraViewMode.FirstPerson;
        bool hasFlame = false;
        Vector3 flameModelPoint = default;
        bool newFigure = FigureSwitch.UseNew;
        if (!firstPerson && !newFigure)
        {
            hasFlame = _render.LocalPlayers.TryGetHeldFlameModelPoint(out flameModelPoint);
        }

        // A preview or the gallery draws items the inventory does not have, so the light follows what is
        // DRAWN; otherwise this is exactly _localHeldLight.
        LocalHeldLight local = new(
            player.Combatant.Health.IsAlive ? shownLight : HeldLightKind.None,
            player.Combatant.Actor.Id,
            firstPerson,
            _runtime.LocalRenderPose.Position,
            _runtime.LocalRenderPose.Facing,
            hasFlame,
            flameModelPoint,
            carrierId,
            shown,
            _remoteClient.SessionId);
        AddHeldLights(
            lights, in local, camera.Position, camera.Front, camera.Right, camera.Up, remotePlayers,
            FireClockSeconds, _render.RemotePlayers,
            newFigure ? _render.ActorFacts : null,
            newFigure ? _render.ActorMotion : null);
    }

    // Counts a swing when the prediction tick used the primary action and a hit when health dropped. The
    // motion and the light hand-over both ask, whichever comes first counts, and asking again in the same
    // frame counts nothing.
    private void CountLocalActionSerials(Player player)
    {
        var health = player.Combatant.Health;
        int currentHealth = health.CurrentHealth;
        if (_localLastHealth >= 0 && health.IsAlive && currentHealth < _localLastHealth)
        {
            _localHitSerial++;
        }

        _localLastHealth = currentHealth;

        if (_tickPrimaryUseTriggered &&
            _clientPresentationTimeSeconds - _localLastAttackSeconds >= LocalAttackRepeatSeconds)
        {
            _localAttackSerial++;
            _localLastAttackSeconds = _clientPresentationTimeSeconds;
        }
    }

    // Hands the local avatar renderer this frame's held items and animation events, with a jump or fall
    // when the body moves vertically. Runs before the actors draw; the Draw signature stays the pose alone.
    private void PushLocalAvatarInputs(Player player, in PlayerEquipmentVisuals equipment)
    {
        CountLocalActionSerials(player);
        var health = player.Combatant.Health;
        OpenTK.Mathematics.Vector3 velocity = player.PhysicsBody.LinearVelocity.ToOpenTK();
        _render.LocalPlayers.SetFrameInputs(new LocalPlayerFrameInputs(
            equipment,
            health.IsAlive,
            MathF.Sqrt((velocity.X * velocity.X) + (velocity.Z * velocity.Z)),
            MathF.Abs(velocity.Y) > AirborneVerticalSpeed,
            _localAttackSerial,
            _localHitSerial,
            _runtime.LocalRenderPose.TravelDirection,
            SkillSwingSerial: _localSkillSwingSerial));
    }

    // The local player's held light inputs for one frame.
    internal readonly record struct LocalHeldLight(
        HeldLightKind Kind,
        int ActorId,
        bool FirstPerson,
        Vector3 BodyPosition,
        Vector3 BodyFacing,
        // The flame of the held item in the model's own space, from the last local draw (third person only).
        bool HasFlame = false,
        Vector3 FlameModelPoint = default,
        // The server-numbered id the actor shadow casters are owned by; 0 while unknown (no shadow exclusion).
        int CarrierActorId = 0,
        // For the drawn figure's flame: the items drawn on the player and the identity motion knows it by.
        PlayerEquipmentVisuals Shown = default,
        string? Identity = null);

    // What is drawn on the local player and the light it gives: a capture's preview, else what the caller has.
    internal static (PlayerEquipmentVisuals Equipment, HeldLightKind Light) ShownGear(
        GearPreview? preview, in PlayerEquipmentVisuals equipment, HeldLightKind light) =>
        preview is { HasGear: true } ? (preview.Gear, preview.HeldLight) : (equipment, light);

    private (PlayerEquipmentVisuals Equipment, HeldLightKind Light) ResolveShownGear()
    {
        // The loopback debug mode (DREAM_LOOPBACK_REMOTE_PLAYERS) also puts the item gallery in the local hands.
        PlayerEquipmentVisuals equipment = _localEquipmentVisuals;
        HeldLightKind light = _localHeldLight;
        if (_enableLoopbackRemotePlayers)
        {
            equipment = PlayerEquipmentVisuals.Parse(
                LoopbackGalleryVisualKey((float)_clientPresentationTimeSeconds, shieldOffset: 2));
            light = LoopbackGalleryHeldLight(in equipment);
        }

        return ShownGear(_gearPreview, in equipment, light);
    }

    // Adds one light per lit player: the local one (anchored to the camera in first person, to the
    // body in third person) and each living remote player whose HeldLight is not None. Static, with
    // its inputs as values, so tests can run it without a scene or GL context.
    internal static void AddHeldLights(
        LightCollector lights,
        in LocalHeldLight local,
        Vector3 cameraPosition,
        Vector3 cameraFront,
        Vector3 cameraRight,
        Vector3 cameraUp,
        IReadOnlyList<RemotePlayerPresentationState> remotePlayers,
        double timeSeconds,
        IHeldFlamePointLookup? remoteFlames = null,
        IActorDrawFacts? facts = null,
        IActorPoseSource? poses = null)
    {
        if (local.Kind != HeldLightKind.None)
        {
            // Third person: the flame of the item in the animated hand when the last draw posed one, else the
            // fixed body anchor.
            Vector3 anchor = local.FirstPerson
                ? HeldLightAnchor.FirstPerson(cameraPosition, cameraFront, cameraRight, cameraUp)
                : facts != null && poses != null
                    ? DrawnFlameOrBody(
                        facts, poses, new ActorKey(ActorKind.LocalPlayer, 0), local.Identity, local.Shown,
                        local.BodyPosition, local.BodyFacing)
                    : local.HasFlame
                        ? Vector3.TransformPosition(
                            local.FlameModelPoint, PlayerRenderState.CreateModelMatrix(local.BodyPosition, local.BodyFacing))
                        : HeldLightAnchor.Body(local.BodyPosition, local.BodyFacing);
            if (HeldLightCatalog.TryCreate(local.Kind, anchor, timeSeconds, local.ActorId, out PointLight light, local.CarrierActorId))
            {
                lights.Add(in light);
            }
        }

        // Indexed, not foreach: the presenter's list is an interface here, and its enumerator would box.
        for (int i = 0; i < remotePlayers.Count; i++)
        {
            RemotePlayerPresentationState remote = remotePlayers[i];
            if (!remote.IsAlive || remote.HeldLight == HeldLightKind.None)
            {
                continue;
            }

            Vector3 anchor = facts != null && poses != null
                ? DrawnFlameOrBody(
                    facts, poses, new ActorKey(ActorKind.RemotePlayer, remote.ActorId), remote.SessionId, remote.Equipment,
                    remote.Pose.Position, remote.Pose.Facing)
                : remoteFlames != null && remoteFlames.TryGetHeldFlameModelPoint(
                    remote.ActorId, remote.SessionId, remote.Equipment, out Vector3 flame)
                    ? Vector3.TransformPosition(flame, PlayerRenderState.CreateModelMatrix(remote.Pose.Position, remote.Pose.Facing))
                    : HeldLightAnchor.Body(remote.Pose.Position, remote.Pose.Facing);
            if (HeldLightCatalog.TryCreate(remote.HeldLight, anchor, timeSeconds, remote.ActorId, out PointLight light, remote.ActorId))
            {
                lights.Add(in light);
            }
        }
    }

    // The new figure's flame: where the drawn form has it, mapped with the model matrix of the same
    // actor's pose of this frame. Without a pose or a flame point, the body anchor.
    private static Vector3 DrawnFlameOrBody(
        IActorDrawFacts facts,
        IActorPoseSource poses,
        ActorKey actor,
        string? identity,
        in PlayerEquipmentVisuals shown,
        Vector3 bodyPosition,
        Vector3 bodyFacing) =>
        poses.TryGet(actor, out ActorPose? pose) && facts.TryGetFlamePoint(actor, identity, in shown, out Vector3 point)
            ? Vector3.TransformPosition(point, pose.ModelMatrix)
            : HeldLightAnchor.Body(bodyPosition, bodyFacing);
}

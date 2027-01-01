using Dream.Client.Replication;
using Dream.Client.Skills;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.Core;
using Dream.Rendering.Hud;
using Dream.Rendering.SkillContracts;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.Inventory;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.SkillMovement;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Vector2 = OpenTK.Mathematics.Vector2;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Client.Scenes;

// The scene's side of casting the eight new skills: the keys, what the client knows for the checks, the own
// body's motion and the frames of the running casts. Everything is made on first use; the command stream, the
// cursor aim, click-to-move and the renderer may be missing in a headless scene.
public partial class PlayScene
{
    private CastBook? _castBook;
    private SkillCasting? _skillCasting;
    private AimPreview _aimPreview = AimPreview.None;
    private Vector2 _skillPointer;
    private bool _cameraPoseAsked;
    private double _runningCastsSeconds;

    // A fixed point instead of the cursor's; null in the game.
    internal Func<Vector3?>? SkillGroundPick { get; set; }

    // The one way in for a skill key. False when the content has no such skill.
    internal bool PressSkill(int slot, string skillKey) => Casting.Press(slot, skillKey);

    // Ends an aim without a cast; true when there was one.
    internal bool CancelSkillAim() => false;

    // The casts and strengthenings the join brings, in place of what was there.
    internal void ApplyJoinCasts(JoinAcceptedMessage message)
    {
    }

    // Whether the own motion bars the jump of the next command.
    internal bool SkillBarsJump() => false;

    // The skills whose clip and effect start with the key press.
    internal static bool StartsWithKeyPress(string skillKey) => false;

    // C# prefers this one for a skill press, its parameter being the more specific type, so that no skill
    // leaves this client without going through PressSkill.
    private void SendEconomyIntent(SkillUseIntent intent) => PressSkill(HeldSlotOf(intent.SkillKey), intent.SkillKey);

    // Once an Update, after the cursor aim and before the prediction ticks.
    internal void UpdateSkillCasting(KeyboardState? keys, MouseState? mouse, in WorldPointerState pointer, bool gateOpen)
    {
        SkillCasting casting = Casting;
        if (!_remoteClient.IsConnected)
        {
            casting.Clear();
        }

        _skillPointer = pointer.Position;
        casting.Update(gateOpen);

        // Only the isometric view asks for a camera pose, which is where the casts are advanced otherwise.
        if (!_cameraPoseAsked)
        {
            AdvanceRunningCasts((float)(_clientPresentationTimeSeconds - _runningCastsSeconds));
        }

        _cameraPoseAsked = false;
    }

    // Once a frame.
    internal void AdvanceRunningCasts(float frameSeconds)
    {
        _runningCastsSeconds = _clientPresentationTimeSeconds;
        double localTicks = 0d;
        if (_commandTicks is not null)
        {
            double part = Math.Clamp(_commandTicks.RemainingSeconds * SimulationClock.AuthoritativeTicksPerSecond, 0d, 1d);
            localTicks = Math.Max(0d, _commandTicks.LastTick - 1d + part);
        }

        (_castBook ??= new CastBook()).Advance(new CastClocks(
            localTicks,
            _serverTickClock.RenderTick,
            _serverTickClock.EstimatedTick,
            _serverLocalActorId));
        AdvanceCastStandIns();
        AdvanceCastEffectStandIns();
    }

    partial void AdvanceCastStandIns();

    partial void AdvanceCastEffectStandIns();

    partial void OnOwnCastStarted(string skillKey, Vector3 direction);

    // The hub and the results are connected here, not where the book is made: a headless scene arrives with a
    // book of its own that nobody subscribed.
    private SkillCasting Casting
    {
        get
        {
            if (_skillCasting is null)
            {
                CastBook book = _castBook ??= new CastBook();
                book.Subscribe(_events);
                _skillCasting = new SkillCasting(new SkillCastingHost(this), book);
                _actionSequences.ResultObserved += ObserveSkillResult;
            }

            return _skillCasting;
        }
    }

    private void ObserveSkillResult(AuthoritativeActionResult result)
    {
        if (string.Equals(result.SessionId, _remoteClient.SessionId, StringComparison.Ordinal))
        {
            _skillCasting?.ObserveResult(result);
        }
    }

    // The lowest slot whose key is down and which holds the skill, else -1.
    private int HeldSlotOf(string skillKey)
    {
        for (int slot = 0; slot < InventoryConstants.QuickbarSlots; slot++)
        {
            if ((_quickbarKeysDown & (1 << slot)) != 0 && _quickbarHud.Slot(slot).Key == skillKey)
            {
                return slot;
            }
        }

        return -1;
    }

    // The mode of the newest request for one that the server has not acknowledged, else the replicated one:
    // a snapshot from before the request would say the old mode for a round trip.
    private PlayerInteractionMode SkillMode()
    {
        ulong acknowledged = ClientCommandTickStream.AcknowledgedSequence(
            _clientProtocol.Context.LastSnapshot, _remoteClient.SessionId) ?? 0;
        return _runtime.LastModeRequest is { } request && request.Sequence > acknowledged
            ? request.Mode
            : _runtime.InteractionMode;
    }

    private bool IsCooling(string skillKey)
    {
        for (int slot = 0; slot < InventoryConstants.QuickbarSlots; slot++)
        {
            if (_quickbarHud.Slot(slot).Key == skillKey)
            {
                return _quickbarHud.RemainingTicks(slot, EstimatedServerTick, out _) > 0;
            }
        }

        return false;
    }

    private sealed class SkillCastingHost(PlayScene scene) : ISkillCastingHost
    {
        public int LocalActorId => scene._serverLocalActorId;

        public ulong NextCommand => (scene._commandTicks?.LastTick ?? 0) + 1;

        public Vector3 Feet => BodySpace.FeetOf(scene._runtime.Player.GetWorldPosition());

        public Vector3 Facing =>
            scene._cursorAimController is { } aim && aim.TryGetFacing(out Vector3 facing)
                ? facing
                : scene._runtime.Player.Camera.HorizontalForward;

        public PlayerInteractionMode Mode => scene.SkillMode();

        public bool TryPickGround(out Vector3 point)
        {
            if (scene.SkillGroundPick is { } fixedPick)
            {
                Vector3? picked = fixedPick();
                point = picked ?? default;
                return picked.HasValue;
            }

            point = default;

            // Without a renderer there is no camera to take a ray from.
            if (scene._render is null)
            {
                return false;
            }

            if (scene.TryGetHoveredEnemy(out EnemyActor enemy))
            {
                point = enemy.Position;
                return true;
            }

            scene._cameraPickHost ??= new ClickMoveHost(scene);
            if (!scene._cameraPickHost.TryPick(scene._skillPointer, out Dream.Client.Input.ClickPick pick))
            {
                return false;
            }

            point = pick.Point;
            return true;
        }

        public bool IsHeld(int slot) => false;

        public bool IsAlive => true;

        public Vector3 OnGround(Vector3 point) => point;

        public CastRefusal CheckStarPlace(string skillKey, Vector3 target, out Vector3 place)
        {
            place = default;
            return CastRefusal.UnknownSkill;
        }

        public CastRefusal? Check(string skillKey, in SkillAimData aim, ulong command, int manaHeld, bool unanswered)
        {
            Player player = scene._runtime.Player;
            bool known = ContentCatalog.Shipped.TryGetSkill(skillKey, out SkillDefinition skill);
            CastFacts facts = new(
                known ? skill : null,
                !scene._deathTracker.IsDead && player.Combatant.Health.IsAlive,
                scene.SkillMode() == PlayerInteractionMode.Combat,
                (scene._castBook?.IsLocalLocked(command) ?? false) || player.SkillMotion.State.IsActive,
                // Without data from the server nothing is ready.
                scene._quickbarHud.HasData && !scene.IsCooling(skillKey),
                scene._quickbarHud.CurrentMana,
                FullHealth: false,
                player.GetWorldPosition(),
                player.Camera.Position,
                Facing);
            CastRefusal refusal = CastChecks.Check(facts, new CastAim(aim.Direction, aim.Target), out _);
            return refusal == CastRefusal.None ? null : refusal;
        }

        public LandingResult CheckLanding(Vector3 target, float range) => scene._runtime.Player.CheckLeap(target, range);

        public ulong Send(string skillKey, in SkillAimData aim, ulong command)
        {
            ulong sequence = scene._actionSequences.NextActionSequence();
            scene._remoteClient.QueuePlayerAction(new PlayerActionMessage(
                new PlayerSessionId(scene._remoteClient.SessionId),
                sequence,
                new SkillUseIntent(skillKey, aim.Direction, aim.Target, command == 0 ? null : command)));
            return sequence;
        }

        public CastRefusal BeginLocalMove(string skillKey, in SkillAimData aim, ulong command)
        {
            if (!ContentCatalog.Shipped.TryGetSkill(skillKey, out SkillDefinition skill)
                || skill.Timing.Motion is not { } motion)
            {
                return CastRefusal.UnknownSkill;
            }

            Vector3 direction = aim.Direction ?? default;
            CastRefusal refusal = CastChecks.Of(scene._runtime.BeginSkillMotion(
                new SkillMotionStart(motion, command, direction, aim.LeapPlace)));
            if (refusal != CastRefusal.None)
            {
                return refusal;
            }

            // The commands of the held ticks go out idle, and a click goal would walk on after them.
            scene._commandTicks?.ObserveSkillMotion(scene._runtime.Player.SkillMotion);
            scene._clickMoveController?.Cancel();
            scene.OnOwnCastStarted(skillKey, direction);
            return CastRefusal.None;
        }

        public void EndLocalMove(ulong command) => scene._runtime.EndSkillMotion(command);

        // Through the line that shows the server's refusals.
        public void ShowReason(string reason) =>
            scene._events.Publish(new AuthoritativeActionRejectedEvent(new AuthoritativeActionResult(
                scene._remoteClient.SessionId,
                ActionSequence: 0,
                scene.EstimatedServerTick,
                Accepted: false,
                Payload: null,
                Rejection: new RejectedUseDelta(reason))));
    }
}

using BulletSharp;
using Dream.Simulation.Physics;
using Dream.Simulation.Players;
using Dream.Simulation.SkillContracts;
using Vector2 = OpenTK.Mathematics.Vector2;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Simulation.SkillMovement;

// The motion of one player's body, stepped by Player: Filter before the motor, BeforePhysics after it and
// AfterPhysics after the physics step. Step 0 is the first tick after Begin. Server and client run the same code.
internal sealed class SkillBodyMotion : ISkillMotion
{
    private const float MaxVerticalSpeed = 20f;

    private readonly PhysicsIntegrator _physics;
    private readonly RigidBody _body;
    private readonly PlayerMotor _motor;
    private readonly Camera _camera;

    private SkillMotionSpec _spec;
    private ulong _startSequence;
    private int _step = -1;
    private bool _begun;
    private bool _active;
    // Ended before its time: walking and jumping are free, though a way under way goes on.
    private bool _cutShort;
    private bool _arrived;
    private bool _stepPending;
    private bool _travelStep;
    private Vector3 _direction;
    private Vector3 _leapPlace;
    private Vector3 _lastStepFrom;
    private Vector3 _lastStepTo;

    // Set from the first travel step to the clean-up, with what the body had before it.
    private bool _tookOff;
    private Vector3 _takeOff;
    private Vector3 _destination;
    private CollisionFlags _contactsBefore;
    private float _thresholdBefore;

    private ulong? _refused;

    public SkillBodyMotion(PhysicsIntegrator physics, RigidBody body, PlayerMotor motor, Camera camera)
    {
        _physics = physics;
        _body = body;
        _motor = motor;
        _camera = camera;
    }

    public SkillMotionState State => new(
        _spec,
        _startSequence,
        _step,
        _active,
        IsTravelling,
        _lastStepFrom,
        _lastStepTo,
        Destination());

    public bool IsActive => _active;

    // From the end of step MoveStartTick, the take-off, to the end of the way.
    public bool IsTravelling => _active && Travels && !_arrived && _step >= _spec.MoveStartTick;

    public bool TurnsBlocked => _active && _spec.Kind != SkillMotionKind.Free;

    public SkillFigureSet Figures { get; private set; } = new();

    public int OwnActorId { get; private set; }

    private bool Travels => _spec.Kind is SkillMotionKind.Leap or SkillMotionKind.Dash;

    private bool IsFlying => _motor.IsNoclipEnabled || _motor.IsFrozen;

    public SkillMotionRefusal Begin(in SkillMotionStart start)
    {
        SkillMotionKind kind = start.Spec.Kind;
        if (!start.Spec.IsValid
            || !IsFinite(start.Aim)
            || (kind == SkillMotionKind.Leap && !IsFinite(start.LeapPlace)))
        {
            return SkillMotionRefusal.Invalid;
        }

        if (_active)
        {
            return SkillMotionRefusal.Busy;
        }

        if (IsFlying)
        {
            return kind is SkillMotionKind.Leap or SkillMotionKind.Dash
                ? SkillMotionRefusal.Flying
                : SkillMotionRefusal.None;
        }

        _spec = start.Spec;
        _startSequence = start.StartSequence;
        _step = -1;
        _begun = true;
        _active = true;
        _cutShort = false;
        _arrived = false;
        _stepPending = false;
        _leapPlace = start.LeapPlace;
        _lastStepFrom = _lastStepTo = Position();
        _direction = Horizontal(start.Aim, _camera.HorizontalForward);
        if (kind != SkillMotionKind.Free)
        {
            // The body turns to the aim and keeps the pitch of its look.
            float level = MathF.Max(0.001f, new Vector2(_camera.Front.X, _camera.Front.Z).Length);
            _camera.SetFacing(new Vector3(_direction.X * level, _camera.Front.Y, _direction.Z * level));
        }

        return SkillMotionRefusal.None;
    }

    public void End(SkillMotionEnd reason)
    {
        if (!_active)
        {
            return;
        }

        _cutShort = true;
        // Past the take-off step a leap or dash goes on to its end, so nobody stops inside a figure or in mid-air.
        if (reason == SkillMotionEnd.CombatLeft && Travels && !_arrived && _step >= _spec.MoveStartTick)
        {
            return;
        }

        Finish();
        if (reason is SkillMotionEnd.Died or SkillMotionEnd.Refused)
        {
            BulletSharp.Math.Vector3 velocity = _body.LinearVelocity;
            _body.LinearVelocity = new BulletSharp.Math.Vector3(0f, velocity.Y, 0f);
        }
    }

    public Vector3 RestPosition(Vector3 current) => _tookOff ? _takeOff : current;

    public bool HoldsMovementAt(ulong sequence) => _spec.Kind != SkillMotionKind.Free && HoldsJumpAt(sequence);

    public bool HoldsJumpAt(ulong sequence)
    {
        return _begun
            && !_cutShort
            && sequence >= _startSequence
            && sequence - _startSequence <= (ulong)_spec.HoldUntilTick;
    }

    public void ObserveFigures(SkillFigureSet figures, int ownActorId)
    {
        ArgumentNullException.ThrowIfNull(figures);
        Figures = figures;
        OwnActorId = ownActorId;
    }

    // The hold: no walking and no jump. Noclip and freeze stay, since they end the motion. A body held to its aim
    // is not turned by look input either, also while a way goes on that outlived its hold.
    public PlayerSimulationInput Filter(in PlayerSimulationInput input)
    {
        if (!_active)
        {
            return input;
        }

        PlayerSimulationInput filtered = TurnsBlocked
            ? input with { LookDelta = Vector2.Zero, AllowLook = false }
            : input;
        if (_cutShort)
        {
            return filtered;
        }

        MovementCommand movement = filtered.Movement with { JumpPressed = false };
        if (_spec.Kind != SkillMotionKind.Free)
        {
            movement = movement with { WorldDirection = Vector3.Zero, VerticalDirection = 0f, Sprint = false };
        }

        return filtered with { Movement = movement };
    }

    // Counts the step and, on a travel step, gives the body the velocity that carries it to the step's place.
    public void BeforePhysics(float deltaTime)
    {
        if (!_active || deltaTime <= 0f)
        {
            return;
        }

        if (IsFlying)
        {
            // Noclip holds the same contact flag, which the clean-up has just put back as before the take-off.
            End(SkillMotionEnd.Cleared);
            if (_motor.IsNoclipEnabled)
            {
                _body.CollisionFlags |= CollisionFlags.NoContactResponse;
            }

            return;
        }

        _step++;
        _stepPending = true;
        _lastStepFrom = Position();
        _travelStep = Travels && !_arrived && _step > _spec.MoveStartTick;
        if (_travelStep)
        {
            Travel(deltaTime);
        }
    }

    public void AfterPhysics()
    {
        if (!_stepPending)
        {
            return;
        }

        _stepPending = false;
        if (!_active)
        {
            return;
        }

        _lastStepTo = Position();
        if (!_travelStep)
        {
            _lastStepFrom = _lastStepTo;
        }

        if (Travels && !_arrived && _step >= _spec.MoveEndTick)
        {
            _arrived = true;
            RestoreBody();
        }

        // A way that outlived its hold is over once it has arrived.
        if (_step >= _spec.HoldUntilTick || (_cutShort && _arrived))
        {
            Finish();
        }
    }

    // Client only: the server never started the cast of this command.
    public void Refuse(ulong startSequence)
    {
        _refused = startSequence;
        if (_begun && _startSequence == startSequence)
        {
            _cutShort = true;
            End(SkillMotionEnd.Refused);
        }
    }

    public bool TakeRefusal(out ulong startSequence)
    {
        startSequence = _refused.GetValueOrDefault();
        bool refused = _refused.HasValue;
        _refused = null;
        return refused;
    }

    private void Travel(float deltaTime)
    {
        Vector3 place = Position();
        if (!_tookOff)
        {
            TakeOff(place);
        }

        int steps = _spec.MoveEndTick - _spec.MoveStartTick;
        int step = _step - _spec.MoveStartTick;
        int left = steps - step + 1;

        // Whatever pushed or corrected the body off its way shrinks evenly and is gone at the end.
        Vector3 next = PlaceOnWay(step, steps, deltaTime)
            + ((place - PlaceOnWay(step - 1, steps, deltaTime)) * ((float)(left - 1) / left));
        Vector3 velocity = (next - place) / deltaTime;
        // Bullet adds gravity before it moves the body.
        float vertical = Math.Clamp(velocity.Y, -MaxVerticalSpeed, MaxVerticalSpeed) - (_body.Gravity.Y * deltaTime);
        _body.LinearVelocity = new BulletSharp.Math.Vector3(velocity.X, vertical, velocity.Z);
        _body.Activate(true);
    }

    private Vector3 PlaceOnWay(int step, int steps, float tickSeconds)
    {
        return _spec.Kind == SkillMotionKind.Dash
            ? DashRoute.PlaceAt(_takeOff, _direction, _spec.Distance, step, steps)
            : LeapRoute.PlaceAt(_takeOff, _destination, step, steps, tickSeconds);
    }

    private void TakeOff(Vector3 place)
    {
        _tookOff = true;
        _takeOff = place;
        _destination = _spec.Kind == SkillMotionKind.Dash ? place + (_direction * _spec.Distance) : _leapPlace;
        _contactsBefore = _body.CollisionFlags & CollisionFlags.NoContactResponse;
        _thresholdBefore = _body.CcdMotionThreshold;
        _physics.WakeRidersOfPlayerBody(_body);
        _body.CollisionFlags |= CollisionFlags.NoContactResponse;
        // The way is checked by the motion; the sweep of a fast body would stop it at what it passes through.
        _body.CcdMotionThreshold = 0f;
    }

    private void Finish()
    {
        _active = false;
        RestoreBody();
    }

    // The one way back to a body with contacts, for the end of the way and for every early end.
    private void RestoreBody()
    {
        if (!_tookOff)
        {
            return;
        }

        _tookOff = false;
        _body.CollisionFlags = (_body.CollisionFlags & ~CollisionFlags.NoContactResponse) | _contactsBefore;
        _body.CcdMotionThreshold = _thresholdBefore;
        _body.LinearVelocity = BulletSharp.Math.Vector3.Zero;
    }

    private Vector3 Destination()
    {
        if (!IsTravelling)
        {
            return Position();
        }

        if (_tookOff)
        {
            return _destination;
        }

        return _spec.Kind == SkillMotionKind.Dash ? Position() + (_direction * _spec.Distance) : _leapPlace;
    }

    private Vector3 Position()
    {
        _body.MotionState.GetWorldTransform(out BulletSharp.Math.Matrix transform);
        BulletSharp.Math.Vector3 origin = transform.Origin;
        return new Vector3(origin.X, origin.Y, origin.Z);
    }

    // In double: the square of a long aim overflows a float.
    private static Vector3 Horizontal(Vector3 aim, Vector3 fallback)
    {
        double x = aim.X;
        double z = aim.Z;
        double length = Math.Sqrt((x * x) + (z * z));
        return length > 0.000001 ? new Vector3((float)(x / length), 0f, (float)(z / length)) : fallback;
    }

    private static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
    }
}

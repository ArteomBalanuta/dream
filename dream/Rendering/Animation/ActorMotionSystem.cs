using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// The source of every actor's pose. It keeps one record for each actor, pools them, and has HumanMotion
// solve those of the frame. Enemies are not posed here yet, so their figures keep the old drawing.
public sealed class ActorMotionSystem : IActorPoseSource, IEnemyPoseSource
{
    private readonly IHumanClips _clips;
    private readonly MoveClips _moves;
    private readonly Dictionary<ActorKey, HumanMotionState> _actors = [];
    private readonly Stack<HumanMotionState> _pool = new();
    private readonly List<ActorKey> _gone = [];
    private readonly ContactFeed _contacts = new();
    private int _frame;

    // The highest revision of a pooled pose: none is handed out again at or below it.
    private uint _retired;

    // The old figure poses nothing by this system, so it loads no clip: every actor stands in the rest pose.
    public ActorMotionSystem()
        : this(FigureSwitch.UseNew ? HumanClipLibrary.Shipped : new NoClips())
    {
    }

    // The clips of an animations folder, whichever figure is drawn.
    internal ActorMotionSystem(string animations, Action<string> log)
        : this(new HumanClipLibrary(Path.Combine(animations, "clips", "human"), log))
    {
    }

    internal ActorMotionSystem(IHumanClips clips)
    {
        _clips = clips;
        _moves = new MoveClips(clips);
    }

    internal ReadOnlySpan<FootContact> Contacts => _contacts.Contacts;

    public void Advance(ReadOnlySpan<ActorMotionInputs> actors, float seconds)
    {
        seconds = float.IsFinite(seconds) && seconds > 0f ? seconds : 0f;
        _frame++;
        _contacts.Clear();
        HeldPoses = 0;
        foreach (ref readonly ActorMotionInputs inputs in actors)
        {
            Solve(in inputs, seconds);
        }

        Retire(seconds);
    }

    public bool TryGet(ActorKey actor, [NotNullWhen(true)] out ActorPose? pose)
    {
        pose = _actors.TryGetValue(actor, out HumanMotionState? state) && state.Frame == _frame ? state.Pose : null;
        return pose is not null;
    }

    public int PendingClips => _clips.Pending;

    // The poses published again, unchanged, in the last advance.
    internal int HeldPoses { get; private set; }

    public ReadOnlySpan<EnemyPose> Enemies => default;

    private void Solve(in ActorMotionInputs inputs, float seconds)
    {
        bool known = _actors.TryGetValue(inputs.Actor, out HumanMotionState? state);
        if (known && state!.Frame == _frame)
        {
            return;
        }

        if (!Usable(in inputs))
        {
            // The last good pose is held, but never handed to another actor under the same key.
            if (known && string.Equals(state!.Identity, inputs.Identity, StringComparison.Ordinal))
            {
                Hold(state);
                state.Frame = _frame;
                state.Away = 0f;
            }

            return;
        }

        state ??= Take(inputs.Actor);
        state.Frame = _frame;
        state.Away = 0f;
        HumanMotion.Solve(state, in inputs, seconds);
        _contacts.Collect(state);
    }

    private HumanMotionState Take(ActorKey actor)
    {
        if (!_pool.TryPop(out HumanMotionState? state))
        {
            state = new HumanMotionState(_clips, actor, _moves);
        }

        state.Pose.Assign(actor);
        if (state.Pose.Revision <= _retired)
        {
            // In one step, however long ago the other record was retired.
            SetRevision(state.Pose, _retired + 1);
        }

        state.StartFresh();
        _actors.Add(actor, state);
        return state;
    }

    // Records of actors that were left out for long go back to the pool.
    private void Retire(float seconds)
    {
        foreach ((ActorKey actor, HumanMotionState state) in _actors)
        {
            if (state.Frame != _frame && (state.Away += seconds) > HumanMotion.LongestSeconds)
            {
                _gone.Add(actor);
            }
        }

        foreach (ActorKey actor in _gone)
        {
            _actors.Remove(actor, out HumanMotionState? state);
            _retired = Math.Max(_retired, state!.Pose.Revision);
            _pool.Push(state);
        }

        _gone.Clear();
    }

    // The same pose again, under a new revision.
    private void Hold(HumanMotionState state)
    {
        HeldPoses++;
        ActorPose pose = state.Pose;
        Matrix4 model = pose.ModelMatrix;
        ActorAnimationReport report = pose.Report;
        pose.Publish(in model, pose.HitFlash, pose.IsDead, pose.MainHandInLeft, in report);
    }

    // The pose is a contract: its revision has no setter for others.
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Revision")]
    private static extern void SetRevision(ActorPose pose, uint revision);

    // A cast that never was has an age of positive infinity, so that one is only checked for not being a number.
    private static bool Usable(in ActorMotionInputs inputs) =>
        Finite(inputs.Position)
        && Finite(inputs.Facing)
        && Finite(inputs.Velocity)
        && Finite(inputs.SkillDirection)
        && Finite(inputs.HitFrom)
        && float.IsFinite(inputs.AttackIntervalSeconds)
        && float.IsFinite(inputs.StrikeInSeconds)
        && !float.IsNaN(inputs.SkillAgeSeconds);

    private static bool Finite(Vector3 vector) =>
        float.IsFinite(vector.X) && float.IsFinite(vector.Y) && float.IsFinite(vector.Z);

    private sealed class NoClips : IHumanClips
    {
        public int Pending => 0;

        public int Find(string name) => -1;

        public string NameOf(int clip) => string.Empty;

        public float Length(int clip) => 0f;

        public float Speed(int clip) => 0f;

        public float Direction(int clip) => 0f;

        public float Landing(int clip) => 0f;

        public float StanceShare(int clip) => 1f;

        public bool LegsLed(int clip) => false;

        public bool Loops(int clip) => false;

        public bool InContact(int clip, int foot, float phase) => true;

        public void Sample(int clip, float seconds, Span<Quaternion> turns, out Vector3 pelvis)
        {
            turns.Fill(Quaternion.Identity);
            pelvis = Vector3.Zero;
        }
    }
}

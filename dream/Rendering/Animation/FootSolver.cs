using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// Stage 9 of a frame: the feet. A planted foot keeps its place and its yaw in the world, whatever happens to clips,
// weights or facing. What separates a foot from its clip goes away only while the foot is in the air. The feet follow
// the newest clip alone and are never cross-faded. The rules are those of the movement prototype (motion.md 5, stage 9).
internal static class FootSolver
{
    // Rig units in one world unit: the distances below are written as the figure's own metres.
    private const float Metre = HumanFigure.RestHeight / HumanFigure.TargetWorldHeight;

    // 1/60 s: what the rules state for each frame is meant for these.
    private const float Frame = 1f / 60f;

    // A foot pitched further up than this stands on its heel, else on its ball.
    private const float HeelPitch = -.25f * MathF.PI / 180f;

    // The share of the time to the next contact after which a foot in the air is on its clip's way again.
    private const float SettleShare = .86f;

    private const float MostHurry = 3f;

    // A foot in the air turns to another clip's way at most this fast, and its toes straighten at most this fast:
    // under the 12 degrees a frame that a change may add.
    private const float FastestSpin = 570f * MathF.PI / 180f;
    private const float FastestToe = 660f * MathF.PI / 180f;

    // The least time of a lift in a gait, and of the way to another gait's place: a swing that has less left lands
    // later, for a shorter time would whip the knee.
    private const float LeastLiftSeconds = .12f, RedirectSeconds = .2f, RedirectStandSeconds = .18f;
    private const float FastestHang = .45f * Metre;

    // A foot in the air when the body stops comes down when it has turned, or it would stand turned away.
    private const float LongestStop = .28f;

    // Steps on the spot.
    private const float TurnStepSeconds = .17f, StepSeconds = .20f, ForcedStepSeconds = .13f;
    private const float FarTurn = 38f * MathF.PI / 180f, NearTurn = 9f * MathF.PI / 180f, MostTurn = 60f * MathF.PI / 180f;
    private const float FarPlace = .055f * Metre, NearPlace = .014f * Metre;
    private const float StepHeight = .038f * Metre, ForcedHeight = .03f * Metre;
    private const float FastestPivot = 14f * MathF.PI / 180f / Frame;
    private const float QuietTurn = 1.2f * MathF.PI / 180f / Frame;
    private const float SlowEnough = .5f;

    // In which the feet of a falling body come to the place of its landing.
    private const float LandSeconds = .06f;

    // Clearance of a foot sent to another place.
    private const float Clearance = .045f * Metre, ClearanceStep = .012f * Metre / Frame, TravelClearance = .01f * Metre;

    // Out of reach.
    private const float LongestDrop = .055f * Metre, DropDown = .014f * Metre / Frame, DropUp = .30f * Metre;
    private const float HeelStep = 8f * MathF.PI / 180f / Frame, HighestHeel = 60f * MathF.PI / 180f;
    private const float ShortBy = .012f * Metre;

    // The highest the hips stay above those of a landing.
    private const float HighestKneel = .08f * Metre;
    private const int KneelSteps = 12;

    // A swinging thigh that spreads comes no nearer than this to where a skirt hangs on the hips, and gives way from a
    // little before: the cloth is pinned there and cannot. In the strafes of the shipped clips the pin is then up to
    // .0539 inside the thigh, and ShippedClothTests allow .055: there is no room left to take.
    private const float SkirtRoom = .088f, SkirtGives = .012f;

    // The legs are kept from stretching further than this share, or than the clip stretches them.
    private const float SoftReach = .986f, MostReach = .99f;

    // The hips trail a turn and lean over the foot that carries.
    private const float LagShare = .6f, MostLag = 26f * MathF.PI / 180f, LagSeconds = .045f;
    private const float ShiftSeconds = .07f, MostShift = .07f * Metre;

    // The knee points between its foot and where the clip has it; to a new clip's way it turns in this time.
    private const float KneeShare = .4f, KneeSeconds = .045f, KneeSpinSeconds = .3f;

    // A nearly straight knee turns far for a small way of the foot: what it bends beyond the clip's own movement in
    // one frame is held to this, and a foot in the air comes the rest of its way in the next.
    private const float FastestBend = 660f * MathF.PI / 180f;

    // For this long after a change of movement no joint of a leg turns faster than this beyond its own stride. A
    // turn on the spot is no change: there the planted foot holds.
    private const float GiveWaySeconds = .7f;
    private const float FastestJoint = 9.5f * MathF.PI / 180f / Frame;

    // The ground goes first: to stay out of it a joint may use up nearly all of the 12 degrees.
    private const float MostJoint = 11.2f * MathF.PI / 180f / Frame;

    // A jump of the speed by this, world units a second, is a change too: a late snapshot, no acceleration of a body.
    private const float SpeedJump = .7f;

    // The strides of the movement before count for this long after a change.
    private const float FormerSeconds = .5f;

    // At take-off the body leaves at once; hips and feet stay behind for a moment, so the legs push.
    // Out of a stand the hips stay longer, or no crouch is seen; out of a sprint the legs have no turn to spare for it.
    private const float PushOffSpeed = -4.9f * Metre, FeetOffSeconds = .12f;
    private const float StandingPushOff = .13f, SprintingPushOff = .10f, Sprinting = 4f;

    // Led feet, by clip_format.json's "legs: led": how far from the middle of its stance the body may go while a foot
    // stays, how far the foot may then be from its hip and from its spot, how fast a landing follows a new velocity
    // (within two ticks), and the height of the flight.
    private const float LedHalfWay = .19f * Metre, LedFromHip = .27f * Metre, LedFromSpot = .21f * Metre;
    private const float LedFollow = 1f / 128f;
    private const float LedHeight = .02f * Metre, LedRise = .10f, LedHighest = .10f * Metre;

    // The step at which the contacts of a led clip are looked through.
    private const float ContactStep = 1f / 120f;

    private static readonly float ToeHeight = HumanJoints.RestPositions[HumanJoints.IndexOf(HumanJoints.ToeL)].Y;

    // Where the clip has a foot in this frame, in the axes of FootState.
    private struct Target
    {
        public Vector3 Ankle;
        public Quaternion Turn;
        public float Toe;
        public float Yaw;
        public Vector3 Knee;

        // The longest the leg is stretched, and the length from which on the hips give way.
        public float Reach;
        public float SoftReach;
        public bool OnHeel;
        public Vector3 Pivot;
        public bool Stands;

        // Seconds until the foot lands again; of a gait only.
        public float ToContact;

        // Of the ankle, in the world.
        public Vector3 Speed;
    }

    public static void Apply(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        if (state.Now.Move == BodyMove.Rest)
        {
            Array.Clear(state.Feet);
            return;
        }

        // Places do not go along with the actor.
        foreach (ref FootState foot in state.Feet.AsSpan())
        {
            foot.Ankle -= Flat(state.Moved);
            foot.ClipAnkle -= Flat(state.Moved);
            foot.Lock -= Flat(state.Moved);
            foot.LedFrom -= Flat(state.Moved);
            foot.LedTo -= Flat(state.Moved);
        }

        Span<Target> targets = stackalloc Target[2];
        bool lands = Lands(state, in inputs);
        ReadTargets(state, seconds, targets, lands);
        int leads = LedClip(state, in inputs);
        for (int foot = 0; foot < 2; foot++)
        {
            if (leads >= 0 && Leads(state, leads, foot))
            {
                Lead(state, in inputs, seconds, foot, leads, ref targets[foot]);
            }
            else
            {
                Move(state, in inputs, seconds, foot, targets);
            }
        }

        CarryTheHips(state, targets, seconds);
        WriteLegs(state, targets, seconds);
    }

    // Targets ----------------------------------------------------------------------------------------

    private static void ReadTargets(HumanMotionState state, float seconds, Span<Target> targets, bool lands)
    {
        ref PoseSource now = ref state.Now;
        Quaternion facing = Rotations.AboutY(state.Yaw + now.Turn);
        Vector3 landing = Vector3.Zero;
        if (lands)
        {
            state.Clips.Sample(state.Moves.Land, 0f, state.Scratch, out landing);
        }

        for (int foot = 0; foot < 2; foot++)
        {
            targets[foot] = lands
                ? Read(state, state.Scratch, landing, facing, foot)
                : Read(state, state.Newest, state.NewestPelvis, facing, foot);
            ref Target target = ref targets[foot];
            (target.Stands, target.ToContact) = Contact(state, in now, foot);
        }

        ComeDown(state, targets, seconds);
        for (int foot = 0; foot < 2; foot++)
        {
            ref FootState own = ref state.Feet[foot];
            ref Target target = ref targets[foot];
            if (!own.Known)
            {
                own = new FootState { Ankle = target.Ankle, Turn = target.Turn, Toe = target.Toe, KneeAxis = target.Knee };
                Remember(ref own, in target);
            }
        }

        if (state.Changed && !state.Fresh)
        {
            // Where the new clip had the feet one frame ago: the differences start from there, without a jump in place
            // or speed.
            PoseSource before = now;
            before.Seconds = MathF.Max(now.Seconds - seconds, 0f);
            if (now.Move == BodyMove.Gait)
            {
                before.Phase = (now.Phase - (state.Step / state.Stride(in now)) + 1f) % 1f;
            }

            PoseBlender.Sample(state, in before, state.Scratch, out Vector3 pelvis);
            Quaternion facingBefore = Rotations.AboutY(state.Yaw - state.YawStep + now.Turn);
            for (int foot = 0; foot < 2; foot++)
            {
                Target earlier = Read(state, state.Scratch, pelvis, facingBefore, foot);
                earlier.Ankle.Y -= state.Airborne ? 0f : state.Hang;
                ref FootState own = ref state.Feet[foot];
                Remember(ref own, in earlier);
                own.ClipAnkle -= Flat(state.Moved);
                own.KneeSpin = new Settle(
                    Rotations.ToVector(Rotations.FromTo(Rotations.Rotate(Rotations.AboutY(own.KneeTurn), earlier.Knee), own.KneeAxis)),
                    Vector3.Zero, KneeSpinSeconds);
                own.KneeAge = 0f;
            }
        }

        for (int foot = 0; foot < 2; foot++)
        {
            ref FootState own = ref state.Feet[foot];
            if (lands && !own.Landing)
            {
                Remember(ref own, in targets[foot]);
                Aim(ref own, Vector3.Zero, LandSeconds, LandSeconds, LandSeconds, 0f);
                own.ChangeAge = 0f;
            }

            // Only a foot that had the time to come to where it lands stands there at once.
            own.Landed = own.Landing && !state.Airborne && own.SettleAge >= own.Place.Seconds;
            own.Landing = lands;
            targets[foot].Speed = seconds > 0f ? (targets[foot].Ankle - own.ClipAnkle) / seconds : Vector3.Zero;
        }
    }

    // A body that falls straight down has the ground near: its feet come to where it will stand, or they would still be
    // in the air when it is down.
    private static bool Lands(HumanMotionState state, in ActorMotionInputs inputs) =>
        state.Airborne && !state.Moving && inputs.Grounded && inputs.Velocity.Y < 0f && inputs.IsAlive && state.Moves.Land >= 0;

    // A clip whose standing foot hangs over the ground or sinks into it is brought to the ground.
    private static void ComeDown(HumanMotionState state, Span<Target> targets, float seconds)
    {
        float hang = float.PositiveInfinity;
        for (int foot = 0; foot < 2; foot++)
        {
            ref Target target = ref targets[foot];
            if (target.Stands)
            {
                hang = MathF.Min(hang, Leg.Both[foot].Lowest(target.Ankle, target.Turn, target.Toe));
            }
        }

        if (float.IsFinite(hang))
        {
            float most = state.Fresh ? float.PositiveInfinity : FastestHang * seconds;
            state.Hang += Math.Clamp(hang - state.Hang, -most, most);
        }

        for (int foot = 0; foot < 2 && !state.Airborne; foot++)
        {
            targets[foot].Ankle.Y -= state.Hang;
            targets[foot].Pivot.Y -= state.Hang;
        }
    }

    private static Target Read(HumanMotionState state, Quaternion[] turns, Vector3 pelvis, Quaternion facing, int foot)
    {
        Leg leg = Leg.Both[foot];
        leg.Read(turns, pelvis, out Vector3 hip, out Vector3 ankle, out Quaternion turn, out float toe, out Vector3 knee);
        Target target = new()
        {
            Ankle = Rotations.Rotate(facing, ankle),
            Turn = facing * turn,
            Toe = toe,
            Knee = Rotations.Rotate(facing, knee),
            Reach = MathF.Max((ankle - hip).Length, leg.Reach * MostReach),
            SoftReach = MathF.Max((ankle - hip).Length, leg.Reach * SoftReach),
        };
        target.Yaw = YawOf(target.Turn);
        target.OnHeel = PitchOf(target.Turn) < HeelPitch;
        target.Pivot = target.Ankle + Rotations.Rotate(target.Turn, target.OnHeel ? leg.Heel : leg.Ball);
        return target;
    }

    // Whether the clip has the foot standing, and the seconds until it does again.
    private static (bool Stands, float ToContact) Contact(HumanMotionState state, in PoseSource now, int foot)
    {
        if (state.Airborne)
        {
            return (false, 0f);
        }

        if (now.Move != BodyMove.Gait)
        {
            return (now.Clip < 0 || state.Clips.InContact(
                now.Clip, foot, state.Clips.Length(now.Clip) is var length and > 0f ? now.Seconds / length : 0f), 0f);
        }

        float phase = (now.Phase + (foot * .5f)) % 1f;
        float cycle = state.Stride(in now) / MathF.Max(state.Speed, .6f);
        return (phase <= state.StanceShare(in now), (1f - phase) * cycle);
    }

    private static void Remember(ref FootState own, in Target target)
    {
        own.ClipAnkle = target.Ankle;
        own.ClipTurn = target.Turn;
        own.ClipToe = target.Toe;
    }

    // One foot ---------------------------------------------------------------------------------------

    private static void Move(HumanMotionState state, in ActorMotionInputs inputs, float seconds, int foot, Span<Target> targets)
    {
        ref FootState own = ref state.Feet[foot];
        ref Target target = ref targets[foot];
        Leg leg = Leg.Both[foot];
        own.Age += seconds;
        if (own.Led)
        {
            // Back to the gait: the foot goes on from where it was led.
            own.Led = false;
            Remember(ref own, in target);
            if (!own.Planted || !target.Stands)
            {
                own.Planted = false;
                Aim(ref own, Vector3.Zero, StepSeconds, StepSeconds * .9f, StepSeconds * .9f, target.ToContact);
            }
        }

        if (!own.Known)
        {
            own.Known = true;
            own.Planted = target.Stands;
            own.Lock = target.Pivot;
            own.LockYaw = target.Yaw;
            own.OnHeel = target.OnHeel;
        }
        else
        {
            LiftOrAim(state, in inputs, foot, targets);
        }

        bool onGround = !state.Airborne;
        Vector3 before = own.Ankle;
        if (!own.Planted)
        {
            Swing(state, ref own, in target, leg, seconds, onGround);
        }

        if (own.Planted)
        {
            Stand(state, ref own, in target, leg, seconds);
        }

        own.Speed = seconds > 0f ? (own.Ankle - before) / seconds : Vector3.Zero;
        Remember(ref own, in target);
    }

    // Led feet ---------------------------------------------------------------------------------------

    // The clip of an action whose legs the velocity leads; -1 without one.
    private static int LedClip(HumanMotionState state, in ActorMotionInputs inputs) =>
        state.LegsClip >= 0 && inputs.IsAlive && !state.Airborne && state.Clips.LegsLed(state.LegsClip) ? state.LegsClip : -1;

    // A foot is led while it stands by the clip or still has a landing to come; after the last strike it is the gait's.
    private static bool Leads(HumanMotionState state, int clip, int foot) =>
        Stands(state.Clips, clip, foot, state.LegsSeconds)
        || NextLanding(state.Clips, clip, foot, state.LegsSeconds) >= 0f
        || (state.Feet[foot] is { Led: true, Planted: false } flying && flying.LedLandsAt >= state.LegsSeconds);

    private static void Lead(
        HumanMotionState state, in ActorMotionInputs inputs, float seconds, int foot, int clip, ref Target target)
    {
        IHumanClips clips = state.Clips;
        float time = state.LegsSeconds;
        ref FootState own = ref state.Feet[foot];
        Leg leg = Leg.Both[foot];
        Vector3 velocity = Flat(inputs.Velocity) * Metre;
        float speed = velocity.Length;
        Quaternion facing = Rotations.AboutY(state.Yaw);
        target = Sampled(state, clip, time, facing, foot);
        target.Stands = Stands(clips, clip, foot, time);

        // The middle of the stance that runs, and half of the time the body may pass over the foot.
        (float start, float end) = Stance(clips, clip, foot, time);
        float half = MathF.Min((end - start) / 2f, speed > 0f ? LedHalfWay / speed : float.PositiveInfinity);

        own.Age += seconds;
        bool wasLed = own.Led;
        own.Led = true;
        if (!own.Known)
        {
            own = new FootState
            {
                Known = true, Led = true, Planted = target.Stands, Ankle = target.Ankle, Turn = target.Turn, Toe = target.Toe,
                Lock = target.Pivot, LockYaw = target.Yaw, OnHeel = target.OnHeel, KneeAxis = target.Knee,
            };
            wasLed = true;
        }

        bool lifts = own.Planted
            ? !target.Stands
              || time - ((start + end) / 2f) > half
              || (own.Ankle - Rotations.Rotate(facing, leg.HipOf(state.Turns, state.Pelvis))).Xz.Length > LedFromHip
              || (own.Ankle - target.Ankle).Xz.Length > LedFromSpot
            : !wasLed;
        if (lifts)
        {
            float landing = NextLanding(clips, clip, foot, target.Stands ? end : time);
            own.Planted = false;
            own.Age = 0f;
            own.LedFrom = own.Ankle;
            own.LedYaw = YawOf(own.Turn);
            own.LedFlown = 0f;
            own.LedLandsAt = landing >= 0f ? landing : clips.Length(clip);
        }

        Vector3 before = own.Ankle;
        if (own.Planted)
        {
            Stand(state, ref own, in target, leg, seconds);
        }
        else
        {
            float left = MathF.Max(own.LedLandsAt - time, 0f);
            Vector3 spot = Sampled(state, clip, own.LedLandsAt, facing, foot).Ankle;
            (float landStart, float landEnd) = Stance(clips, clip, foot, own.LedLandsAt);
            float ahead = MathF.Min((landEnd - landStart) / 2f, speed > 0f ? LedHalfWay / speed : 0f);
            Vector3 goal = (velocity * (left + ahead)) + spot;
            own.LedTo = own.LedFlown == 0f ? goal : Vector3.Lerp(own.LedTo, goal, Rotations.Follow(seconds, LedFollow));
            own.LedFlown += seconds;
            float way = left <= 0f ? 1f : own.LedFlown / (own.LedFlown + left);
            float smooth = way * way * way * ((way * ((6f * way) - 15f)) + 10f);
            Vector3 ankle = Vector3.Lerp(own.LedFrom, own.LedTo, smooth);
            float height = MathF.Min(LedHighest, LedHeight + (LedRise * Flat(own.LedTo - own.LedFrom).Length));
            ankle.Y += height * MathF.Sin(MathF.PI * way);
            Quaternion turn = Rotations.AboutY(Rotations.Wrap(own.LedYaw - target.Yaw) * (1f - smooth)) * target.Turn;
            ankle.Y += MathF.Max(0f, -leg.Lowest(ankle, turn, target.Toe));
            (own.Ankle, own.Turn, own.Toe) = (ankle, turn, target.Toe);
            if (left <= 0f)
            {
                own.Planted = true;
                own.Age = 0f;
                own.OnHeel = PitchOf(turn) < HeelPitch;
                own.Lock = ankle + Rotations.Rotate(turn, own.OnHeel ? leg.Heel : leg.Ball);
                own.LockYaw = YawOf(turn);
                own.Spin = default;
            }
        }

        own.Speed = seconds > 0f ? (own.Ankle - before) / seconds : Vector3.Zero;
        Remember(ref own, in target);
    }

    // Where a led clip has a foot at a time.
    private static Target Sampled(HumanMotionState state, int clip, float time, Quaternion facing, int foot)
    {
        state.Clips.Sample(clip, time, state.Scratch, out Vector3 pelvis);
        Target target = Read(state, state.Scratch, pelvis, facing, foot);
        target.Ankle.Y -= state.Hang;
        target.Pivot.Y -= state.Hang;
        return target;
    }

    private static bool Stands(IHumanClips clips, int clip, int foot, float time) =>
        clips.InContact(clip, foot, clips.Length(clip) is var length and > 0f ? Math.Clamp(time / length, 0f, 1f) : 0f);

    // The stance that runs at a time, or the moment itself when the foot does not stand.
    private static (float Start, float End) Stance(IHumanClips clips, int clip, int foot, float time)
    {
        float start = time, end = time;
        while (start - ContactStep >= 0f && Stands(clips, clip, foot, start - ContactStep))
        {
            start -= ContactStep;
        }

        while (end + ContactStep <= clips.Length(clip) && Stands(clips, clip, foot, end + ContactStep))
        {
            end += ContactStep;
        }

        return (start, end);
    }

    // The next time after this one at which the foot comes to stand; -1 when the clip has none left.
    private static float NextLanding(IHumanClips clips, int clip, int foot, float time)
    {
        bool stood = Stands(clips, clip, foot, time);
        for (float later = time + ContactStep; later <= clips.Length(clip); later += ContactStep)
        {
            bool stands = Stands(clips, clip, foot, later);
            if (stands && !stood)
            {
                return later;
            }

            stood = stands;
        }

        return -1f;
    }

    // Lifts a planted foot when its time has come, and sends one in the air to a new clip's way.
    private static void LiftOrAim(HumanMotionState state, in ActorMotionInputs inputs, int foot, Span<Target> targets)
    {
        ref FootState own = ref state.Feet[foot];
        ref Target target = ref targets[foot];
        ref PoseSource now = ref state.Now;
        bool gait = now.Move == BodyMove.Gait;
        Vector3 apart = own.Speed - target.Speed;
        if (state.Airborne)
        {
            apart.Y -= state.Changed ? inputs.Velocity.Y * Metre : 0f;
        }

        if (own.Planted)
        {
            float settle = 0f;
            own.Arch = 0f;
            if (!target.Stands)
            {
                settle = gait ? Math.Clamp(target.ToContact * SettleShare, LeastLiftSeconds, .40f) : FeetOffSeconds;
            }
            else if (now.Move is BodyMove.Idle or BodyMove.Land)
            {
                settle = StepOnTheSpot(state, foot, targets);
            }

            ref FootState other = ref state.Feet[1 - foot];
            if (settle == 0f && own.Short > ShortBy && inputs.IsAlive && (gait || other.Planted))
            {
                settle = ForcedStepSeconds;
                own.Arch = ForcedHeight;
            }

            if (settle > 0f)
            {
                own.Planted = false;
                own.Age = 0f;
                Vector3 speed = gait && !state.Changed ? Vector3.Zero : Limited(apart, (state.Airborne ? 6f : 3f) * Metre);
                Aim(ref own, speed, settle, MathF.Min(settle, .18f), MathF.Min(settle, .12f), target.ToContact);
            }
            else if (state.Changed)
            {
                // It stays, and takes on the new clip's roll. A heel raised for reach is not part of the roll: it is
                // raised anew below.
                Quaternion shown = own.Turn * Rotations.AboutX(-own.HeelRise);
                Quaternion clip = Rotations.AboutY(Rotations.Wrap(own.LockYaw - YawOf(own.ClipTurn))) * own.ClipTurn;
                own.Spin = new Settle(Rotations.ToVector(shown * Rotations.Inverse(clip)), Vector3.Zero, .17f);
                own.SettleAge = 0f;
            }
        }
        else if (state.Changed)
        {
            float settle = state.Airborne ? FeetOffSeconds
                : gait && !target.Stands ? Math.Clamp(target.ToContact * SettleShare, RedirectSeconds, .35f)
                : gait ? RedirectStandSeconds
                : now.Move == BodyMove.Land ? (own.Landed ? LandSeconds / 2f : .10f)
                : Math.Clamp(SpinSeconds(in own), .19f, LongestStop);
            Vector3 speed = Limited(apart, 6f * Metre) * (gait || state.Airborne ? 1f : .6f);
            Aim(ref own, speed, settle, settle * .9f, settle * .9f, target.ToContact);
            own.Arch = 0f;
        }
    }

    private static void Aim(ref FootState own, Vector3 speed, float place, float spin, float toe, float toContact)
    {
        own.Place = new Settle(own.Ankle - own.ClipAnkle, speed, place);
        Vector3 turn = Rotations.ToVector(own.Turn * Rotations.Inverse(own.ClipTurn));
        own.Spin = new Settle(turn, Vector3.Zero, MathF.Max(spin, SpinSeconds(in own)));
        float bent = own.Toe - own.ClipToe;
        own.ToeTurn = new Settle(new Vector3(bent, 0f, 0f), Vector3.Zero, MathF.Max(toe, 1.875f * MathF.Abs(bent) / FastestToe));
        own.SettleAge = 0f;
        own.Slack = place / MathF.Max(toContact * SettleShare, Frame);
    }

    // Seconds that a foot needs to turn to its clip: the quintic turns 1.875 times as fast at its middle as on average.
    private static float SpinSeconds(in FootState own) =>
        1.875f * Rotations.ToVector(own.Turn * Rotations.Inverse(own.ClipTurn)).Length / FastestSpin;

    // Seconds of a step that brings this foot under the body again; 0 while it stands well enough.
    private static float StepOnTheSpot(HumanMotionState state, int foot, Span<Target> targets)
    {
        ref FootState own = ref state.Feet[foot];
        ref FootState other = ref state.Feet[1 - foot];
        if (!other.Planted || state.Speed >= SlowEnough)
        {
            return 0f;
        }

        (float turn, float place) = Off(in own, in targets[foot]);
        (float otherTurn, float otherPlace) = Off(in other, in targets[1 - foot]);
        bool far = turn > FarTurn || place > FarPlace;
        bool quiet = MathF.Abs(state.YawStep) * Rate(state) < QuietTurn && state.Now.Age > .05f;
        bool near = quiet && (turn > NearTurn || place > NearPlace);
        bool worse = Badness(turn, place) >= Badness(otherTurn, otherPlace) - 1e-6f;
        if (!(far || near) || !(worse || other.Age < .12f))
        {
            return 0f;
        }

        float degrees = Rotations.Degrees(turn);
        bool turns = far && degrees > 30f;
        own.Arch = StepHeight * MathF.Min(1f, .35f + (place / (.12f * Metre)) + (degrees / 60f));
        if (turns && !IsPlaying(state, state.Moves.TurnLeft) && !IsPlaying(state, state.Moves.TurnRight))
        {
            bool left = Rotations.Wrap(targets[foot].Yaw - own.LockYaw) > 0f;
            state.Play(left ? state.Moves.TurnLeft : state.Moves.TurnRight, MathF.Min(1f, degrees / 60f));
        }

        return turns ? TurnStepSeconds : StepSeconds;
    }

    private static bool IsPlaying(HumanMotionState state, int clip)
    {
        foreach (ref readonly OverlayRun run in state.Overlays.AsSpan())
        {
            if (run.Active && run.Clip == clip)
            {
                return true;
            }
        }

        return false;
    }

    private static (float Turn, float Place) Off(in FootState own, in Target target) => (
        MathF.Abs(Rotations.Wrap(own.LockYaw - target.Yaw)),
        own.OnHeel == target.OnHeel ? Flat(own.Lock - target.Pivot).Length : 0f);

    // A degree weighs as much as two millimetres.
    private static float Badness(float turn, float place) => Rotations.Degrees(turn) + (place / Metre * 500f);

    private static void Swing(HumanMotionState state, ref FootState own, in Target target, Leg leg, float seconds, bool onGround)
    {
        own.SettleAge += seconds * Hurry(state, in own, in target, seconds);
        Vector3 ankle = target.Ankle + own.Place.At(own.SettleAge);
        Quaternion turn = Rotations.FromVector(own.Spin.At(own.SettleAge)) * target.Turn;
        float toe = target.Toe + own.ToeTurn.At(own.SettleAge).X;
        if (own.Arch > 0f)
        {
            float way = MathF.Min(1f, own.SettleAge / own.Place.Seconds);
            ankle.Y += own.Arch * MathF.Pow(MathF.Max(0f, MathF.Sin(MathF.PI * way)), 1.3f);
        }

        if ((state.Changed && !state.Fresh) || own.Place.Start.Length > .015f * Metre)
        {
            own.Sent = true;
        }

        bool dead = state.Now.Move == BodyMove.Death;
        if (onGround && own.Sent && !dead)
        {
            // A foot that was sent elsewhere clears the ground on its way: higher the faster it travels, up from the
            // push and down to the landing.
            float toContact = state.Now.Move != BodyMove.Gait ? own.Place.Seconds - own.SettleAge
                : target.Stands ? own.Place.Seconds - own.SettleAge
                : target.ToContact;
            float pace = seconds > 0f ? Flat(ankle - own.Ankle).Length / seconds : 0f;
            own.Pace += (pace - own.Pace) * Rotations.Follow(seconds, .024f);
            float clear = MathF.Min(
                MathF.Min(Clearance, .016f * own.Pace), Metre * MathF.Min(.9f * own.SettleAge, SetDown(toContact)));

            // One that still travels is not there yet, however near the contact is: it does not skim the ground. One that
            // has arrived comes down with its clip.
            if (own.SettleAge < own.Place.Seconds)
            {
                clear = MathF.Max(clear, MathF.Min(TravelClearance, .004f * own.Pace));
            }

            own.Clearance = Math.Clamp(clear, own.Clearance - (ClearanceStep * seconds), own.Clearance + (ClearanceStep * seconds));
            ankle.Y += MathF.Max(0f, own.Clearance - leg.Lowest(ankle, turn, toe));
        }

        if (onGround)
        {
            ankle.Y += MathF.Max(0f, -leg.Lowest(ankle, turn, toe));
            bool settled = own.SettleAge >= own.Place.Seconds - 1e-6f;
            bool touches = own.SettleAge > .03f && own.Arch == 0f && ankle.Y <= own.Ankle.Y + 1e-4f
                && leg.Lowest(ankle, turn, toe) < .0015f * Metre;
            if (target.Stands && (settled || touches))
            {
                own.Planted = true;
                own.Age = 0f;
                own.OnHeel = PitchOf(turn) < HeelPitch;
                own.Lock = ankle + Rotations.Rotate(turn, own.OnHeel ? leg.Heel : leg.Ball);
                own.LockYaw = YawOf(turn);
                Quaternion clip = Rotations.AboutY(Rotations.Wrap(own.LockYaw - target.Yaw)) * target.Turn;
                own.Spin = new Settle(Rotations.ToVector(turn * Rotations.Inverse(clip)), Vector3.Zero, .08f);
                own.SettleAge = 0f;
                own.Sent = false;
                own.Clearance = own.Pace = own.Arch = 0f;
            }
        }

        (own.Ankle, own.Turn, own.Toe) = (ankle, turn, toe);
    }

    // How high a foot may still be this long before it lands, in metres: it comes down gently.
    private static float SetDown(float toContact)
    {
        float time = MathF.Max(toContact, 0f);
        return .55f * time * (time / (time + .03f));
    }

    // A body that speeds up brings the contact nearer than it was at lift-off: the foot finds its way the sooner.
    private static float Hurry(HumanMotionState state, in FootState own, in Target target, float seconds)
    {
        float left = own.Place.Seconds - own.SettleAge;
        return state.Now.Move != BodyMove.Gait || target.Stands || left <= 0f
            ? 1f
            : Math.Clamp(left / MathF.Max(target.ToContact * SettleShare, Frame) / MathF.Max(own.Slack, 1f), 1f, MostHurry);
    }

    private static void Stand(HumanMotionState state, ref FootState own, in Target target, Leg leg, float seconds)
    {
        float off = Rotations.Wrap(own.LockYaw - target.Yaw);
        if (state.Now.Move is BodyMove.Idle or BodyMove.Land && MathF.Abs(off) > MostTurn)
        {
            // Past this the foot pivots on its ball, over some frames when the body turned at once.
            off -= MathF.CopySign(MathF.Min(MathF.Abs(off) - MostTurn, FastestPivot * seconds), off);
            own.LockYaw = target.Yaw + off;
        }

        own.SettleAge += seconds;
        Quaternion turn = Rotations.AboutY(off) * target.Turn;
        if (own.SettleAge < own.Spin.Seconds)
        {
            turn = Rotations.FromVector(own.Spin.At(own.SettleAge)) * turn;
        }

        // It rolls over heel and ball as it is shown; where it changes over, the new point stands from now on.
        float pitch = PitchOf(turn);
        bool onHeel = pitch < HeelPitch;
        if (onHeel != own.OnHeel)
        {
            own.Lock = own.Ankle + Rotations.Rotate(own.Turn, onHeel ? leg.Heel : leg.Ball);
            own.OnHeel = onHeel;
        }

        Vector3 ankle = Flat(own.Lock) - Rotations.Rotate(turn, onHeel ? leg.Heel : leg.Ball);
        ankle.Y += onHeel ? 0f : ToeHeight;
        float toe = -MathF.Max(pitch, 0f);
        if (own.Age < .1f)
        {
            float most = Rotations.Radians(14f) / Frame * seconds;
            toe = own.Toe + Math.Clamp(toe - own.Toe, -most, most);
        }

        ankle.Y += MathF.Max(0f, -leg.Lowest(ankle, turn, toe));
        (own.Ankle, own.Turn, own.Toe) = (ankle, turn, toe);
    }

    // Hips -------------------------------------------------------------------------------------------

    private static void CarryTheHips(HumanMotionState state, Span<Target> targets, float seconds)
    {
        FootState[] feet = state.Feet;
        bool stands = state.Now.Move is BodyMove.Idle or BodyMove.Land;
        float lag = !stands ? 0f : LagShare * .5f * (
            Rotations.Wrap(YawOf(feet[0].Turn) - targets[0].Yaw) + Rotations.Wrap(YawOf(feet[1].Turn) - targets[1].Yaw));
        state.PelvisLag += (Math.Clamp(lag, -MostLag, MostLag) - state.PelvisLag) * Rotations.Follow(seconds, LagSeconds);
        if (MathF.Abs(state.PelvisLag) > .001f)
        {
            Trunk.Turn(state,
            [
                Rotations.AboutY(state.PelvisLag), Rotations.AboutY(state.PelvisLag / 2f),
                Quaternion.Identity, Quaternion.Identity, Quaternion.Identity,
            ]);
        }

        state.Pelvis.Y -= state.Airborne ? 0f : state.Hang;
        Quaternion home = Rotations.AboutY(-state.Yaw);
        Vector3 shift = Vector3.Zero;
        if (stands && feet[0].Planted != feet[1].Planted)
        {
            Vector3 carries = Rotations.Rotate(home, feet[feet[0].Planted ? 0 : 1].Ankle) - state.Pelvis;
            shift = new Vector3(carries.X * .42f, 0f, carries.Z * .35f);
        }
        else if (stands)
        {
            shift = Rotations.Rotate(home, (feet[0].Ankle - targets[0].Ankle + feet[1].Ankle - targets[1].Ankle) * .5f) * .6f;
        }

        Vector2 wanted = new(Math.Clamp(shift.X, -MostShift, MostShift), Math.Clamp(shift.Z, -MostShift, MostShift));
        state.PelvisShift += (wanted - state.PelvisShift) * Rotations.Follow(seconds, ShiftSeconds);
        state.Pelvis += new Vector3(state.PelvisShift.X, 0f, state.PelvisShift.Y);

        if (state.Changed && state.Now.Move == BodyMove.Air && state.Now.Clip != state.Moves.Fall)
        {
            float speed = MathF.Max(state.Speed, feet[0].LastSpeed);
            float push = MathHelper.Lerp(StandingPushOff, SprintingPushOff, MathF.Min(speed / Sprinting, 1f));
            state.PushOff = new Settle(Vector3.Zero, new Vector3(0f, PushOffSpeed, 0f), push);
            state.PushOffAge = 0f;
        }

        state.PushOffAge += seconds;
        state.Pelvis += state.PushOff.At(state.PushOffAge);
        Drop(state, targets, home, seconds);

        // A death may begin higher than a crouched gait stands.
        if (state.Now.Move == BodyMove.Death)
        {
            state.Pelvis.Y = MathF.Min(state.Pelvis.Y, state.PelvisHeight);
        }

        state.PelvisHeight = state.Pelvis.Y;
    }

    // The pelvis gives way before a leg would have to stretch.
    private static void Drop(HumanMotionState state, Span<Target> targets, Quaternion home, float seconds)
    {
        float need = 0f;
        for (int foot = 0; foot < 2 && !state.Airborne; foot++)
        {
            Leg leg = Leg.Both[foot];
            Vector3 way = Rotations.Rotate(home, state.Feet[foot].Ankle) - leg.HipOf(state.Turns, state.Pelvis);
            float reach = targets[foot].SoftReach;
            if (way.LengthSquared > reach * reach)
            {
                need = MathF.Max(need, -way.Y - MathF.Sqrt(MathF.Max((reach * reach) - way.Xz.LengthSquared, .002f)));
            }
        }

        need = MathF.Min(need, LongestDrop);
        state.PelvisDrop = Math.Clamp(need, state.PelvisDrop - (DropUp * seconds), state.PelvisDrop + (DropDown * seconds));
        state.Pelvis.Y -= state.PelvisDrop;
    }

    // Legs -------------------------------------------------------------------------------------------

    // What a leg is asked for in this frame, in rig space.
    private struct Aimed
    {
        public Vector3 Ankle;
        public Quaternion Turn;
        public float Toe;
        public Vector3 Axis;
        public float Reach;

        // The bend of the knee is held between these.
        public float LeastBend;
        public float MostBend;

        // How far each joint may turn from where it was shown: gladly, and to stay out of the ground.
        public bool Limited;
        public Vector4 Gladly;
        public Vector4 Most;
    }

    // Both legs as far as their joints may turn, and never into the ground.
    private static void WriteLegs(HumanMotionState state, Span<Target> targets, float seconds)
    {
        Span<Aimed> legs = stackalloc Aimed[2];
        for (int foot = 0; foot < 2; foot++)
        {
            legs[foot] = AimLeg(state, in targets[foot], foot, seconds);
        }

        if (state.Now.Move == BodyMove.Land && Slides(state, legs))
        {
            KeepUp(state, legs);
        }

        // What neither leg can keep out of the ground, the hips do: they come down no faster than a knee bends. The dead
        // fall as they fall.
        for (int pass = 0; pass < 2; pass++)
        {
            float sunk = MathF.Max(WriteLeg(state, in legs[0], 0), WriteLeg(state, in legs[1], 1));
            if (state.Airborne || state.Now.Move == BodyMove.Death || sunk < 1e-4f)
            {
                break;
            }

            state.Pelvis.Y += sunk;
            state.PelvisDrop -= sunk;
            state.PelvisHeight = state.Pelvis.Y;
        }

        for (int foot = 0; foot < 2; foot++)
        {
            KeepLeg(state, in legs[foot], foot);
        }
    }

    // A body that lands sinks no faster than its knees bend over the feet that stand.
    private static void KeepUp(HumanMotionState state, Span<Aimed> legs)
    {
        float down = state.Pelvis.Y;
        for (int i = 1; i <= KneelSteps; i++)
        {
            state.Pelvis.Y = down + (HighestKneel * i / KneelSteps);
            if (!Slides(state, legs))
            {
                state.PelvisDrop -= state.Pelvis.Y - down;
                state.PelvisHeight = state.Pelvis.Y;
                return;
            }
        }

        state.Pelvis.Y = down;
    }

    // Whether a foot that stands cannot stay where it is.
    private static bool Slides(HumanMotionState state, Span<Aimed> legs)
    {
        bool slides = false;
        for (int foot = 0; foot < 2; foot++)
        {
            WriteLeg(state, in legs[foot], foot);
            slides |= state.Feet[foot] is { Planted: true, Held: true };
        }

        return slides;
    }

    private static Aimed AimLeg(HumanMotionState state, in Target target, int foot, float seconds)
    {
        ref FootState own = ref state.Feet[foot];
        Leg leg = Leg.Both[foot];
        Quaternion home = Rotations.AboutY(-state.Yaw);
        Vector3 hip = leg.HipOf(state.Turns, state.Pelvis), ankle = Rotations.Rotate(home, own.Ankle);
        Quaternion turn = home * own.Turn;
        bool stretched = (ankle - hip).Length > target.Reach + 1e-4f;
        if (own.Planted && !own.OnHeel && !state.Airborne && (stretched || own.HeelRise > 0f))
        {
            RaiseTheHeel(ref own, leg, hip, ref ankle, ref turn, target.Reach, seconds);
            own.Ankle = Rotations.Rotate(Rotations.Inverse(home), ankle);
            own.Turn = Rotations.Inverse(home) * turn;
        }
        else if (!own.Planted)
        {
            own.HeelRise = 0f;
        }

        own.Short = (ankle - hip).Length - target.Reach;
        float toFoot = KneeShare * Rotations.Wrap(YawOf(own.Turn) - target.Yaw);
        own.KneeTurn += (toFoot - own.KneeTurn) * Rotations.Follow(seconds, KneeSeconds);
        own.KneeAge += seconds;
        own.KneeAxis = Rotations.Rotate(
            Rotations.FromVector(own.KneeSpin.At(own.KneeAge)) * Rotations.AboutY(own.KneeTurn), target.Knee);
        Aimed aimed = new()
        {
            Ankle = ankle, Turn = turn, Toe = own.Toe, Axis = Rotations.Rotate(home, own.KneeAxis), Reach = target.Reach,
            MostBend = MathF.PI,
        };
        float clip = leg.Bend(state.Turns);
        if (own.Bent && !own.Planted && !state.Airborne)
        {
            float free = (FastestBend * seconds) + MathF.Abs(clip - own.ClipBend);
            (aimed.LeastBend, aimed.MostBend) = (MathF.Max(own.Bend - free, 0f), own.Bend + free);
        }

        FollowFormer(state, ref own, seconds);

        // A new speed changes the gait without beginning a new movement, and a leg held back has still to catch up.
        bool changes = state.Changed || MathF.Abs(state.Speed - state.LegSpeed) > .1f;
        own.ChangeAge = changes ? 0f : own.ChangeAge + seconds;
        if (own.Bent && !state.Fresh && (own.ChangeAge < GiveWaySeconds || own.Held))
        {
            Vector4 stride = Stride(state, leg, state.Now, state.Speed, seconds);
            if (own.FormerAge < FormerSeconds)
            {
                stride = Vector4.ComponentMax(stride, Stride(state, leg, own.Former, own.FormerSpeed, seconds));
            }

            aimed.Limited = true;
            aimed.Gladly = stride + new Vector4((own.Landing || state.Now.Move == BodyMove.Land ? MostJoint : FastestJoint) * seconds);
            aimed.Most = stride + new Vector4(MostJoint * seconds);
        }

        (own.ClipBend, own.Bent) = (clip, true);
        return aimed;
    }

    // At a change the movement before goes on by itself, unseen: its legs turned as fast as they did, and may still.
    private static void FollowFormer(HumanMotionState state, ref FootState own, float seconds)
    {
        if (!state.Fresh && (state.Changed || MathF.Abs(state.Speed - own.LastSpeed) > SpeedJump))
        {
            (own.Former, own.FormerSpeed, own.FormerAge) = (own.Last, own.LastSpeed, 0f);
        }

        own.FormerAge += seconds;
        if (own.Former.Move == BodyMove.Gait)
        {
            PoseSource gait = own.Former;
            (gait.Clip, gait.Faster, gait.Share) = state.Moves.Pair(gait.Sector, own.FormerSpeed);
            own.Former.Phase = (own.Former.Phase + (own.FormerSpeed * seconds / state.Stride(in gait))) % 1f;
        }

        (own.Last, own.LastSpeed) = (state.Now, state.Speed);
    }

    // How far the joints turn in this frame of a steady gait at this speed. While another speed or gait fades in, the
    // poses change faster than any stride, and that is not for the legs to follow.
    private static Vector4 Stride(HumanMotionState state, Leg leg, PoseSource gait, float speed, float seconds)
    {
        if (gait.Move != BodyMove.Gait)
        {
            return Vector4.Zero;
        }

        (gait.Clip, gait.Faster, gait.Share) = state.Moves.Pair(gait.Sector, speed);
        float step = speed * seconds / state.Stride(in gait);
        gait.Phase = (gait.Phase + (step / 2f)) % 1f;
        PoseBlender.Sample(state, in gait, state.Scratch, out _);
        LegTurns after = leg.Turns(state.Scratch);
        gait.Phase = (gait.Phase - (2f * step) + 1f) % 1f;
        PoseBlender.Sample(state, in gait, state.Scratch, out _);
        return Leg.Between(leg.Turns(state.Scratch), after) / 2f;
    }

    // Writes the joints of a leg; gives back how deep the sole is still in the ground.
    private static float WriteLeg(HumanMotionState state, in Aimed aimed, int foot)
    {
        ref FootState own = ref state.Feet[foot];
        Leg leg = Leg.Both[foot];
        leg.Write(
            state.Turns, state.Pelvis, aimed.Ankle, aimed.Turn, aimed.Toe, aimed.Axis, aimed.Reach, aimed.LeastBend, aimed.MostBend);

        // The ground goes first: a knee held back never puts the sole under it.
        if (aimed.MostBend < MathF.PI && Sunk(state, leg) > 0f)
        {
            leg.Write(state.Turns, state.Pelvis, aimed.Ankle, aimed.Turn, aimed.Toe, aimed.Axis, aimed.Reach);
        }

        KeepOffTheSkirt(state, in aimed, leg, own.Planted);

        // An ankle twists only so far. A foot that stands turns on with its leg, and then on its ball.
        Vector3 pivot = leg.Ball + leg.InnerBall;
        for (int i = 0; i < 3 && own.Planted && !own.OnHeel; i++)
        {
            leg.Read(state.Turns, state.Pelvis, out _, out _, out Quaternion turn, out _, out _);
            leg.Write(
                state.Turns, state.Pelvis, aimed.Ankle + Rotations.Rotate(aimed.Turn, pivot) - Rotations.Rotate(turn, pivot),
                aimed.Turn, aimed.Toe, aimed.Axis, aimed.Reach, aimed.LeastBend, aimed.MostBend);
        }

        own.Held = aimed.Limited && leg.Hold(state.Turns, own.Shown, aimed.Gladly);
        if (!own.Held)
        {
            return Sunk(state, leg);
        }

        float above = own.Planted ? 0f : MathF.Min(own.Clearance, TravelClearance);
        for (int i = 0; i < 4 && !state.Airborne && Sunk(state, leg) + above > 1e-4f; i++)
        {
            leg.Read(state.Turns, state.Pelvis, out _, out Vector3 ankle, out Quaternion turn, out float toe, out _);
            ankle.Y += above - leg.Lowest(ankle, turn, toe);
            leg.Write(state.Turns, state.Pelvis, ankle, turn, toe, aimed.Axis, aimed.Reach);
            leg.Hold(state.Turns, own.Shown, aimed.Most);
        }

        return Sunk(state, leg);
    }

    private static void KeepOffTheSkirt(HumanMotionState state, in Aimed aimed, Leg leg, bool planted)
    {
        float from = leg.FromSkirt(state.Turns);
        if (planted || state.Now.Move == BodyMove.Death || from >= SkirtRoom + SkirtGives)
        {
            return;
        }

        float wanted = SkirtRoom + (SkirtGives * MathF.Exp((from - SkirtRoom - SkirtGives) / SkirtGives));
        Vector3 ankle = aimed.Ankle;
        for (int i = 0; i < 4 && from < wanted - 1e-4f; i++)
        {
            ankle += leg.Inward(state.Turns) * (wanted - from);
            leg.Write(
                state.Turns, state.Pelvis, ankle, aimed.Turn, aimed.Toe, aimed.Axis, aimed.Reach, aimed.LeastBend, aimed.MostBend);
            from = leg.FromSkirt(state.Turns);
        }
    }

    // What was written is where the next frame goes on from. A leg that could not follow as fast as its foot asked
    // leaves the foot where it got to: a lock pulled too far lets go over some frames.
    private static void KeepLeg(HumanMotionState state, in Aimed aimed, int foot)
    {
        ref FootState own = ref state.Feet[foot];
        Leg leg = Leg.Both[foot];
        own.Shown = leg.Turns(state.Turns);
        own.Bend = leg.Bend(state.Turns);
        if (!own.Held)
        {
            return;
        }

        leg.Read(state.Turns, state.Pelvis, out _, out Vector3 ankle, out Quaternion turn, out float toe, out _);
        Quaternion facing = Rotations.AboutY(state.Yaw);
        (own.Ankle, own.Turn, own.Toe) = (Rotations.Rotate(facing, ankle), facing * turn, toe);
        if (own.Planted)
        {
            own.Lock = own.Ankle + Rotations.Rotate(own.Turn, own.OnHeel ? leg.Heel : leg.Ball);
            own.LockYaw = YawOf(own.Turn);
        }
    }

    // How deep the sole is in the ground; less than 0 above it.
    private static float Sunk(HumanMotionState state, Leg leg)
    {
        leg.Read(state.Turns, state.Pelvis, out _, out Vector3 ankle, out Quaternion foot, out float toe, out _);
        return -leg.Lowest(ankle, foot, toe);
    }

    // The heel comes up over the standing toes until the leg reaches, a little in each frame.
    private static void RaiseTheHeel(
        ref FootState own, Leg leg, Vector3 hip, ref Vector3 ankle, ref Quaternion turn, float reach, float seconds)
    {
        Vector3 toes = ankle + Rotations.Rotate(turn, leg.Ball);
        float low = 0f, high = HighestHeel;
        if ((ankle - hip).Length <= reach)
        {
            high = 0f;
        }

        for (int i = 0; i < 8 && high > 0f; i++)
        {
            float middle = (low + high) / 2f;
            Vector3 raised = toes - Rotations.Rotate(turn * Rotations.AboutX(middle), leg.Ball);
            (low, high) = (raised - hip).Length <= reach ? (low, middle) : (middle, high);
        }

        own.HeelRise = Math.Clamp(high, own.HeelRise - (HeelStep * seconds), own.HeelRise + (HeelStep * seconds));
        turn = (turn * Rotations.AboutX(own.HeelRise)).Normalized();
        ankle = toes - Rotations.Rotate(turn, leg.Ball);
        own.Toe -= own.HeelRise;
    }

    // Measures ---------------------------------------------------------------------------------------

    // The yaw by the foot's side axis, which holds at any pitch.
    private static float YawOf(Quaternion foot) => AxisYaw(Rotations.Rotate(foot, Vector3.UnitX));

    private static float AxisYaw(Vector3 side) => MathF.Atan2(-side.Z, side.X);

    // Radians the toes point down.
    private static float PitchOf(Quaternion foot) =>
        -MathF.Asin(Math.Clamp(Rotations.Rotate(foot, Vector3.UnitZ).Y, -1f, 1f));

    private static Vector3 Flat(Vector3 place) => new(place.X, 0f, place.Z);

    private static float Rate(HumanMotionState state) => state.Seconds > 0f ? 1f / state.Seconds : 0f;

    private static Vector3 Limited(Vector3 speed, float most) => new(
        Math.Clamp(speed.X, -most, most), Math.Clamp(speed.Y, -most, most), Math.Clamp(speed.Z, -most, most));
}

using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// Stage 2 of a frame: what the body does (death, air, landing, gait, idle, in this order), the fades between them
// and their clocks.
internal static class LocomotionSelector
{
    // Moving starts above the one speed and ends below the other, world units per second. The slowest walk the limits
    // name has .35.
    private const float StartSpeed = .35f;
    private const float EndSpeed = .21f;

    // How long a wanted movement outlasts a body below the end speed. A reversal passes through zero in about
    // .02 s; a body that stands longer is held by a wall, or by a key that moves nothing.
    private const float BridgeSeconds = .15f;

    // The most ground the stride follows, world units per second: a correction does not whirl the legs.
    public const float FastestStride = 6f;

    // Legs and arms take up a new speed with these lags; the arms come later.
    private const float LegLag = .08f;
    private const float ArmLag = .17f;

    // The edges between the sectors of travel lie at 45 and 135 degrees; the running one reaches further.
    private const float FrontEdge = 45f;
    private const float BackEdge = 135f;
    private const float Hysteresis = 5f;
    private const float SlowestTravel = .12f;

    // Rising faster than this is a jump, even while the ground is still near; falling slower is a contact.
    private const float TakeOffSpeed = 2f;
    private const float ContactSpeed = 1f;

    // A step down a stair is no fall, and a short hop no landing.
    private const float LeastFallSeconds = .06f;
    private const float LeastLandingSeconds = .2f;

    private const float FirstVariation = 8f;
    private const float LastVariation = 20f;

    // The figure turns with the pointer; slower than this, in radians a second, it counts as standing still.
    private const float CalmTurn = .5f;

    // Least part of the start and stop clips, the rest grows with the speed up to the sprint.
    private const float LeastPush = .35f;
    private const float FullPushSpeed = 4f;
    private const float ReversalPush = .55f;

    public static void Apply(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        MoveClips moves = state.Moves;
        moves.Refresh();
        state.Changed = false;
        FollowSpeed(state, in inputs, seconds);
        FollowAir(state, in inputs, seconds);
        AdvanceClocks(state, seconds);
        if (state.SourceCount == 0)
        {
            Begin(state, in inputs);
        }
        else if (!inputs.IsAlive)
        {
            if (state.Now.Move != BodyMove.Death && DeathClip(state, in inputs) is var clip and >= 0)
            {
                state.Start(Once(BodyMove.Death, clip), PoseBlender.DeathSeconds);
            }
            else if (state.Now.Move is not (BodyMove.Death or BodyMove.Idle))
            {
                StartIdle(state, PoseBlender.GaitToIdleSeconds);
            }
        }
        else if (state.Airborne)
        {
            GoOnInTheAir(state, in inputs);
        }
        else
        {
            GoOnOnTheGround(state, in inputs, seconds);
        }

        AdvanceStrides(state, seconds);
    }

    // Smooth weights for the push of a start or a stop.
    public static float PushOf(float speed) =>
        LeastPush + ((1f - LeastPush) * Math.Clamp(speed / FullPushSpeed, 0f, 1f));

    private static void FollowSpeed(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        state.SlowSeconds = state.Speed < EndSpeed ? state.SlowSeconds + seconds : 0f;
        bool bridged = inputs.MoveIntent && state.SlowSeconds < BridgeSeconds;
        state.Moving = inputs.IsAlive && state.Moves.HasGaits
            && (state.Moving ? bridged || state.Speed >= EndSpeed : state.Speed > StartSpeed);
        if (state.Fresh)
        {
            state.LegSpeed = state.ArmSpeed = state.Speed;
        }

        state.LegSpeed += (state.Speed - state.LegSpeed) * Rotations.Follow(seconds, LegLag);
        state.ArmSpeed += (state.Speed - state.ArmSpeed) * Rotations.Follow(seconds, ArmLag);
        state.RecentSpeed = MathF.Max(state.Speed, state.RecentSpeed - (9f * seconds));
    }

    // Airborne from leaving the ground until contact, so the top of a jump does not flicker.
    private static void FollowAir(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        bool rising = inputs.Velocity.Y > TakeOffSpeed;
        if (state.Airborne)
        {
            state.Airborne = rising || !inputs.Grounded || inputs.Velocity.Y < -ContactSpeed;
            state.AirSeconds += seconds;
            return;
        }

        state.AirSeconds = inputs.Grounded ? 0f : state.AirSeconds + seconds;
        state.Airborne = state.Moves.Fall >= 0 && (rising || (state.AirSeconds >= LeastFallSeconds));
    }

    private static void AdvanceClocks(HumanMotionState state, float seconds)
    {
        IHumanClips clips = state.Clips;
        for (int i = 0; i < state.SourceCount; i++)
        {
            ref PoseSource source = ref state.Sources[i];
            source.Age += seconds;
            if (source.Move is BodyMove.Gait or BodyMove.Held || source.Clip < 0)
            {
                continue;
            }

            source.Seconds += seconds;
            float length = clips.Length(source.Clip);
            if (source.Clip == state.Moves.TakeOff && source.Seconds >= length && state.Moves.Rise >= 0)
            {
                // The rise begins on the last pose of the push.
                source.Clip = state.Moves.Rise;
                source.Seconds -= length;
            }
            else if (clips.Loops(source.Clip))
            {
                source.Seconds %= length;
            }
            else
            {
                source.Seconds = MathF.Min(source.Seconds, length);
            }
        }
    }

    // The first frame: there at once, in the middle of what the body does.
    private static void Begin(HumanMotionState state, in ActorMotionInputs inputs)
    {
        state.Random = Seed(inputs.Identity, inputs.Actor.Id);
        state.VariationAfter = NextVariation(state);
        state.ActionSerials = Serials(in inputs);
        if (!inputs.IsAlive && DeathClip(state, in inputs) is var death and >= 0)
        {
            // Seen dead for the first time: it lies there.
            state.Start(Once(BodyMove.Death, death) with { Seconds = state.Clips.Length(death) }, 0f);
        }
        else if (inputs.IsAlive && state.Airborne)
        {
            state.Start(Once(BodyMove.Air, state.Moves.Fall), 0f);
        }
        else if (state.Moving)
        {
            StartGait(state, in inputs, 0f);
        }
        else
        {
            StartIdle(state, 0f);
        }
    }

    private static void GoOnInTheAir(HumanMotionState state, in ActorMotionInputs inputs)
    {
        ref PoseSource now = ref state.Now;
        bool rising = inputs.Velocity.Y > 0f;
        if (now.Move != BodyMove.Air)
        {
            bool jump = inputs.Velocity.Y > TakeOffSpeed && state.Moves.TakeOff >= 0;
            state.Start(
                Once(BodyMove.Air, jump ? state.Moves.TakeOff : state.Moves.Fall),
                jump ? PoseBlender.TakeOffSeconds : PoseBlender.FallSeconds);
        }
        else if (!rising && now.Clip != state.Moves.Fall)
        {
            state.Start(Once(BodyMove.Air, state.Moves.Fall), PoseBlender.FallSeconds);
        }
    }

    private static void GoOnOnTheGround(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        ref PoseSource now = ref state.Now;
        bool lands = now.Move == BodyMove.Air;
        bool hard = state.AirSeconds >= LeastLandingSeconds;
        if (lands && state.Moving)
        {
            StartGait(state, in inputs, PoseBlender.LandingRunSeconds, PoseBlender.LandingRunPhase);
            if (hard)
            {
                state.Play(state.Moves.LandOnTheRun, 1f);
            }
        }
        else if (lands && hard && state.Moves.Land >= 0)
        {
            state.Start(Once(BodyMove.Land, state.Moves.Land), PoseBlender.LandingSeconds);
        }
        else if (state.Moving && now.Move == BodyMove.Gait)
        {
            Redirect(state, in inputs);
        }
        else if (state.Moving)
        {
            StartGait(state, in inputs, PoseBlender.IdleToGaitSeconds);
            state.Play(state.Moves.Start, PushOf(state.Speed), state.TravelYaw, state.Moves.Stop, followsSpeed: true);
        }
        else if (now.Move == BodyMove.Gait)
        {
            StartIdle(state, PoseBlender.GaitToIdleSeconds);
            state.Play(state.Moves.Stop, PushOf(state.RecentSpeed), state.TravelYaw, state.Moves.Start);
        }
        else if (now.Move == BodyMove.Land
            ? now.Seconds >= state.Clips.Length(now.Clip)
            : now.Move != (state.Moves.Idle < 0 ? BodyMove.Rest : BodyMove.Idle))
        {
            StartIdle(state, PoseBlender.LandingOutSeconds);
        }
        else if (now.Move == BodyMove.Idle)
        {
            Idle(state, in inputs, seconds);
        }
    }

    // Now and then a variation, which any input ends.
    private static void Idle(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        ref PoseSource now = ref state.Now;
        int serials = Serials(in inputs);
        bool calm = serials == state.ActionSerials && MathF.Abs(state.YawStep) <= CalmTurn * seconds;
        state.ActionSerials = serials;
        state.CalmSeconds = calm ? state.CalmSeconds + seconds : 0f;
        if (now.Clip != state.Moves.Idle)
        {
            if (!calm || now.Seconds >= state.Clips.Length(now.Clip))
            {
                StartIdle(state, PoseBlender.GaitToIdleSeconds);
            }
        }
        else if (state.Moves.VariationCount > 0 && state.CalmSeconds >= state.VariationAfter)
        {
            int clip = state.Moves.Variation((int)(Next(state) % (uint)state.Moves.VariationCount));
            state.Start(Once(BodyMove.Idle, clip), PoseBlender.GaitToIdleSeconds);
            state.CalmSeconds = 0f;
            state.VariationAfter = NextVariation(state);
        }
    }

    private static void StartIdle(HumanMotionState state, float fade)
    {
        int idle = state.Moves.Idle;
        state.Start(Once(idle < 0 ? BodyMove.Rest : BodyMove.Idle, idle), fade);
        state.CalmSeconds = 0f;
    }

    // The phase is that of the clip, as clip_format.json has it, unless it is given from the landing.
    private static void StartGait(HumanMotionState state, in ActorMotionInputs inputs, float fade, float fromLanding = -1f)
    {
        float travel = Travel(state, in inputs);
        Sector sector = SectorOf(travel, null);
        PoseSource gait = Gait(state, sector, travel);
        gait.Phase = fromLanding >= 0f
            ? fromLanding
            : Fraction((travel is >= -BackEdge and <= -FrontEdge ? PoseBlender.IdleToGaitRightPhase : PoseBlender.IdleToGaitPhase)
                - state.Clips.Landing(gait.Clip));
        state.Start(in gait, fade);
    }

    // A new sector goes on in step; a turn back mirrors the stride, so that the feet already stand where the opposite
    // gait wants them.
    private static void Redirect(HumanMotionState state, in ActorMotionInputs inputs)
    {
        if (state.Speed < SlowestTravel)
        {
            return;
        }

        float before = Rotations.Degrees(Rotations.Wrap(state.TravelYaw - state.Yaw));
        float travel = Travel(state, in inputs);
        PoseSource now = state.Now;
        Sector sector = SectorOf(travel, now.Sector);
        if (MathF.Abs(MathF.IEEERemainder(travel - before, 360f)) > PoseBlender.ReversalDegrees)
        {
            PoseSource back = Gait(state, sector, travel) with { Phase = Fraction(state.StanceShare(in now) - now.Phase) };
            state.Start(in back, PoseBlender.ReversalSeconds);
            state.Play(state.Moves.Start, ReversalPush, state.TravelYaw);
        }
        else if (sector != now.Sector)
        {
            PoseSource next = Gait(state, sector, travel);
            next.Phase = now.Phase;
            float same = now.Turn + Rotations.Radians(
                MathF.IEEERemainder(state.Clips.Direction(now.Clip) - state.Clips.Direction(next.Clip), 360f));
            next.Turn = MathF.Abs(same) <= StrideTurn.Most ? same : next.Turn;
            state.Start(in next, PoseBlender.GaitSeconds);
        }
    }

    private static PoseSource Gait(HumanMotionState state, Sector sector, float travel)
    {
        (int slower, int faster, float share) = state.Moves.Pair(sector, state.LegSpeed);
        return new PoseSource
        {
            Move = BodyMove.Gait,
            Clip = slower,
            Faster = faster,
            Share = share,
            Sector = sector,
            Turn = StrideTurn.Wanted(Rotations.Radians(travel), Rotations.Radians(state.Clips.Direction(slower))),
        };
    }

    private static PoseSource Once(BodyMove move, int clip) => new() { Move = move, Clip = clip, Faster = clip };

    // Every gait in the fade goes on with the ground the figure covers, so the old one coasts along.
    private static void AdvanceStrides(HumanMotionState state, float seconds)
    {
        float due = state.Step + state.OwedStride;
        float way = MathF.Min(due, FastestStride * seconds);
        state.OwedStride = MathF.Min(due - way, HumanMotion.MostOwed);
        for (int i = 0; i < state.SourceCount; i++)
        {
            ref PoseSource gait = ref state.Sources[i];
            if (gait.Move == BodyMove.Gait)
            {
                (gait.Clip, gait.Faster, gait.Share) = state.Moves.Pair(gait.Sector, state.LegSpeed);
                gait.Phase = Fraction(gait.Phase + (way / state.Stride(in gait)));
            }
        }
    }

    // Degrees from the facing, positive to the left. Too slow a body keeps the last way.
    private static float Travel(HumanMotionState state, in ActorMotionInputs inputs)
    {
        if (state.Speed >= SlowestTravel)
        {
            state.TravelYaw = MathF.Atan2(inputs.Velocity.X, inputs.Velocity.Z);
        }

        return Rotations.Degrees(Rotations.Wrap(state.TravelYaw - state.Yaw));
    }

    private static Sector SectorOf(float travel, Sector? running)
    {
        float front = FrontEdge + (running is null ? 0f : running == Sector.Forward ? Hysteresis : -Hysteresis);
        float back = BackEdge - (running is null ? 0f : running == Sector.Back ? Hysteresis : -Hysteresis);
        return MathF.Abs(travel) <= front ? Sector.Forward
            : MathF.Abs(travel) >= back ? Sector.Back
            : travel > 0f ? Sector.Left
            : Sector.Right;
    }

    // Struck from the front it falls on its back.
    private static int DeathClip(HumanMotionState state, in ActorMotionInputs inputs)
    {
        Vector3 from = inputs.HitFrom.Xz.LengthSquared > 0f ? inputs.HitFrom : state.HitFrom;
        float ahead = (from.X * MathF.Sin(state.Yaw)) + (from.Z * MathF.Cos(state.Yaw));
        int clip = ahead < 0f ? state.Moves.DieFront : state.Moves.DieBack;
        return clip >= 0 ? clip : Math.Max(state.Moves.DieBack, state.Moves.DieFront);
    }

    private static int Serials(in ActorMotionInputs inputs) =>
        unchecked((inputs.AttackSerial * 31 * 31) + (inputs.SkillSerial * 31) + inputs.HitSerial);

    private static float Fraction(float phase) => phase - MathF.Floor(phase);

    private static float NextVariation(HumanMotionState state) =>
        FirstVariation + ((LastVariation - FirstVariation) * (Next(state) / (float)uint.MaxValue));

    // FNV-1a: the same actor idles alike in every process, two actors do not idle in step.
    private static uint Seed(string? identity, int id)
    {
        uint hash = 2166136261u ^ (uint)id;
        foreach (char letter in identity ?? string.Empty)
        {
            hash = (hash ^ letter) * 16777619u;
        }

        return hash | 1u;
    }

    private static uint Next(HumanMotionState state)
    {
        uint x = state.Random;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        return state.Random = x;
    }
}

using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// What the cloth of one actor is told in one frame.
internal readonly ref struct ClothFrame
{
    // The figure's, as drawn, radians.
    public required float Yaw { get; init; }

    // Rig units the actor went since the last frame, height included. A correction that carries the cloth along is
    // left out of it.
    public required Vector3 Moved { get; init; }

    // World units per second.
    public required Vector3 Velocity { get; init; }

    // Every joint in rig space.
    public required ReadOnlySpan<Quaternion> WorldTurns { get; init; }

    public required ReadOnlySpan<Vector3> WorldPlaces { get; init; }
}

// Cloaks, skirts and wings as chains of points that trail the body (motion.md 9). Steps have a fixed length, so the
// cloth moves alike at every frame rate; what is drawn lies between the last two of them and is then laid, link by
// link, round the body as it stands in this frame.
internal static class ClothSim
{
    private const float StepSeconds = 1f / 120f;
    private const int MostSteps = 8;
    private const int Rounds = 3;

    // The most turns a drawn link takes to get out of the body.
    private const int MostTurns = 16;

    // A link that the turns leave caught between two parts of the body looks round itself, in rings this many radians
    // apart and so many ways in each, and takes the first way that is this near to free.
    private const float RingStep = MathF.PI / 16f;
    private const int Ways = 12;
    private const float Free = .01f;

    // Rig units in one world unit.
    private const float RigPerWorld = HumanFigure.RestHeight / HumanFigure.TargetWorldHeight;

    private const float Gravity = 9.81f * RigPerWorld;

    // Each second: speed lost against the air and against the body, by the cloak and by the rest, and sideways against the
    // body. More than this and the cloth creeps back after a turn instead of swinging past its place; less, and the cloak
    // flies out at a start and slaps the back.
    private const float CloakAirDamping = 1.72f, AirDamping = 2.1f, SideDamping = 2f;
    private const float CloakBodyDamping = 3.2f, BodyDamping = 2.5f;

    // The wide cloak catches this much more while it hangs across the wind, and half of it where it flies at this speed
    // along it. So it trails at a walk and does not stand out like a board at a sprint.
    private const float CloakCatches = 2.2f, FliesAt = 4f;
    private const float SquareDrag = .11f / RigPerWorld;

    // The pull to the rest shape for each unit away from it.
    private const float Spring = 6f;

    // The share of the body's change of speed that reaches the cloth at once.
    private const float Carried = .4f;

    // The fastest a point moves against the body, rig units per second.
    private const float Fastest = 12f;

    // Neighbouring chains come no nearer than this share of their distance at rest.
    private const float Nearest = .55f;

    // Of the speed along what pushed it, the share a point loses in a step. Cloth rests on the back: from about .1
    // it stops short of its place after a turn instead of swinging past.
    private const float Friction = .06f;

    // Cloth on a body that keeps still sticks to it, or every breath would move it: the pull that it withstands, and the
    // seconds of quiet after which it begins to and until it does in full. Before that it swings freely.
    private const float Grip = 8f, GripFrom = 1f, GripOver = 1.5f;

    // The fastest a body that keeps still carries a pin, rig units per second. Breathing stays under a quarter of it.
    private const float QuietSpeed = .4f;

    // How much a push out of the body leans to the side of the body the chain hangs on.
    private const float Lean = .7f;

    private static readonly int Chest = HumanJoints.IndexOf(HumanJoints.Spine2);

    // The skirt's pins in front and behind go with the pelvis: their middle is the body's place.
    private static readonly int FrontPin = Array.IndexOf(ClothLayout.Joint, HumanJoints.IndexOf(HumanJoints.SkirtFront1));
    private static readonly int BackPin = Array.IndexOf(ClothLayout.Joint, HumanJoints.IndexOf(HumanJoints.SkirtBack1));

    // Writes the local turns of the cloth joints, and no others.
    public static void Advance(ClothState cloth, in ClothFrame frame, float seconds, Span<Quaternion> turns)
    {
        if (!float.IsFinite(frame.Yaw) || !float.IsFinite(seconds) || !Finite(frame.Moved) || !Finite(frame.Velocity))
        {
            if (cloth.Running)
            {
                Hold(cloth, turns);
            }

            return;
        }

        seconds = MathF.Max(seconds, 0f);
        Quaternion facing = Quaternion.FromAxisAngle(Vector3.UnitY, frame.Yaw);
        ReadBody(cloth, in frame, facing);
        if (cloth.Running)
        {
            Simulate(cloth, in frame, facing, seconds);
        }
        else
        {
            Hang(cloth, frame.Velocity, facing);
        }

        Write(cloth, in frame, facing, turns);
    }

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static void Hold(ClothState cloth, Span<Quaternion> turns)
    {
        for (int point = 0; point < ClothLayout.Count; point++)
        {
            if (ClothLayout.Joint[point] is var joint and >= 0)
            {
                turns[joint] = cloth.Written[point];
            }
        }
    }

    private static void ReadBody(ClothState cloth, in ClothFrame frame, Quaternion facing)
    {
        for (int point = 0; point < ClothLayout.Count; point++)
        {
            cloth.HomeNow[point] = Vector3.Transform(OnBody(in frame, ClothLayout.Body[point], ClothLayout.Rest[point]), facing);
        }

        for (int c = 0; c < ClothLayout.ColliderCount; c++)
        {
            HumanCollider collider = HumanJoints.Colliders[c];
            cloth.EndsNow[2 * c] = Vector3.Transform(OnBody(in frame, collider.Joint, collider.A), facing);
            cloth.EndsNow[(2 * c) + 1] = Vector3.Transform(OnBody(in frame, collider.Joint, collider.B), facing);
        }
    }

    // Where a joint takes a place given at rest, in rig space.
    private static Vector3 OnBody(in ClothFrame frame, int joint, Vector3 rest) =>
        frame.WorldPlaces[joint] + Vector3.Transform(rest - HumanJoints.RestPositions[joint], frame.WorldTurns[joint]);

    // The cloth hangs as the body has it, and goes with it. Where a bent leg is in its place it lies on that at once, or
    // the next frame would throw it off.
    private static void Hang(ClothState cloth, Vector3 velocity, Quaternion facing)
    {
        cloth.Running = true;
        cloth.Rest = 0f;
        cloth.BodySpeed = velocity * RigPerWorld;
        cloth.HomeNow.CopyTo(cloth.Home, 0);
        cloth.HomeNow.CopyTo(cloth.Places, 0);
        cloth.EndsNow.CopyTo(cloth.Ends, 0);
        Array.Fill(cloth.Speeds, cloth.BodySpeed);
        Array.Clear(cloth.Push);
        Fit(cloth, facing);
        for (int point = 0; point < ClothLayout.Count; point++)
        {
            cloth.Away[point] = cloth.AwayBefore[point] = cloth.Places[point] - cloth.Home[point];
        }
    }

    private static void Simulate(ClothState cloth, in ClothFrame frame, Quaternion facing, float seconds)
    {
        float passed = cloth.Rest + seconds;
        int steps = (int)(passed / StepSeconds);
        float kept = 1f;
        if (steps > MostSteps)
        {
            // The time beyond is dropped, and the body takes the cloth along over the way it went in it.
            steps = MostSteps;
            kept = MostSteps * StepSeconds / passed;
            passed = MostSteps * StepSeconds;
        }

        // Places stay in the world while the actor goes on.
        Vector3 moved = frame.Moved * kept;
        Shift(cloth.Places, moved);
        Shift(cloth.Home, moved);
        Shift(cloth.Ends, moved);
        cloth.Rest = passed;
        if (steps == 0)
        {
            return;
        }

        Vector3 side = Vector3.Transform(Vector3.Transform(Vector3.UnitX, frame.WorldTurns[Chest]), facing);
        side.Y = 0f;
        side = side.LengthSquared > 1e-6f ? side.Normalized() : Vector3.UnitX;
        Vector3 bodySpeed = (BodyOf(cloth.HomeNow) - BodyOf(cloth.Home)) / passed;
        Span<Vector3> homeBefore = stackalloc Vector3[ClothLayout.Count];
        for (int i = 0; i < steps; i++)
        {
            cloth.Home.CopyTo(homeBefore);
            float part = StepSeconds / cloth.Rest;
            Approach(cloth.Home, cloth.HomeNow, part);
            Approach(cloth.Ends, cloth.EndsNow, part);
            cloth.Quiet = KeepsStill(cloth, homeBefore) ? cloth.Quiet + StepSeconds : 0f;
            Step(cloth, bodySpeed, side, facing, homeBefore);
            cloth.Rest = MathF.Max(cloth.Rest - StepSeconds, 1e-6f);
        }
    }

    private static bool KeepsStill(ClothState cloth, ReadOnlySpan<Vector3> homeBefore)
    {
        for (int point = 0; point < ClothLayout.Count; point++)
        {
            if (ClothLayout.Above[point] < 0 && (cloth.Home[point] - homeBefore[point]).Length > QuietSpeed * StepSeconds)
            {
                return false;
            }
        }

        return true;
    }

    private static Vector3 BodyOf(Vector3[] home) => (home[FrontPin] + home[BackPin]) * .5f;

    private static void Shift(Vector3[] places, Vector3 moved)
    {
        for (int i = 0; i < places.Length; i++)
        {
            places[i] -= moved;
        }
    }

    private static void Approach(Vector3[] places, Vector3[] now, float part)
    {
        for (int i = 0; i < places.Length; i++)
        {
            places[i] = Vector3.Lerp(places[i], now[i], part);
        }
    }

    private static void Step(
        ClothState cloth, Vector3 bodySpeed, Vector3 side, Quaternion facing, ReadOnlySpan<Vector3> homeBefore)
    {
        Vector3 jolt = (bodySpeed - cloth.BodySpeed) * Carried;
        cloth.BodySpeed = bodySpeed;
        cloth.Places.CopyTo(cloth.Before, 0);
        Array.Clear(cloth.Push);
        for (int point = 0; point < ClothLayout.Count; point++)
        {
            if (ClothLayout.Above[point] < 0)
            {
                cloth.Places[point] = cloth.Home[point];
                continue;
            }

            Vector3 speed = cloth.Speeds[point] + jolt;
            speed -= side * (Vector3.Dot(speed - bodySpeed, side) * SideDamping * StepSeconds);
            float flies = speed.Length / FliesAt;
            float air = ClothLayout.Cloak[point] ? CloakAirDamping + (CloakCatches / (1f + (flies * flies))) : AirDamping;
            Vector3 pull = (Spring * (cloth.Home[point] - cloth.Places[point]))
                - ((ClothLayout.Cloak[point] ? CloakBodyDamping : BodyDamping) * (speed - bodySpeed)) - ((air + (SquareDrag * speed.Length)) * speed);
            pull.Y -= Gravity;
            speed += pull * StepSeconds;
            Vector3 own = speed - bodySpeed;
            speed = own.LengthSquared > Fastest * Fastest ? bodySpeed + (own.Normalized() * Fastest) : speed;
            cloth.Places[point] += speed * StepSeconds;
        }

        Fit(cloth, facing);
        Stick(cloth, homeBefore);

        for (int point = 0; point < ClothLayout.Count; point++)
        {
            cloth.Speeds[point] = ClothLayout.Above[point] < 0
                ? bodySpeed
                : AfterThePush((cloth.Places[point] - cloth.Before[point]) / StepSeconds, bodySpeed, cloth.Push[point]);
            cloth.AwayBefore[point] = cloth.Away[point];
            cloth.Away[point] = cloth.Places[point] - cloth.Home[point];
        }
    }

    private static void Fit(ClothState cloth, Quaternion facing)
    {
        for (int round = 0; round < Rounds; round++)
        {
            KeepLengths(cloth);
            KeepNeighbours(cloth);
            KeepSwing(cloth);
            KeepOffTheBody(cloth, facing);
        }
    }

    // Holds the cloth where it is on a body that has kept still, unless something pulls or pushes harder than it grips.
    private static void Stick(ClothState cloth, ReadOnlySpan<Vector3> homeBefore)
    {
        float most = Grip * Math.Clamp((cloth.Quiet - GripFrom) / GripOver, 0f, 1f) * StepSeconds * StepSeconds;
        for (int point = 0; point < ClothLayout.Count && most > 0f; point++)
        {
            Vector3 carried = cloth.Before[point] + cloth.Home[point] - homeBefore[point];
            Vector3 own = cloth.Places[point] - carried;
            cloth.Places[point] = carried + (own * MathF.Max(1f - (most / MathF.Max(own.Length, 1e-9f)), 0f));
        }
    }

    private static void KeepLengths(ClothState cloth)
    {
        for (int point = 0; point < ClothLayout.Count; point++)
        {
            if (ClothLayout.Above[point] is var above and >= 0)
            {
                Vector3 way = cloth.Places[point] - cloth.Places[above];
                cloth.Places[point] = cloth.Places[above] + (way * (ClothLayout.Length[point] / MathF.Max(way.Length, 1e-6f)));
            }
        }
    }

    private static void KeepNeighbours(ClothState cloth)
    {
        foreach ((int a, int b, float rest, float most) in ClothLayout.Links)
        {
            Vector3 way = cloth.Places[b] - cloth.Places[a];
            float length = way.Length;
            float wrong = length > most ? length - most : MathF.Min(length - (Nearest * rest), 0f);
            Vector3 half = way * (wrong * .5f / MathF.Max(length, 1e-6f));
            cloth.Places[a] += half;
            cloth.Places[b] -= half;
        }
    }

    // No segment leaves its rest direction further than the chain may swing.
    private static void KeepSwing(ClothState cloth)
    {
        for (int point = 0; point < ClothLayout.Count; point++)
        {
            int above = ClothLayout.Above[point];
            if (above < 0)
            {
                continue;
            }

            Vector3 rest = (cloth.Home[point] - cloth.Home[above]) / ClothLayout.Length[point];
            Vector3 way = cloth.Places[point] - cloth.Places[above];
            float length = way.Length, along = Vector3.Dot(way, rest);
            if (along < ClothLayout.SwingCos[point] * length)
            {
                Vector3 across = way - (rest * along);
                across /= MathF.Max(across.Length, 1e-6f);
                cloth.Places[point] = cloth.Places[above]
                    + (length * ((rest * ClothLayout.SwingCos[point]) + (across * ClothLayout.SwingSin[point])));
            }
        }
    }

    // Colliders come last, so the body wins over lengths and swing.
    private static void KeepOffTheBody(ClothState cloth, Quaternion facing)
    {
        for (int point = 0; point < ClothLayout.Count; point++)
        {
            int above = ClothLayout.Above[point];
            if (above < 0)
            {
                continue;
            }

            Vector3 outward = Vector3.Transform(ClothLayout.Outward[point], facing);
            Vector3 push = PushOut(cloth.Places[above], cloth.Places[point], point, cloth.Ends, outward);
            cloth.Places[point] += push;
            cloth.Push[point] += push;
        }
    }

    // The way the lower end of a link has to go to bring the whole link out of all colliders it is in.
    private static Vector3 PushOut(Vector3 above, Vector3 place, int point, Vector3[] ends, Vector3 outward)
    {
        Vector3 push = Vector3.Zero;
        for (int c = 0; c < ClothLayout.ColliderCount; c++)
        {
            float distance = ClothLayout.Distance[(point * ClothLayout.ColliderCount) + c];
            if (distance <= 0f)
            {
                continue;
            }

            Vector3 apart = ClothLayout.Between(above, place + push, ends[2 * c], ends[(2 * c) + 1], out float share);
            float from = apart.Length;
            if (from < distance)
            {
                // The lower end goes as much further as the link is a lever.
                Vector3 way = (apart / MathF.Max(from, 1e-6f)) + (outward * Lean);
                push += way * ((distance - from) / (share * MathF.Max(way.Length, 1e-6f)));
            }
        }

        return push;
    }

    // What the body pushes out does not spring off it: no speed is left along the push, and some is lost beside it.
    private static Vector3 AfterThePush(Vector3 speed, Vector3 bodySpeed, Vector3 push)
    {
        float length = push.Length;
        if (length < 1e-6f)
        {
            return speed;
        }

        Vector3 away = push / length, own = speed - bodySpeed;
        float along = Vector3.Dot(own, away);
        return speed - (MathF.Max(along, 0f) * away) - (Friction * (own - (along * away)));
    }

    // Each chain is laid from its pin: a link points to where the simulation has the next point, turns further if the
    // body of this frame is in the way, and keeps its length. Each joint takes the smallest turn against the joint
    // above it that points its link that way.
    private static void Write(ClothState cloth, in ClothFrame frame, Quaternion facing, Span<Quaternion> turns)
    {
        float part = Math.Clamp(cloth.Rest / StepSeconds, 0f, 1f);
        Quaternion above = Quaternion.Identity;
        Vector3 start = Vector3.Zero;
        for (int point = 0; point < ClothLayout.Count; point++)
        {
            int joint = ClothLayout.Joint[point];
            if (joint < 0)
            {
                continue;
            }

            if (ClothLayout.Above[point] < 0)
            {
                above = frame.WorldTurns[ClothLayout.Body[point]];
                start = cloth.HomeNow[point];
            }

            int next = point + 1;
            Vector3 drawn = cloth.HomeNow[next] + Vector3.Lerp(cloth.AwayBefore[next], cloth.Away[next], part);
            Vector3 way = Lay(cloth, next, start, drawn, Vector3.Transform(ClothLayout.Outward[next], facing));
            start += way * ClothLayout.Length[next];

            Vector3 rest = Vector3.Transform(ClothLayout.Rest[next] - ClothLayout.Rest[point], above);
            Vector3 aim = Vector3.Transform(way, Quaternion.Conjugate(facing));
            Quaternion turn = (Rotations.FromTo(rest.Normalized(), aim) * above).Normalized();
            turns[joint] = cloth.Written[point] = (Quaternion.Conjugate(above) * turn).Normalized();
            above = turn;
        }
    }

    // The direction of the link that ends in a point, from where it starts towards where it would end.
    private static Vector3 Lay(ClothState cloth, int point, Vector3 start, Vector3 drawn, Vector3 outward)
    {
        float length = ClothLayout.Length[point];
        Vector3 wanted = drawn - start;
        wanted = wanted.LengthSquared > 1e-10f ? wanted.Normalized() : -Vector3.UnitY;
        Vector3 way = wanted;
        for (int turn = 0; turn < MostTurns; turn++)
        {
            Vector3 push = PushOut(start, start + (way * length), point, cloth.EndsNow, outward);
            if (push.LengthSquared < 1e-8f)
            {
                break;
            }

            way = ((way * length) + push).Normalized();
        }

        float deepest = Depth(cloth, point, start, way);
        return deepest <= Free ? way : LookRound(cloth, point, start, wanted, way, deepest);
    }

    private static Vector3 LookRound(
        ClothState cloth, int point, Vector3 start, Vector3 wanted, Vector3 best, float deepest)
    {
        Vector3 across = Vector3.Cross(wanted, MathF.Abs(wanted.X) < .9f ? Vector3.UnitX : Vector3.UnitZ).Normalized();
        Vector3 other = Vector3.Cross(wanted, across);
        for (float ring = RingStep; ring < MathF.PI; ring += RingStep)
        {
            (float sin, float cos) = MathF.SinCos(ring);
            for (int i = 0; i < Ways; i++)
            {
                (float s, float c) = MathF.SinCos(MathF.Tau * i / Ways);
                Vector3 way = (wanted * cos) + (((across * c) + (other * s)) * sin);
                float depth = Depth(cloth, point, start, way);
                if (depth <= Free)
                {
                    return way;
                }

                if (depth < deepest)
                {
                    (best, deepest) = (way, depth);
                }
            }
        }

        return best;
    }

    // How far a link comes nearer to the body than it is kept.
    private static float Depth(ClothState cloth, int point, Vector3 start, Vector3 way)
    {
        Vector3 end = start + (way * ClothLayout.Length[point]);
        float deepest = 0f;
        for (int c = 0; c < ClothLayout.ColliderCount; c++)
        {
            float distance = ClothLayout.Distance[(point * ClothLayout.ColliderCount) + c];
            if (distance > 0f)
            {
                Vector3 apart = ClothLayout.Between(start, end, cloth.EndsNow[2 * c], cloth.EndsNow[(2 * c) + 1], out _);
                deepest = MathF.Max(deepest, distance - apart.Length);
            }
        }

        return deepest;
    }
}

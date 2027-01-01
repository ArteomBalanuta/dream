using Dream.Assets;
using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Rendering.ActorAnimation;

// What the made-up body does with its legs and trunk.
internal enum ClothGait
{
    Stand,
    ShippedWalk,
    Walk,
    Run,
    Sprint,
    StrafeLeft,
    StrafeRight,
    Turn,
    Jump,
}

// A body on a course that wears cloth: legs, hips and torso turned by formula or by the shipped walk, moved as the
// motion system would report it, with no stage in between.
internal sealed class ClothBody
{
    public const float Frame = 1f / 60f;

    // Rig units in one world unit.
    public const float RigPerWorld = HumanFigure.RestHeight / HumanFigure.TargetWorldHeight;

    private static readonly Lazy<HumanClipLibrary> Shipped = new(() =>
    {
        HumanClipLibrary clips = new(AssetPaths.Animation(Path.Combine("clips", "human")), Console.Error.WriteLine);
        Xunit.Assert.True(SpinWait.SpinUntil(() => clips.Pending == 0, 20_000), "the clips do not load");
        return clips;
    });

    public static readonly HumanClothChain[] Simulated = [.. HumanJoints.ClothChains];

    private readonly HumanMotionState _body = new(new FakeHumanClips(), new ActorKey(ActorKind.RemotePlayer, 3));

    private float _phase;

    public ClothBody() => Step(0f);

    public ClothState Cloth { get; } = new();

    public ClothGait Gait { get; set; }

    // World units per second along the ground, and its way in degrees from the facing, positive to the left.
    public float Speed { get; set; }

    public float Way { get; set; }

    public float Rise { get; private set; }

    public float Height { get; private set; }

    public float Yaw { get; set; }

    // Radians per second.
    public float YawSpeed { get; set; }

    public Span<Quaternion> Turns => _body.Turns;

    public void Jump()
    {
        Gait = ClothGait.Jump;
        Rise = 5f;
    }

    // One frame. The way the body went is what it moved, unless the caller says what the system would report.
    public void Step(float seconds = Frame, Vector3? moved = null)
    {
        Yaw += YawSpeed * seconds;
        float way = Yaw + MathHelper.DegreesToRadians(Way);
        Vector3 velocity = new Vector3(MathF.Sin(way), 0f, MathF.Cos(way)) * Speed;
        if (Rise != 0f || Height > 0f)
        {
            Rise -= 14f * seconds;
            Height += Rise * seconds;
            if (Height <= 0f)
            {
                Height = Rise = 0f;
            }

            velocity.Y = Rise;
        }

        PoseBody(seconds);
        _body.SolveChain();
        ClothFrame frame = new()
        {
            Yaw = Yaw,
            Moved = moved ?? (velocity * seconds * RigPerWorld),
            Velocity = velocity,
            WorldTurns = _body.WorldTurns,
            WorldPlaces = _body.WorldPlaces,
        };
        ClothSim.Advance(Cloth, in frame, seconds, _body.Turns);

        // Once more, with the cloth where it was just put.
        _body.SolveChain();
    }

    public void Run(float duration, float seconds = Frame)
    {
        for (int i = 0; i < (int)MathF.Round(duration / seconds); i++)
        {
            Step(seconds);
        }
    }

    // The pin, the joints below it and the tip of a chain, in rig space.
    public Vector3[] Points(HumanClothChain chain)
    {
        Vector3[] points = new Vector3[chain.Joints.Length + 1];
        for (int i = 0; i < chain.Joints.Length; i++)
        {
            points[i] = _body.WorldPlaces[chain.Joints[i]];
        }

        points[^1] = Carried(chain.Joints[^1], chain.Tip);
        return points;
    }

    public Vector3[] Points(string name) => Points(Simulated.First(chain => chain.Name == name));

    public Vector3 Tip(string name) => Points(name)[^1];

    // How far the hem of a chain is behind its pin, rig units.
    public float Trail(string name = "cloak")
    {
        Vector3[] points = Points(name);
        return points[0].Z - points[^1].Z;
    }

    public Vector3 Carried(int joint, Vector3 rest) =>
        _body.WorldPlaces[joint] + Vector3.Transform(rest - HumanJoints.RestPositions[joint], _body.WorldTurns[joint]);

    // How deep the deepest point the cloth can move is inside a collider: every point of cloak and skirt below the
    // pin, and the places halfway between two, the one next to the pin included. Wings collide with nothing.
    public (float Depth, string Where) Deepest() => Deepest(pins: false);

    // The same for the pins, which the body places and the cloth cannot move.
    public (float Depth, string Where) DeepestPin() => Deepest(pins: true);

    private (float Depth, string Where) Deepest(bool pins)
    {
        float deepest = float.NegativeInfinity;
        string where = string.Empty;
        foreach (HumanClothChain chain in Simulated.Where(chain => !chain.Name.StartsWith("wing", StringComparison.Ordinal)))
        {
            Vector3[] points = Points(chain);
            for (int i = pins ? 0 : 1; i < (pins ? 1 : (2 * points.Length) - 1); i++)
            {
                Vector3 point = i % 2 == 0 ? points[i / 2] : (points[i / 2] + points[(i / 2) + 1]) * .5f;
                foreach (HumanCollider collider in HumanJoints.Colliders)
                {
                    Vector3 a = Carried(collider.Joint, collider.A), along = Carried(collider.Joint, collider.B) - a;
                    float t = Math.Clamp(Vector3.Dot(point - a, along) / along.LengthSquared, 0f, 1f);
                    float depth = collider.Radius - (point - (a + (along * t))).Length;
                    if (depth > deepest)
                    {
                        (deepest, where) = (depth, $"{chain.Name} {i * .5f:0.#} in {HumanJoints.Names[collider.Joint]}");
                    }
                }
            }
        }

        return (deepest, where);
    }

    private void PoseBody(float seconds)
    {
        Span<Quaternion> turns = _body.Turns;
        turns.Fill(Quaternion.Identity);
        _body.Pelvis = Vector3.Zero;
        float cycle = Gait switch
        {
            ClothGait.Run => .6f,
            ClothGait.Sprint => .52f,
            ClothGait.Turn => .34f,
            _ => 1f,
        };
        _phase = (_phase + (seconds / cycle)) % 1f;
        switch (Gait)
        {
            case ClothGait.ShippedWalk:
                int walk = Shipped.Value.Find("forward-walk");
                Shipped.Value.Sample(walk, _phase * Shipped.Value.Length(walk), turns, out Vector3 pelvis);
                _body.Pelvis = pelvis;
                break;
            case ClothGait.Walk:
                Stride(front: 35f, back: 20f, knee: 60f, lean: 4f);
                break;
            case ClothGait.Run:
                Stride(front: 65f, back: 30f, knee: 110f, lean: 10f);
                break;
            case ClothGait.Sprint:
                Stride(front: 100f, back: 35f, knee: 138f, lean: 18f);
                break;
            case ClothGait.Turn:
                Stride(front: 30f, back: 5f, knee: 45f, lean: 0f);
                break;
            case ClothGait.StrafeLeft:
            case ClothGait.StrafeRight:
                Strafe(Gait == ClothGait.StrafeLeft ? 1f : -1f);
                break;
            case ClothGait.Jump:
                float tuck = Math.Clamp(Height * 2f, 0f, 1f);
                Both(HumanJoints.ThighL, HumanJoints.ThighR, -75f * tuck);
                Both(HumanJoints.ShinL, HumanJoints.ShinR, 110f * tuck);
                Turn(HumanJoints.Spine1, Vector3.UnitX, 12f * tuck);
                break;
        }
    }

    // Thighs from front to back degrees, half a cycle apart, the knee bent on the way forward, hips and chest twisting
    // against each other.
    private void Stride(float front, float back, float knee, float lean)
    {
        Leg(HumanJoints.ThighL, HumanJoints.ShinL, _phase);
        Leg(HumanJoints.ThighR, HumanJoints.ShinR, _phase + .5f);
        float wave = MathF.Sin(MathF.Tau * _phase);
        Turn(HumanJoints.Pelvis, Vector3.UnitY, 8f * wave);
        Turn(HumanJoints.Spine1, Vector3.UnitY, -8f * wave);
        Turn(HumanJoints.Spine2, Vector3.UnitY, -8f * wave);
        _body.Turns[HumanJoints.IndexOf(HumanJoints.Spine1)] *=
            Quaternion.FromAxisAngle(Vector3.UnitX, MathHelper.DegreesToRadians(lean));

        void Leg(string thigh, string shin, float phase)
        {
            float swing = MathF.Cos(MathF.Tau * phase);
            Turn(thigh, Vector3.UnitX, ((back - front) * .5f) + ((back + front) * .5f * swing));
            Turn(shin, Vector3.UnitX, 5f + (knee * MathF.Max(0f, MathF.Sin(MathF.Tau * phase + MathF.PI))));
        }
    }

    // The leading leg reaches out to the side while the other one crosses under the body.
    private void Strafe(float side)
    {
        float wave = MathF.Sin(MathF.Tau * _phase);
        Turn(HumanJoints.ThighL, Vector3.UnitZ, (side * 5f) + (28f * wave));
        Turn(HumanJoints.ThighR, Vector3.UnitZ, (side * 5f) - (28f * wave));
        _body.Turns[HumanJoints.IndexOf(HumanJoints.ThighL)] *=
            Quaternion.FromAxisAngle(Vector3.UnitX, MathHelper.DegreesToRadians(-20f - (20f * wave)));
        _body.Turns[HumanJoints.IndexOf(HumanJoints.ThighR)] *=
            Quaternion.FromAxisAngle(Vector3.UnitX, MathHelper.DegreesToRadians(-20f + (20f * wave)));
        Both(HumanJoints.ShinL, HumanJoints.ShinR, 40f);
        Turn(HumanJoints.Pelvis, Vector3.UnitZ, 6f * wave);
    }

    private void Both(string left, string right, float degrees)
    {
        Turn(left, Vector3.UnitX, degrees);
        Turn(right, Vector3.UnitX, degrees);
    }

    public void Turn(string joint, Vector3 axis, float degrees) =>
        _body.Turns[HumanJoints.IndexOf(joint)] = Quaternion.FromAxisAngle(axis, MathHelper.DegreesToRadians(degrees));

    // Solves the chain again after a test turned a joint by hand.
    public void Solve() => _body.SolveChain();
}

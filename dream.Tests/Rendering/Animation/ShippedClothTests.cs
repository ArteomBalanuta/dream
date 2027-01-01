using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;
using Xunit.Abstractions;

namespace Dream.Tests.Rendering.ActorAnimation;

// Cloaks, skirts and wings of a figure that the motion system moves with the shipped clips (AC-16, 17, 22, 23).
// Lengths are rig units.
public sealed class ShippedClothTests(ITestOutputHelper output)
{
    // One pixel at the game's size, and how deep the clips may put a pin, which the cloth cannot move.
    private const float Pixel = .025f, PinLimit = .055f;

    private const float Frame = 1f / 60f;

    [Theory]
    [InlineData(.64f, 0f)]
    [InlineData(1.72f, 0f)]
    [InlineData(4f, 0f)]
    [InlineData(1.72f, 90f)]
    [InlineData(4f, 90f)]
    [InlineData(1.72f, -90f)]
    [InlineData(4f, -90f)]
    [InlineData(1.72f, 180f)]
    public void NoPointOfTheClothIsInsideTheBodyInAGait(float speed, float way)
    {
        MotionCourse course = Dressed();
        course.Go(speed, way);
        Measure(course, $"{speed} at {way}", 3f);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(1.72f)]
    [InlineData(4f)]
    public void NoPointOfTheClothIsInsideTheBodyInAStopATurnOrAJump(float speed)
    {
        MotionCourse course = Dressed();
        course.Go(speed);
        course.Run(1.5f);
        course.Jump();
        Measure(course, $"a jump at {speed}", 1.5f);
        course.Go(0f);
        Measure(course, $"a stop from {speed}", 1.5f);
        course.Facing = 180f;
        Measure(course, "a turn", 1.5f);
    }

    [Theory]
    [InlineData("cloak", 1.72f, .08f)]
    [InlineData("cloak", 4f, .2f)]
    [InlineData("skirt-back", 4f, .03f)]
    public void TheClothTrailsSwingsPastItsPlaceAndComesToRest(string chain, float speed, float least)
    {
        MotionCourse course = Dressed();
        float standing = Behind(course.Pose, chain);
        course.Go(speed);
        course.Run(1f);
        float moving = Mean(course, 60, pose => Behind(pose, chain));
        Assert.True(moving - standing > least, $"{chain} trails by {moving - standing:0.000}, more than {least} is asked");

        course.Go(0f);
        float nearest = float.PositiveInfinity;
        for (int frame = 0; frame < 120; frame++)
        {
            nearest = MathF.Min(nearest, Behind(course.Step(), chain));
        }

        course.Run(1f);
        float settled = Behind(course.Pose, chain);
        output.WriteLine($"{chain}: standing {standing:0.000}, moving {moving:0.000}, nearest after the stop {nearest:0.000}");
        Assert.True(nearest < settled - .005f, $"{chain} does not swing past its place: {nearest:0.000} against {settled:0.000}");
        Vector3 tip = Tip(course.Pose, chain);
        course.Run(.5f);
        Assert.True((Tip(course.Pose, chain) - tip).Length < .03f, $"{chain} still moves");
    }

    [Theory]
    [InlineData(1f / 60f)]
    [InlineData(1f / 144f)]
    [InlineData(1f / 240f)]
    public void AtASteadySprintTheHemMovesEvenly(float seconds)
    {
        MotionCourse course = Dressed(seconds);
        course.Go(4f);
        course.Run(2f);
        Vector3 before = Tip(course.Pose, "cloak"), last = default;
        float jerk = 0f;
        for (int frame = 0; frame < (int)(1f / seconds); frame++)
        {
            Vector3 now = Tip(course.Step(), "cloak"), step = (now - before) / seconds;
            jerk = frame > 0 ? MathF.Max(jerk, (step - last).Length) : 0f;
            (before, last) = (now, step);
        }

        output.WriteLine($"{1f / seconds:0} Hz: the hem's speed changes by at most {jerk:0.00} units/s a frame");
        Assert.True(jerk < 2.5f, $"the hem jerks: {jerk:0.00} units/s from one frame to the next");
    }

    [Theory]
    [InlineData(1f / 60f)]
    [InlineData(1f / 144f)]
    public void ACorrectionATeleportAndALongFrameNeitherWhipNorBreakTheCloth(float seconds)
    {
        MotionCourse course = Dressed(seconds);
        course.Go(1.72f);
        course.Run(1.5f);
        Vector3 tip = Tip(course.Pose, "cloak");

        // A correction of 2 units over .1 s carries the cloth along.
        float most = 0f;
        for (int frame = 0; frame < (int)MathF.Round(.1f / seconds); frame++)
        {
            course.Facts = course.Facts with { Position = course.Facts.Position + new Vector3(2f * seconds / .1f, 0f, 0f) };
            most = MathF.Max(most, Moved(course.Step(), ref tip));
        }

        Assert.True(most < .15f, $"the correction whips the hem by {most:0.000} in a frame");

        course.Facts = course.Facts with { Position = course.Facts.Position + new Vector3(20f, 0f, 0f) };
        Vector3 hung = Tip(course.Step(), "cloak");
        Assert.True(Moved(course.Step(), ref hung) < .05f, "after a teleport the cloth does not hang still");

        course.Run(1f);
        tip = Tip(course.Pose, "cloak");
        course.Seconds = .4f;
        course.Step();
        course.Seconds = seconds;
        for (int frame = 0; frame < 30; frame++)
        {
            AssertWhole(course.Step());
        }
    }

    [Theory]
    [InlineData("teleport")]
    [InlineData("respawn")]
    [InlineData("identity")]
    [InlineData("cloth off and on")]
    public void AFreshStartLeavesNoClothOfBefore(string what)
    {
        MotionCourse course = Dressed();
        course.Go(4f);
        course.Run(1f);
        course.Go(0f);
        switch (what)
        {
            case "teleport":
                course.Facts = course.Facts with { Discontinuity = true };
                break;
            case "respawn":
                course.Facts = course.Facts with { IsAlive = false };
                course.Step();
                course.Facts = course.Facts with { IsAlive = true };
                break;
            case "identity":
                course.Facts = course.Facts with { Identity = "another" };
                break;
            default:
                course.Facts = course.Facts with { WearsCloth = false };
                ActorPose bare = course.Step();
                Assert.All(Joints, joint => Assert.True(
                    MotionRig.Degrees(Quaternion.Identity, MotionRig.Turn(bare, joint)) < .1f, "the chains are not at rest"));
                course.Facts = course.Facts with { WearsCloth = true };
                break;
        }

        // The next frame hangs the cloak on the body, wherever that stands, where a runner's trails far behind.
        ActorPose pose = course.Step();
        HumanClothChain cloak = HumanJoints.ClothChains.First(chain => chain.Name == "cloak");
        float apart = (Tip(pose, "cloak") - Carried(pose, HumanJoints.Parents[cloak.Joints[0]], cloak.Tip)).Length;
        Assert.True(apart < .12f, $"{what}: the cloak still flies, {apart:0.000} from where it hangs");
    }

    [Fact]
    public void EightWearersWhoMoveJumpAndAreHitAllocateNothing()
    {
        ActorMotionSystem system = new(ShippedClips.Library);
        ActorMotionInputs[] facts =
        [
            .. Enumerable.Range(0, 8).Select(i => new ActorMotionInputs(
                new ActorKey(ActorKind.RemotePlayer, i), "someone", new Vector3(i, .5f, 0f), Vector3.UnitZ, Vector3.Zero,
                MoveIntent: false, Grounded: true, IsAlive: true, Discontinuity: false, WearsCloth: true)),
        ];
        int frame = 0;
        void Advance()
        {
            // The movement changes every half second, so a round of 60 frames holds changes, jumps and hits.
            for (int step = 0; step < 3; step++, frame++)
            {
                for (int i = 0; i < facts.Length; i++)
                {
                    int part = (frame / 30) + i;
                    Vector3 velocity = (part % 5) switch
                    {
                        0 => Vector3.Zero,
                        1 => Vector3.UnitZ * 1.72f,
                        2 => Vector3.UnitX * -4f,
                        3 => Vector3.UnitZ * -1.72f,
                        _ => new Vector3(0f, 4f - (frame % 30 * .25f), 0f),
                    };
                    facts[i] = facts[i] with
                    {
                        Velocity = velocity, Position = facts[i].Position + (new Vector3(velocity.X, 0f, velocity.Z) / 60f),
                        MoveIntent = velocity.Xz != Vector2.Zero, Grounded = velocity.Y == 0f, IsAlive = part % 11 != 0,
                        HitSerial = part / 3, HitFrom = Vector3.UnitX,
                    };
                }

                system.Advance(facts, Frame);
            }
        }

        for (int i = 0; i < 200; i++)
        {
            Advance();
        }

        AllocationAssert.AtMost(0, Advance);
    }

    // Breathing leans the back by 4 pixels; cloth that has settled goes with it. At a start it swings again at once, and
    // both alike at every frame rate, to what a steady sprint is held to.
    [Fact]
    public void ClothThatHasSettledKeepsItsPlaceOnABreathingBody_AlikeAtEveryFrameRate()
    {
        float[] rates = [60f, 30f, 144f];
        Vector3[] stuck = new Vector3[rates.Length], going = new Vector3[rates.Length];
        for (int r = 0; r < rates.Length; r++)
        {
            MotionCourse course = Dressed(1f / rates[r]);
            course.Run(2f);
            stuck[r] = Tip(course.Pose, "cloak");
            Vector3 place = OnTheBack(course.Pose);
            float most = 0f;
            for (int frame = 0; frame < (int)(4f * rates[r]); frame++)
            {
                most = MathF.Max(most, (OnTheBack(course.Step()) - place).Length);
            }

            course.Go(1.72f);
            course.Run(1f);
            going[r] = Tip(course.Pose, "cloak");
            output.WriteLine($"{rates[r]} Hz: moves {most:0.0000} on the body, at {stuck[r]}, then {going[r]}");
            Assert.InRange(most, 0f, Pixel);
            Assert.InRange((stuck[r] - stuck[0]).Length, 0f, .02f);
            Assert.InRange((going[r] - going[0]).Length, 0f, .02f);
        }
    }

    // On the body, which a jump throws up by more in a frame than a hem may whip.
    [Theory]
    [InlineData("start", 1f / 60f)]
    [InlineData("start", 1f / 144f)]
    [InlineData("hit", 1f / 60f)]
    [InlineData("jump", 1f / 60f)]
    public void ClothThatHasSettledLetsGoAtAQuickMoveWithoutAJump(string what, float seconds)
    {
        MotionCourse course = Dressed(seconds);
        course.Run(3f);
        Vector3 place = OnTheBack(course.Pose), before = place;
        switch (what)
        {
            case "start":
                course.Go(1.72f);
                break;
            case "hit":
                course.Facts = course.Facts with { HitSerial = course.Facts.HitSerial + 1, HitFrom = Vector3.UnitZ };
                break;
            default:
                course.Jump();
                break;
        }

        float most = 0f, free = 0f;
        for (int frame = 0; frame < (int)MathF.Round(.25f / seconds); frame++)
        {
            Vector3 now = OnTheBack(course.Step());
            most = MathF.Max(most, (now - before).Length);
            free = MathF.Max(free, (now - place).Length);
            before = now;
        }

        output.WriteLine($"{what} at {1f / seconds:0} Hz: {most:0.000} in a frame, {free:0.000} from its place on the body");
        Assert.True(most < .15f, $"the {what} whips the hem by {most:0.000} in a frame");
        Assert.True(free > 2f * Pixel, $"the cloak still sticks after the {what}: {free:0.000} from its place");
    }

    [Fact]
    public void AResetStartsTheQuietOfTheClothAnew()
    {
        ClothBody body = new();
        body.Run(4f);
        Assert.True(body.Cloth.Quiet > 3f, $"a body that stands for 4 s is quiet for {body.Cloth.Quiet:0.00} s");
        body.Cloth.Reset();
        body.Step();
        Assert.InRange(body.Cloth.Quiet, 0f, Frame);
        body.Run(1f);
        body.Speed = .64f;
        body.Step();
        Assert.Equal(0f, body.Cloth.Quiet);
    }

    private static readonly int[] Joints = [.. HumanJoints.ClothChains.SelectMany(chain => chain.Joints)];

    private static MotionCourse Dressed(float seconds = Frame)
    {
        MotionCourse course = ShippedClips.Course(seconds);
        course.Facts = course.Facts with { WearsCloth = true };
        course.Run(2f);
        return course;
    }

    private static Vector3 Carried(ActorPose pose, int joint, Vector3 rest) =>
        Vector3.TransformPosition(rest - HumanJoints.RestPositions[joint], pose.Joints[joint]);

    // The pin, the joints below it and the tip of a chain, in rig space.
    private static Vector3[] Points(ActorPose pose, HumanClothChain chain) =>
    [
        .. chain.Joints.Select(joint => Carried(pose, joint, HumanJoints.RestPositions[joint])),
        Carried(pose, chain.Joints[^1], chain.Tip),
    ];

    private static Vector3[] Points(ActorPose pose, string name) =>
        Points(pose, HumanJoints.ClothChains.First(chain => chain.Name == name));

    private static Vector3 Tip(ActorPose pose, string name) => Points(pose, name)[^1];

    // The hem of the cloak as the chest sees it.
    private static Vector3 OnTheBack(ActorPose pose) => Vector3.TransformPosition(
        Tip(pose, "cloak"), pose.Joints[HumanJoints.IndexOf(HumanJoints.Spine2)].Inverted());

    // How far the hem of a chain is behind its pin.
    private static float Behind(ActorPose pose, string name)
    {
        Vector3[] points = Points(pose, name);
        return points[0].Z - points[^1].Z;
    }

    private static float Moved(ActorPose pose, ref Vector3 tip)
    {
        Vector3 now = Tip(pose, "cloak");
        float moved = (now - tip).Length;
        tip = now;
        return moved;
    }

    private static float Mean(MotionCourse course, int frames, Func<ActorPose, float> of) =>
        Enumerable.Range(0, frames).Select(_ => of(course.Step())).ToArray().Average();

    // Every link keeps its length, and every number is one.
    private static void AssertWhole(ActorPose pose)
    {
        foreach (HumanClothChain chain in HumanJoints.ClothChains)
        {
            Vector3[] points = Points(pose, chain);
            for (int i = 1; i < points.Length; i++)
            {
                float rest = ((i < chain.Joints.Length ? HumanJoints.RestPositions[chain.Joints[i]] : chain.Tip)
                    - HumanJoints.RestPositions[chain.Joints[i - 1]]).Length;
                Assert.True(
                    MathF.Abs((points[i] - points[i - 1]).Length - rest) < .005f, $"{chain.Name}: a link is not at its length");
            }
        }
    }

    // The deepest point of cloak and skirt in a collider: every point below the pin and the places halfway; the pins.
    private void Measure(MotionCourse course, string what, float duration)
    {
        float deepest = float.NegativeInfinity, pin = float.NegativeInfinity;
        string where = string.Empty, pinWhere = string.Empty;
        for (int frame = 0; frame < (int)MathF.Round(duration / Frame); frame++)
        {
            ActorPose pose = course.Step();
            foreach (HumanClothChain chain in HumanJoints.ClothChains)
            {
                if (chain.Name.StartsWith("wing", StringComparison.Ordinal))
                {
                    continue;
                }

                Vector3[] points = Points(pose, chain);
                for (int i = 0; i < (2 * points.Length) - 1; i++)
                {
                    Vector3 point = i % 2 == 0 ? points[i / 2] : (points[i / 2] + points[(i / 2) + 1]) * .5f;
                    foreach (HumanCollider collider in HumanJoints.Colliders)
                    {
                        Vector3 a = Carried(pose, collider.Joint, collider.A);
                        Vector3 along = Carried(pose, collider.Joint, collider.B) - a;
                        float t = Math.Clamp(Vector3.Dot(point - a, along) / along.LengthSquared, 0f, 1f);
                        float depth = collider.Radius - (point - (a + (along * t))).Length;
                        string at = $"{chain.Name} {i * .5f:0.#} in {HumanJoints.Names[collider.Joint]}, frame {frame}";
                        if (i == 0 && depth > pin)
                        {
                            (pin, pinWhere) = (depth, at);
                        }
                        else if (i > 0 && depth > deepest)
                        {
                            (deepest, where) = (depth, at);
                        }
                    }
                }
            }
        }

        output.WriteLine($"{what}: {deepest:0.0000} inside ({where}), pins {pin:0.0000} ({pinWhere})");
        Assert.True(deepest <= Pixel, $"{what}: cloth is {deepest:0.0000} inside the body: {where}");
        Assert.True(pin <= PinLimit, $"{what}: a pin is {pin:0.0000} inside the body: {pinWhere}");
    }
}

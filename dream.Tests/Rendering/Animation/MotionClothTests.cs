using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;
using Xunit.Abstractions;

namespace Dream.Tests.Rendering.ActorAnimation;

// Cloaks, skirts and wings on made-up movement. Lengths are rig units.
public sealed class MotionClothTests(ITestOutputHelper output)
{
    // One pixel at the game's size.
    private const float Pixel = .025f;

    // The pins are placed by the clips and the pelvis, not by the cloth: this is as deep as the strafes of the shipped
    // clips put a skirt pin into a thigh, so that a later change cannot make it worse unseen.
    private const float PinLimit = .055f;

    private const float Frame = ClothBody.Frame;

    private static readonly int[] ClothJoints = [.. HumanJoints.ClothChains.SelectMany(chain => chain.Joints)];

    [Theory]
    [InlineData("walk, shipped", (int)ClothGait.ShippedWalk, .64f, 0f)]
    [InlineData("walk", (int)ClothGait.Walk, .64f, 0f)]
    [InlineData("run", (int)ClothGait.Run, 1.72f, 0f)]
    [InlineData("sprint", (int)ClothGait.Sprint, 4f, 0f)]
    [InlineData("strafe left", (int)ClothGait.StrafeLeft, 1.72f, 90f)]
    [InlineData("strafe right", (int)ClothGait.StrafeRight, 1.72f, -90f)]
    public void NoPointOfTheClothIsInsideTheBodyInAGait(string name, int gait, float speed, float way)
    {
        ClothBody body = new() { Gait = (ClothGait)gait, Speed = speed, Way = way };
        Measure(name, body, 4f);
    }

    [Fact]
    public void NoPointOfTheClothIsInsideTheBodyInATurn()
    {
        ClothBody body = new() { Gait = ClothGait.Turn };
        body.Run(1f);
        body.YawSpeed = MathF.Tau;
        Measure("turn", body, .5f);
        body.YawSpeed = 0f;
        body.Gait = ClothGait.Stand;
        Measure("after the turn", body, 1.5f);
    }

    [Theory]
    [InlineData((int)ClothGait.Run, 1.72f)]
    [InlineData((int)ClothGait.Sprint, 4f)]
    public void NoPointOfTheClothIsInsideTheBodyInAStop(int gait, float speed)
    {
        ClothBody body = new() { Gait = (ClothGait)gait, Speed = speed };
        body.Run(2f);
        body.Speed = 0f;
        body.Gait = ClothGait.Stand;
        Measure("stop", body, 2f);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(4f)]
    public void NoPointOfTheClothIsInsideTheBodyInAJump(float speed)
    {
        ClothBody body = new() { Speed = speed };
        body.Run(1f);
        body.Jump();
        Measure("jump", body, 1.5f);
    }

    [Fact]
    public void TheMeasureRefusesClothInsideALeg()
    {
        ClothBody body = new();
        Assert.True(body.Deepest().Depth <= Pixel, "cloth at rest is inside the body");

        // The left side of the skirt swings in, into the left leg.
        body.Turn(HumanJoints.SkirtSide1L, Vector3.UnitZ, -40f);
        body.Solve();

        (float depth, string where) = body.Deepest();
        Assert.True(depth > Pixel, $"{depth:0.000} {where}");
    }

    [Fact]
    public void ClothAtRestIsNotPushed()
    {
        ClothBody body = new();
        foreach (int joint in ClothJoints)
        {
            Assert.InRange(Degrees(body.Turns[joint], Quaternion.Identity), 0f, .1f);
        }

        body.Run(3f);
        Vector3[] before = [.. HumanJoints.ClothChains.Select(chain => body.Tip(chain.Name))];
        body.Run(1f);

        for (int i = 0; i < before.Length; i++)
        {
            string name = HumanJoints.ClothChains[i].Name;

            // A wing sags under its weight as far as its 15 degrees let it; no body pushes it.
            float sag = name.StartsWith("wing", StringComparison.Ordinal) ? .2f : .12f;
            Assert.InRange((body.Tip(name) - before[i]).Length, 0f, .002f);
            Assert.InRange((body.Tip(name) - HumanJoints.ClothChains[i].Tip).Length, 0f, sag);
        }
    }

    [Theory]
    [InlineData(.64f, .02f)]
    [InlineData(1.72f, .08f)]
    [InlineData(4f, .25f)]
    public void TheCloakTrailsAMover(float speed, float least)
    {
        ClothBody body = new();
        body.Run(2f);
        float standing = body.Trail();
        body.Speed = speed;
        body.Run(1f);

        float moving = MeanTrail(body, 1f, Frame);

        output.WriteLine($"standing {standing:0.000}, moving {moving:0.000}, limit more than {least:0.000} behind");
        Assert.True(moving - standing > least, $"the cloak trails by {moving - standing:0.000}");
    }

    [Theory]
    [InlineData("cloak")]
    [InlineData("skirt-front")]
    public void AfterAStopTheClothSwingsPastItsPlace_AndIsStillThreeSecondsLater(string chain)
    {
        ClothBody body = new();
        body.Run(2f);
        float standing = body.Trail(chain);
        body.Speed = 4f;
        body.Run(2f);
        float running = body.Trail(chain);
        body.Speed = 0f;

        float least = float.PositiveInfinity;
        for (int i = 0; i < 90; i++)
        {
            body.Step();
            least = MathF.Min(least, body.Trail(chain));
        }

        body.Run(1.5f);
        float still = MostMove(body, chain, .5f);

        output.WriteLine($"standing {standing:0.000}, running {running:0.000}, least after {least:0.000}, moves {still:0.00000}");
        Assert.True(running - standing > .05f, $"{chain} trails by {running - standing:0.000}");
        Assert.True(running - least > running - standing, $"{chain} does not swing past its place: {least:0.000}");
        Assert.InRange(still, 0f, .002f);
        Assert.InRange(MathF.Abs(body.Trail(chain) - standing), 0f, .05f);
    }

    [Fact]
    public void AfterATurnTheCloakSwingsPast_AndIsStillThreeSecondsLater()
    {
        ClothBody body = new();
        body.Run(2f);
        float rest = body.Tip("cloak").X;

        // A quarter turn to the left: the hem stays behind on the left, then comes round.
        body.YawSpeed = MathF.Tau;
        body.Run(.25f);
        float lag = body.Tip("cloak").X - rest;
        body.YawSpeed = 0f;
        float past = 0f;
        for (int i = 0; i < 90; i++)
        {
            body.Step();
            past = MathF.Min(past, (body.Tip("cloak").X - rest) * MathF.Sign(lag));
        }

        body.Run(1.5f);
        float still = MostMove(body, "cloak", .5f);

        output.WriteLine($"lag {lag:0.000}, past {past:0.000}, moves {still:0.00000}");
        Assert.True(MathF.Abs(lag) > .1f, $"the hem lags {lag:0.000}");
        Assert.True(past < -.01f, $"the hem does not swing past: {past:0.000}");
        Assert.InRange(still, 0f, .002f);
        Assert.InRange(MathF.Abs(body.Tip("cloak").X - rest), 0f, .05f);
    }

    [Theory]
    [InlineData(60f)]
    [InlineData(144f)]
    public void ACorrectionOfTwoUnitsCarriesTheClothAlong(float rate)
    {
        float seconds = 1f / rate;
        ClothBody body = new() { Speed = 1.72f };
        body.Run(2f, seconds);
        float trail = body.Trail();
        Vector3 before = body.Tip("cloak");
        float most = 0f;

        // The body goes 2 units in .1 s on top of its run, and the report leaves that out.
        for (int i = 0; i < (int)MathF.Ceiling(.1f * rate); i++)
        {
            body.Step(seconds);
            most = MathF.Max(most, (body.Tip("cloak") - before).Length);
            before = body.Tip("cloak");
        }

        output.WriteLine($"trail {trail:0.000}, {body.Trail():0.000} after, most in a frame {most:0.0000}");
        Assert.True(trail > .12f, $"the cloak of a runner trails by {trail:0.000}");
        Assert.InRange(most, 0f, .01f);
        Assert.InRange(MathF.Abs(body.Trail() - trail), 0f, .03f);
    }

    [Fact]
    public void AWayThatIsReportedStaysBehindInTheWorld()
    {
        // The 0x to 2x clock of remote players: the body goes twice as far, and the report says so.
        ClothBody steady = new() { Speed = 1.72f };
        ClothBody fast = new() { Speed = 1.72f };
        steady.Run(2f);
        fast.Run(2f);
        for (int i = 0; i < 12; i++)
        {
            steady.Step();
            fast.Step(Frame, new Vector3(0f, 0f, 2f * 1.72f * Frame * ClothBody.RigPerWorld));
        }

        output.WriteLine($"steady {steady.Trail():0.000}, twice as fast {fast.Trail():0.000}");
        Assert.True(fast.Trail() - steady.Trail() > .05f, $"{fast.Trail() - steady.Trail():0.000}");
    }

    [Fact]
    public void ALongFrameNeitherWhipsNorBreaksTheCloth()
    {
        ClothBody body = new() { Speed = 4f };
        body.Run(2f);
        Vector3[] before = [.. HumanJoints.ClothChains.Select(chain => body.Tip(chain.Name))];
        float trail = body.Trail();

        body.Step(.4f);

        Assert.True(trail > .25f, $"the cloak of a sprinter trails by {trail:0.000}");
        for (int i = 0; i < before.Length; i++)
        {
            Assert.InRange((body.Tip(HumanJoints.ClothChains[i].Name) - before[i]).Length, 0f, .1f);
        }

        for (int i = 0; i < 60; i++)
        {
            body.Step();
            Assert.InRange(MathF.Abs(body.Trail() - trail), 0f, .1f);
        }
    }

    [Fact]
    public void AResetAfterATeleportHangsTheClothOnTheBody()
    {
        ClothBody body = new() { Speed = 4f };
        body.Run(2f);
        Assert.True(body.Trail() > .25f, $"the cloak of a sprinter trails by {body.Trail():0.000}");
        body.Speed = 0f;
        body.Yaw = 2f;

        body.Cloth.Reset();
        body.Step(Frame, Vector3.Zero);

        foreach (int joint in ClothJoints)
        {
            Assert.InRange(Degrees(body.Turns[joint], Quaternion.Identity), 0f, .5f);
        }
    }

    [Fact]
    public void AResetLeavesNothingOfBefore()
    {
        ClothBody used = new() { Gait = ClothGait.Sprint, Speed = 4f };
        used.Run(1.37f);
        Assert.True(used.Trail() > .25f, $"the cloak of a sprinter trails by {used.Trail():0.000}");
        used.Cloth.Reset();
        ClothBody fresh = new();
        fresh.Cloth.Reset();
        foreach (ClothBody body in (ClothBody[])[used, fresh])
        {
            body.Gait = ClothGait.Stand;
            body.Speed = 0f;
            body.Run(.5f);
        }

        foreach (int joint in ClothJoints)
        {
            Assert.Equal(fresh.Turns[joint], used.Turns[joint]);
        }
    }

    [Fact]
    public void AFrameOfNonsenseHoldsTheClothAsItWas()
    {
        ClothBody body = new() { Speed = 4f };
        body.Run(2f);
        Quaternion[] held = [.. ClothJoints.Select(joint => body.Turns[joint])];
        Assert.True(body.Trail() > .25f, $"the cloak of a sprinter trails by {body.Trail():0.000}");

        body.Step(Frame, new Vector3(float.NaN, 0f, 0f));

        Assert.Equal(held, ClothJoints.Select(joint => body.Turns[joint]));
        body.Run(.5f);
        Assert.InRange(body.Trail(), .25f, 1.5f);
    }

    [Fact]
    public void AtASteadySprintTheHemMovesEvenlyAtEveryFrameRate()
    {
        float[] trails = new float[3], moves = new float[3];
        float[] rates = [60f, 144f, 240f];
        for (int r = 0; r < rates.Length; r++)
        {
            float seconds = 1f / rates[r];
            ClothBody body = new() { Speed = 4f };
            body.Run(4f, seconds);
            trails[r] = body.Trail();
            moves[r] = MostMove(body, "cloak", 1f, seconds) / seconds;
            output.WriteLine($"{rates[r]} Hz: trail {trails[r]:0.000}, hem moves {moves[r]:0.0000} a second");
        }

        Assert.True(trails[0] > .25f, $"the cloak of a sprinter trails by {trails[0]:0.000}");
        Assert.All(trails, trail => Assert.InRange(MathF.Abs(trail - trails[0]), 0f, .02f));
        Assert.All(moves, move => Assert.InRange(move, 0f, .03f));
    }

    [Fact]
    public void OnlyTheClothJointsAreWritten()
    {
        ClothBody body = new() { Gait = ClothGait.Run, Speed = 1.72f };
        body.Run(1f);
        Quaternion[] turns = new Quaternion[HumanJoints.Count];
        Quaternion mark = Quaternion.FromAxisAngle(Vector3.UnitY, .3f);
        Array.Fill(turns, mark);
        HumanMotionState state = new(new FakeHumanClips(), new ActorKey(ActorKind.RemotePlayer, 3));
        Array.Fill(state.Turns, Quaternion.Identity);
        state.SolveChain();
        ClothFrame frame = new()
        {
            Yaw = 0f,
            Moved = new Vector3(0f, 0f, .1f),
            Velocity = new Vector3(0f, 0f, 4f),
            WorldTurns = state.WorldTurns,
            WorldPlaces = state.WorldPlaces,
        };
        ClothState cloth = new();
        ClothSim.Advance(cloth, in frame, Frame, turns);
        ClothSim.Advance(cloth, in frame, Frame, turns);

        for (int joint = 0; joint < HumanJoints.Count; joint++)
        {
            Assert.Equal(!ClothJoints.Contains(joint), turns[joint] == mark);
        }
    }

    [Fact]
    public void EightWearersAllocateNothingAfterWarmUp()
    {
        ClothBody[] bodies = [.. Enumerable.Range(0, 8).Select(i => new ClothBody { Gait = ClothGait.Run, Speed = 1.72f })];
        void Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                foreach (ClothBody body in bodies)
                {
                    body.Step();
                }
            }
        }

        Frames(120);
        Assert.True(bodies[0].Trail() > .12f, $"the cloak of a runner trails by {bodies[0].Trail():0.000}");

        // Rounds of 20 times 30 frames. The runtime charges its own tier-up work to this thread now and then; the
        // cloth's allocations would be in every round.
        AllocationAssert.AtMost(0, () => Frames(30));
    }

    private void Measure(string name, ClothBody body, float duration)
    {
        float deepest = float.NegativeInfinity, pin = float.NegativeInfinity;
        string where = string.Empty, pinWhere = string.Empty;
        for (int i = 0; i < (int)MathF.Round(duration / Frame); i++)
        {
            body.Step();
            (float depth, string at) = body.Deepest();
            if (depth > deepest)
            {
                (deepest, where) = (depth, $"{at}, frame {i}");
            }

            (depth, at) = body.DeepestPin();
            if (depth > pin)
            {
                (pin, pinWhere) = (depth, $"{at}, frame {i}");
            }
        }

        output.WriteLine($"{name}: {deepest:0.0000} inside, limit {Pixel:0.000}: {where}");
        output.WriteLine($"{name}: pins {pin:0.0000} inside, limit {PinLimit:0.000}: {pinWhere}");
        Assert.True(deepest <= Pixel, $"{name}: cloth is {deepest:0.0000} inside the body: {where}");
        Assert.True(pin <= PinLimit, $"{name}: a pin is {pin:0.0000} inside the body: {pinWhere}");
    }

    private static float MeanTrail(ClothBody body, float duration, float seconds)
    {
        int frames = (int)MathF.Round(duration / seconds);
        float sum = 0f;
        for (int i = 0; i < frames; i++)
        {
            body.Step(seconds);
            sum += body.Trail() / frames;
        }

        return sum;
    }

    // The farthest the hem of a chain goes from one frame to the next, against the body.
    private static float MostMove(ClothBody body, string chain, float duration, float seconds = Frame)
    {
        Vector3 before = body.Tip(chain);
        float most = 0f;
        for (int i = 0; i < (int)MathF.Round(duration / seconds); i++)
        {
            body.Step(seconds);
            Vector3 now = body.Tip(chain);
            most = MathF.Max(most, (now - before).Length);
            before = now;
        }

        return most;
    }

    private static float Degrees(Quaternion one, Quaternion other)
    {
        Quaternion step = one.Inverted() * other;
        return MathHelper.RadiansToDegrees(2f * MathF.Atan2(step.Xyz.Length, MathF.Abs(step.W)));
    }
}

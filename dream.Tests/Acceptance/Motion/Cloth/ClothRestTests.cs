using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Cloth;

public sealed class ClothRestTests
{
    private const int Second = ClothCourse.FramesPerSecond;

    private static string Pixels(float length) => $"{length / Figure.Pixel:0.0} px";

    // Without this a cloth that never moves would count as settled.
    private static void AssertSwung(IReadOnlyList<Figure> frames, Figure standing, string what)
    {
        float flex = ClothMeasures.Flex(frames, standing, ClothMeasures.Chain("cloak"));
        Assert.True(flex >= Figure.Visible,
            $"{what}: the cloak moved {Pixels(flex)} by itself, so coming to rest shows nothing; at least {Pixels(Figure.Visible)} are needed");
    }

    private static void AssertStill(IReadOnlyList<Figure> frames, string what)
    {
        (float moved, string point) = ClothMeasures.MostRestless(frames, Second);
        Assert.True(moved < Figure.Pixel,
            $"{what}: {point} moves {Pixels(moved)} within a second, the limit is under {Pixels(Figure.Pixel)}");
    }

    [AcceptanceTheory("R111")]
    [InlineData("stop", .64f)]
    [InlineData("stop", 1.72f)]
    [InlineData("stop", 4f)]
    [InlineData("turn", 0f)]
    public void R111_TheClothSettlesWithinThreeSecondsAtRest(string after, float speed) => ClothCourse.Run(course =>
    {
        Figure standing = course.Stand()[^1];
        List<Figure> before, rest;
        if (after == "turn")
        {
            before = course.Turn(90f);
            rest = course.Go(5f);
        }
        else
        {
            course.Walker.Move(speed);
            before = course.Go(2f);
            rest = course.Stop(5f);
        }

        string what = after == "turn" ? "3 to 5 s after a turn" : $"3 to 5 s after a stop from {speed} units/s";
        AssertSwung([.. before, .. rest], standing, what);
        AssertStill([.. rest.Skip(3 * Second)], what);
    });

    // Sprint, reverse, a correction by 2 m, a teleport, then one frame of .4 s.
    private static (List<Figure> Trouble, List<Figure> After) CloakInTrouble(ClothCourse course)
    {
        course.Walker.Move(4f);
        List<Figure> trouble = course.Go(2f);
        course.Walker.Move(4f, 180f);
        trouble.AddRange(course.Go(1f));
        // The server's correction moves the body and is no part of its velocity.
        course.Walker.Facts = course.Walker.Facts with { Position = course.Walker.Facts.Position + new Vector3(2f, 0f, 0f) };
        trouble.AddRange(course.Go(.5f));

        course.Walker.Move(0f);
        course.Walker.Facts = course.Walker.Facts with
        {
            Position = course.Walker.Facts.Position + new Vector3(30f, 0f, -20f),
            Discontinuity = true,
        };
        List<Figure> after = [course.Frame(), course.Frame(.4f)];
        after.AddRange(course.Go(5f));
        return (trouble, after);
    }

    [AcceptanceFact("R111")]
    public void R111_ACloakInTroubleNeverExplodesAndIsAtRestAfterATeleport() => ClothCourse.Run(course =>
    {
        Figure standing = course.Stand()[^1];
        (List<Figure> trouble, List<Figure> after) = CloakInTrouble(course);

        List<Figure> all = [.. trouble, .. after];
        for (int i = 0; i < all.Count; i++)
        {
            string? broken = ClothMeasures.Broken(all[i]);
            Assert.True(broken is null, $"frame {i} of {all.Count}: {broken}");
        }

        AssertSwung(trouble, standing, "sprinting and reversing");

        // At rest after the teleport: either stiff as it was put back, or already hanging where it stays.
        Figure first = after[0], settled = after[^1];
        foreach (HumanClothChain chain in HumanJoints.ClothChains)
        {
            int hem = ClothMeasures.Points(chain) - 1;
            float stiff = ClothMeasures.Own(first, chain, hem).Length;
            float hanging = (ClothMeasures.Hang(first, chain, hem) - ClothMeasures.Hang(settled, chain, hem)).Length;
            Assert.True(MathF.Min(stiff, hanging) < Figure.Visible,
                $"first frame after the teleport: {chain.Name} is {Pixels(stiff)} from its rest place and {Pixels(hanging)} "
                + $"from where it settles, the limit is under {Pixels(Figure.Visible)}");
        }

        AssertStill([.. after.Skip(3 * Second)], "3 to 5 s after a teleport and a frame of .4 s");
    });

    // Every frame of a course against the leg capsules, to 1 pixel.
    private static void AssertOutOfTheLegs(IReadOnlyList<Figure> frames, string what)
    {
        Assert.NotEmpty(frames);
        (float Depth, string Where, int Frame) worst = frames.Select((f, i) =>
        {
            (float depth, string where) = ClothMeasures.InsideLegs(f);
            return (depth, where, i);
        }).MaxBy(x => x.depth);

        Assert.True(worst.Depth <= Figure.Pixel,
            $"{what}: {worst.Where} by {Pixels(worst.Depth)} in frame {worst.Frame} of {frames.Count}, the limit is {Pixels(Figure.Pixel)}");
    }

    [AcceptanceTheory("R112")]
    [InlineData(.64f, 0f)]
    [InlineData(.64f, 90f)]
    [InlineData(.64f, -90f)]
    [InlineData(.64f, 180f)]
    [InlineData(1.72f, 0f)]
    [InlineData(1.72f, 90f)]
    [InlineData(1.72f, -90f)]
    [InlineData(1.72f, 180f)]
    [InlineData(4f, 0f)]
    [InlineData(4f, 90f)]
    [InlineData(4f, -90f)]
    [InlineData(4f, 180f)]
    public void R112_TheClothStaysOutOfTheLegsInEveryGait(float speed, float degrees) => ClothCourse.Run(course =>
    {
        course.Stand();
        course.Walker.Move(speed, degrees);
        AssertOutOfTheLegs(course.Go(3f), $"moving at {speed} units/s, {degrees} degrees from the facing");
    });

    [AcceptanceTheory("R112")]
    [InlineData("turn", 90f)]
    [InlineData("turn", -90f)]
    [InlineData("turn", 180f)]
    [InlineData("stop", 1.72f)]
    [InlineData("stop", 4f)]
    [InlineData("jump", 0f)]
    [InlineData("jump", 4f)]
    public void R112_TheClothStaysOutOfTheLegsInTurnsStopsAndJumps(string what, float amount) => ClothCourse.Run(course =>
    {
        course.Stand();
        List<Figure> frames;
        if (what == "turn")
        {
            frames = course.Turn(amount);
            frames.AddRange(course.Go(2f));
        }
        else
        {
            course.Walker.Move(amount);
            frames = course.Go(2f);
            frames.AddRange(what == "stop" ? course.Stop(2f) : course.Jump());
        }

        AssertOutOfTheLegs(frames, $"{what} {amount}");
    });

    [AcceptanceTheory("R112")]
    [InlineData("attack", 0f)]
    [InlineData("attack", 1.72f)]
    [InlineData("skill.cleave", 0f)]
    [InlineData("skill.cleave", 1.72f)]
    [InlineData("skill.bolt", 0f)]
    [InlineData("skill.bolt", 1.72f)]
    [InlineData("skill.mend", 0f)]
    [InlineData("skill.mend", 1.72f)]
    public void R112_TheClothStaysOutOfTheLegsInActions(string action, float speed) => ClothCourse.Run(course =>
    {
        course.Stand();
        course.Walker.Move(speed);
        List<Figure> frames = course.Go(1f);
        frames.AddRange(course.Act(action));
        AssertOutOfTheLegs(frames, $"{action} at {speed} units/s");
    });

    [AcceptanceFact("R112")]
    public void R112_ACloakInTroubleStaysOutOfTheLegs() => ClothCourse.Run(course =>
    {
        course.Stand();
        (List<Figure> trouble, List<Figure> after) = CloakInTrouble(course);
        AssertOutOfTheLegs([.. trouble, .. after], "sprint, reversal, 2 m correction, teleport and a frame of .4 s");
    });
}

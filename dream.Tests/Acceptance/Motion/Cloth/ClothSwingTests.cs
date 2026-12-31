using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Cloth;

// Trailing and swinging of the hem. "Visible" is 2 pixels. A stiff chain must not pass through a lean of the trunk
// alone, so each chain has to leave its stiff place visibly as well. The front panel of a skirt is printed and not
// judged: the legs stand in its way when it would trail or lag.
public sealed class ClothSwingTests
{
    private static readonly string[] Behind = ["cloak", "cloak-l", "cloak-r", "skirt-back"];
    private static readonly string[] Trailing = [.. Behind, "skirt-side-l", "skirt-side-r"];

    private static string Pixels(float length) => $"{length / Figure.Pixel:0.0} px";

    private static void Judge(string what, string[] judged, IReadOnlyList<Figure> moving, Figure standing,
        Func<HumanClothChain, float> measure, string meaning)
    {
        List<string> wrong = [];
        foreach (string name in judged)
        {
            HumanClothChain chain = ClothMeasures.Chain(name);
            float value = measure(chain), flex = ClothMeasures.Flex(moving, standing, chain);
            if (value < Figure.Visible) wrong.Add($"{name}: the hem {meaning} {Pixels(value)}, at least {Pixels(Figure.Visible)} are needed");
            if (flex < Figure.Visible) wrong.Add($"{name}: the chain moves {Pixels(flex)} by itself, at least {Pixels(Figure.Visible)} are needed");
        }

        Assert.True(wrong.Count == 0, $"{what}: {string.Join("; ", wrong)}");
    }

    [AcceptanceTheory("R108")]
    // Walk, run and sprint ahead; then a run to each side, where only the middle of the cloak has free air behind it.
    [InlineData(.64f, 0f)]
    [InlineData(1.72f, 0f)]
    [InlineData(4f, 0f)]
    [InlineData(1.72f, 90f)]
    [InlineData(1.72f, -90f)]
    public void R108_TheHemTrailsWhileWalkingAndRunning(float speed, float degrees) => ClothCourse.Run(course =>
    {
        List<Figure> standing = course.Stand();
        course.Walker.Move(speed, degrees);
        Vector3 travel = course.Walker.Facts.Velocity;
        List<Figure> all = course.Go(4f);
        List<Figure> steady = [.. all.TakeLast(2 * ClothCourse.FramesPerSecond)];
        string[] judged = degrees == 0f ? Trailing : ["cloak"];

        Judge($"moving at {speed} units/s, {degrees} degrees from the facing", judged, all, standing[^1],
            chain => ClothMeasures.Trail(standing, steady, chain, travel), "trails behind its standing place by");
    });

    [AcceptanceTheory("R109")]
    [InlineData(90f)]
    [InlineData(-90f)]
    public void R109_TheHemSwingsPastItsPlaceAfterATurn(float degrees) => ClothCourse.Run(course =>
    {
        Figure standing = course.Stand()[^1];
        List<Figure> turn = course.Turn(degrees);
        List<Figure> after = course.Go(4f);
        List<Figure> later = [.. after.TakeLast(ClothCourse.FramesPerSecond / 2)];
        Vector3 body = course.Walker.Facts.Position;

        Judge($"after a turn of {degrees} degrees", Behind, [.. turn, .. after], standing, chain =>
        {
            Vector3 hem = ClothMeasures.Point(later[^1], chain, ClothMeasures.Points(chain) - 1);
            // The way a point at the hem's place goes in this turn.
            Vector3 onward = Vector3.Cross(Vector3.UnitY, ClothMeasures.Level(hem - body)) * MathF.Sign(degrees);
            return ClothMeasures.Overshoot(after, ClothMeasures.MeanHem(later, chain), chain, onward);
        }, "swings past its later place by");
    });

    [AcceptanceTheory("R110")]
    [InlineData(1.72f)]
    [InlineData(4f)]
    public void R110_TheHemSwingsPastItsPlaceAfterAStop(float speed) => ClothCourse.Run(course =>
    {
        Figure standing = course.Stand()[^1];
        course.Walker.Move(speed);
        Vector3 travel = course.Walker.Facts.Velocity;
        course.Go(2f);
        List<Figure> after = course.Stop(4f);
        List<Figure> later = [.. after.TakeLast(ClothCourse.FramesPerSecond / 2)];

        Judge($"after a stop from {speed} units/s", Behind, after, standing,
            chain => ClothMeasures.Overshoot(after, ClothMeasures.MeanHem(later, chain), chain, travel),
            "swings past its later place by");
    });
}

using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Cloth;

// The measures on made-up figures: a good example passes and a bad one is seen.
public sealed class ClothMeasuresTests
{
    private static readonly HumanClothChain Cloak = ClothMeasures.Chain("cloak");

    // Turns a joint and all below it about the joint's own place. Positive about X swings a hanging point backwards.
    private static Figure Bend(Figure figure, string joint, Matrix4 turn)
    {
        int bent = Figure.Index(joint);
        Matrix4[] joints = [.. figure.Joints];
        Vector3 pivot = joints[bent].Row3.Xyz;
        Matrix4 about = Matrix4.CreateTranslation(-pivot) * turn * Matrix4.CreateTranslation(pivot);
        bool[] below = new bool[joints.Length];
        for (int j = bent; j < joints.Length; j++)
        {
            below[j] = j == bent || (HumanJoints.Parents[j] >= 0 && below[HumanJoints.Parents[j]]);
            if (below[j]) joints[j] *= about;
        }

        return figure with { Joints = joints };
    }

    private static Figure Back(float degrees) =>
        Bend(Figure.Rest(), HumanJoints.Cloak1, Matrix4.CreateRotationX(MathHelper.DegreesToRadians(degrees)));

    [Fact]
    public void ARaisedHemTrailsAndAStiffOrLeadingOneDoesNot()
    {
        Figure[] standing = [Figure.Rest()];

        Assert.True(ClothMeasures.Trail(standing, [Back(20f)], Cloak, Vector3.UnitZ) > Figure.Visible);
        Assert.Equal(0f, ClothMeasures.Trail(standing, [Figure.Rest()], Cloak, Vector3.UnitZ), 5);
        Assert.True(ClothMeasures.Trail(standing, [Back(-20f)], Cloak, Vector3.UnitZ) < 0f);
        // Against the travel: walking backwards, the same raised hem leads.
        Assert.True(ClothMeasures.Trail(standing, [Back(20f)], Cloak, -Vector3.UnitZ) < 0f);
    }

    [Fact]
    public void AStiffChainDoesNotFlexHoweverTheBodyLeans()
    {
        Figure leaning = Bend(Figure.Rest(), HumanJoints.Spine1, Matrix4.CreateRotationX(.3f));

        Assert.InRange(ClothMeasures.Flex([leaning], Figure.Rest(), Cloak), 0f, .001f);
        Assert.True(ClothMeasures.Flex([Back(20f)], Figure.Rest(), Cloak) > Figure.Visible);
    }

    [Fact]
    public void ASwingPastTheLaterPlaceIsSeenAndASlowReturnIsNot()
    {
        Vector3 later = ClothMeasures.Hem(Figure.Rest(), Cloak);

        Assert.True(ClothMeasures.Overshoot([Back(20f), Back(5f), Back(-10f)], later, Cloak, Vector3.UnitZ) > Figure.Visible);
        Assert.True(ClothMeasures.Overshoot([Back(20f), Back(5f), Back(0f)], later, Cloak, Vector3.UnitZ) < Figure.Pixel);
    }

    private static List<Figure> TwoSeconds(Func<int, Figure> at) => [.. Enumerable.Range(0, 120).Select(at)];

    [Fact]
    public void ClothAtRestIsStillAlsoWhenTheBodyBreathes()
    {
        Assert.Equal(0f, ClothMeasures.MostRestless(TwoSeconds(_ => Figure.Rest()), 60).Moved, 5);

        // Springs that hold the chain stiff to a chest that sways: it keeps its place against the body.
        List<Figure> breathing = TwoSeconds(i => Bend(Figure.Rest(), HumanJoints.Spine2,
            Matrix4.CreateRotationX(.06f * MathF.Sin(i / 20f))));
        Assert.True(ClothMeasures.MostRestless(breathing, 60).Moved < Figure.Pixel);
    }

    [Theory]
    // 2 degrees a second moves the hem 1.2 m below the first joint by about 1.7 pixels a second.
    [InlineData(2f, 0f)]
    // A quick shiver that ends each second where it began.
    [InlineData(0f, 3f)]
    public void CreepingAndShiveringClothIsNotStill(float creep, float shiver)
    {
        List<Figure> frames = TwoSeconds(i => Back((creep * i / 60f) + (shiver * MathF.Sin(i * MathF.PI / 6f))));

        Assert.True(ClothMeasures.MostRestless(frames, 60).Moved >= Figure.Pixel);
    }

    [Fact]
    public void TheRestPoseIsOutOfTheLegs()
    {
        Assert.Equal(4, ClothMeasures.Legs.Length);
        Assert.Equal(0f, ClothMeasures.InsideLegs(Figure.Rest()).Depth);
    }

    [Fact]
    public void ALegThroughTheSkirtIsSeen()
    {
        // The thigh raised forwards while the front panel stays where it hangs.
        Figure kick = Bend(Figure.Rest(), HumanJoints.ThighL, Matrix4.CreateRotationX(-.9f));

        (float depth, string where) = ClothMeasures.InsideLegs(kick);

        Assert.True(depth > Figure.Pixel, $"{depth} {where}");
        Assert.Contains("skirt-front", where);
    }

    [Fact]
    public void ASegmentsDistanceIsThatOfTheirNearestPoints()
    {
        Assert.Equal(1f, ClothMeasures.Distance(Vector3.Zero, Vector3.UnitX, new(0f, 1f, 0f), new(1f, 1f, 0f)), 5);
        Assert.Equal(0f, ClothMeasures.Distance(-Vector3.UnitX, Vector3.UnitX, -Vector3.UnitY, Vector3.UnitY), 5);
        Assert.Equal(2f, ClothMeasures.Distance(Vector3.Zero, Vector3.UnitX, new(3f, 0f, 0f), new(4f, 0f, 0f)), 5);
        Assert.Equal(.5f, ClothMeasures.Distance(Vector3.Zero, Vector3.Zero, new(.5f, -1f, 0f), new(.5f, 1f, 0f)), 5);
    }

    [Fact]
    public void ABentChainIsWholeAndATornOrEndlessOneIsBroken()
    {
        Assert.Null(ClothMeasures.Broken(Back(80f)));

        Figure torn = Figure.Rest();
        torn.Joints[Figure.Index(HumanJoints.Cloak3)] *= Matrix4.CreateTranslation(0f, 0f, -3f);
        Assert.Contains("cloak", ClothMeasures.Broken(torn));

        Figure endless = Figure.Rest();
        endless.Joints[Figure.Index(HumanJoints.Cloak2)].M41 = float.NaN;
        Assert.Contains("not finite", ClothMeasures.Broken(endless));
    }

    [Fact]
    public void TheCourseWearsCloth() => Assert.True(ClothCourse.Cloaked().Facts.WearsCloth);
}

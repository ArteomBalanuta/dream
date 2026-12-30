using Dream.Rendering.Lighting;
using Dream.Rendering.LookContracts;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.LookContracts;

public class FirePointsTests
{
    private const float Tolerance = 1e-5f;

    private static readonly PointLight Wandering = new(
        new Vector3(3.05f, 2.1f, -7.02f),
        6f,
        new Vector3(1f, 0.6f, 0.2f),
        FlickerSeed: 41,
        CarrierActorId: 7,
        Flicker: 0.9f,
        Wander: new Vector3(0.05f, 0.1f, -0.02f));

    [Fact]
    public void Raising_A_Light_Does_Not_Move_Its_Flame()
    {
        PointLight steady = new(new Vector3(1f, 2f, 3f), 4f, Vector3.One);

        AssertClose(new Vector3(3f, 2f, -7f), FirePoints.Flame(Wandering));
        AssertClose(new Vector3(1f, 2f, 3f), FirePoints.Flame(steady));
        AssertClose(FirePoints.Flame(Wandering), FirePoints.Flame(FirePoints.Raised(Wandering)));
        AssertClose(FirePoints.Flame(steady), FirePoints.Flame(FirePoints.Raised(steady)));
    }

    [Fact]
    public void Raised_Changes_Only_Height()
    {
        PointLight raised = FirePoints.Raised(Wandering);

        Assert.Equal(0.8f, FirePoints.BrazierLightLift);
        AssertClose(new Vector3(3.05f, 2.9f, -7.02f), raised.Position);
        AssertClose(new Vector3(0.05f, 0.9f, -0.02f), raised.Wander);
        Assert.Equal(Wandering with { Position = raised.Position, Wander = raised.Wander }, raised);
    }

    [Fact]
    public void A_Placed_Light_Stands_Above_Its_Flame()
    {
        PlacedLight brazier = new(new Vector3(-4f, 1f, 9f), 6f, Vector3.One);

        AssertClose(new Vector3(-4f, 1f, 9f), FirePoints.Flame(brazier));
        AssertClose(new Vector3(-4f, 1.8f, 9f), FirePoints.Light(brazier));
    }

    [Fact]
    public void Members_Allocate_Nothing()
    {
        PlacedLight brazier = new(new Vector3(-4f, 1f, 9f), 6f, Vector3.One);
        float sum = 0f;

        AllocationAssert.AtMost(0, () =>
        {
            for (int i = 0; i < 1000; i++)
            {
                PointLight raised = FirePoints.Raised(Wandering);
                sum += FirePoints.Flame(raised).Y + FirePoints.Flame(brazier).Y + FirePoints.Light(brazier).Y;
            }
        });

        Assert.True(sum > 0f);
    }

    private static void AssertClose(Vector3 expected, Vector3 actual)
    {
        Assert.Equal(expected.X, actual.X, Tolerance);
        Assert.Equal(expected.Y, actual.Y, Tolerance);
        Assert.Equal(expected.Z, actual.Z, Tolerance);
    }
}

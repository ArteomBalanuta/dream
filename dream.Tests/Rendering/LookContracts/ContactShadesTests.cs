using Dream.Rendering.LookContracts;
using Dream.Rendering.Props;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.LookContracts;

public sealed class ContactShadesTests
{
    private static readonly Vector3 Spot = new(10.5f, 4f, -3.25f);

    [Fact]
    public void Add_Clamps_And_Refuses()
    {
        Assert.Equal(0.05f, ContactShades.MinRadius);
        Assert.Equal(3f, ContactShades.MaxRadius);
        Assert.Equal(0.6f, ContactShades.MaxStrength);

        ContactShades shades = new();
        Assert.True(shades.Add(Spot, 1.25f, 0.45f));
        Assert.True(shades.Add(Spot, 0.01f, 0.001f));
        Assert.True(shades.Add(Spot, float.Epsilon, float.Epsilon));
        Assert.True(shades.Add(Spot, 9f, 1f));
        Assert.True(shades.Add(Spot, float.MaxValue, float.MaxValue));
        Assert.True(shades.Add(Spot, 0.05f, 0.6f));
        Assert.True(shades.Add(Spot, 3f, 0.6f));

        Assert.Equal(7, shades.Count);
        Assert.Equal(new ContactShade(Spot, 1.25f, 0.45f), shades[0]);
        Assert.Equal(new ContactShade(Spot, 0.05f, 0.001f), shades[1]);
        Assert.Equal(new ContactShade(Spot, 0.05f, float.Epsilon), shades[2]);
        Assert.Equal(new ContactShade(Spot, 3f, 0.6f), shades[3]);
        Assert.Equal(new ContactShade(Spot, 3f, 0.6f), shades[4]);
        Assert.Equal(new ContactShade(Spot, 0.05f, 0.6f), shades[5]);
        Assert.Equal(new ContactShade(Spot, 3f, 0.6f), shades[6]);

        foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            Assert.False(shades.Add(new Vector3(bad, 0f, 0f), 1f, 0.5f));
            Assert.False(shades.Add(new Vector3(0f, bad, 0f), 1f, 0.5f));
            Assert.False(shades.Add(new Vector3(0f, 0f, bad), 1f, 0.5f));
            Assert.False(shades.Add(Spot, bad, 0.5f));
            Assert.False(shades.Add(Spot, 1f, bad));
        }

        foreach (float bad in new[] { 0f, -0f, -1f, float.MinValue })
        {
            Assert.False(shades.Add(Spot, bad, 0.5f));
            Assert.False(shades.Add(Spot, 1f, bad));
        }

        Assert.Equal(7, shades.Count);
        Assert.Equal(0, shades.Dropped);
    }

    [Fact]
    public void A_Full_List_Refuses_And_Counts()
    {
        Assert.Equal(256, ContactShades.Capacity);

        ContactShades shades = new();
        for (int i = 0; i < 256; i++)
        {
            Assert.True(shades.Add(new Vector3(i, 0f, 0f), 1f, 0.5f));
        }

        Assert.Equal(256, shades.Count);
        Assert.Equal(0, shades.Dropped);

        Assert.False(shades.Add(Spot, 1f, 0.5f));
        Assert.Equal(1, shades.Dropped);

        Assert.False(shades.Add(Spot, 0f, 0.5f));
        Assert.False(shades.Add(Spot, 1f, 0f));
        Assert.False(shades.Add(Spot, float.NaN, 0.5f));
        Assert.False(shades.Add(new Vector3(float.NaN, 0f, 0f), 1f, 0.5f));
        Assert.Equal(1, shades.Dropped);

        Assert.False(shades.Add(Spot, 9f, 9f));
        Assert.Equal(2, shades.Dropped);
        Assert.Equal(256, shades.Count);
        Assert.Equal(new ContactShade(new Vector3(0f, 0f, 0f), 1f, 0.5f), shades[0]);
        Assert.Equal(new ContactShade(new Vector3(255f, 0f, 0f), 1f, 0.5f), shades[255]);

        shades.Clear();
        Assert.Equal(0, shades.Count);
        Assert.Equal(0, shades.Dropped);
        Assert.True(shades.Add(Spot, 2f, 0.25f));
        Assert.Equal(1, shades.Count);
        Assert.Equal(new ContactShade(Spot, 2f, 0.25f), shades[0]);
    }

    [Fact]
    public void Reading_Outside_Count_Throws()
    {
        ContactShades shades = new();
        AssertOutside(shades, 0);

        Assert.True(shades.Add(Spot, 1f, 0.5f));
        Assert.True(shades.Add(Spot, 1f, 0.5f));
        AssertOutside(shades, -1);
        AssertOutside(shades, 2);
        AssertOutside(shades, 256);
        AssertOutside(shades, int.MinValue);
        AssertOutside(shades, int.MaxValue);

        shades.Clear();
        AssertOutside(shades, 0);
        AssertOutside(shades, 1);
    }

    [Fact]
    public void Members_Allocate_Nothing()
    {
        ContactShades shades = new();
        float sum = 0f;
        Action frame = () =>
        {
            shades.Clear();
            for (int i = 0; i <= ContactShades.Capacity; i++)
            {
                shades.Add(Spot, 1f, 0.5f);
            }

            shades.Add(Spot, float.NaN, 0.5f);
            for (int i = 0; i < shades.Count; i++)
            {
                sum += shades[i].Radius;
            }

            sum += shades.Dropped;
        };

        AllocationAssert.AtMost(0, frame);
        Assert.True(sum > 0f);
    }

    [Fact]
    public void The_Prop_Renderer_Holds_One_Empty_List()
    {
        // The constructor only stores the Render, so none is needed here.
        PropRenderer renderer = new(null!);

        ContactShades shades = renderer.ContactShades;
        Assert.NotNull(shades);
        Assert.Same(shades, renderer.ContactShades);
        Assert.Equal(0, shades.Count);
    }

    private static void AssertOutside(ContactShades shades, int index) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = shades[index]; });
}

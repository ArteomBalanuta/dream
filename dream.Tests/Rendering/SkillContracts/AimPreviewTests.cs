using Dream.Rendering.SkillContracts;
using Dream.Tests.Utilities;
using Xunit;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Tests.Rendering.SkillContracts;

public sealed class AimPreviewTests
{
    [Fact]
    public void Default_Shows_Nothing()
    {
        Assert.Equal(AimPreview.None, default);
        Assert.False(default(AimPreview).Visible);
        Assert.False(AimPreview.None.Visible);
        Assert.Null(AimPreview.None.SkillKey);
        Assert.Null(AimPreview.None.Reason);

        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(AimVerdict)));
        Assert.Equal(["Possible", "Shortened", "Blocked"], Enum.GetNames<AimVerdict>());
        Assert.Equal([(AimVerdict)0, (AimVerdict)1, (AimVerdict)2], Enum.GetValues<AimVerdict>());
    }

    [Fact]
    public void Extreme_Numbers_Never_Throw()
    {
        foreach (float number in new[] { float.NaN, float.NegativeInfinity, float.PositiveInfinity, -1e30f, 1e30f })
        {
            var preview = new AimPreview(
                true, "skill.leap-slam", new Vector3(number), number, (AimVerdict)byte.MaxValue, "no");

            _ = preview.Equals(preview with { });
            Assert.NotEqual(AimPreview.None, preview);
            _ = preview.GetHashCode();
            Assert.NotEmpty(preview.ToString());
        }
    }

    [Fact]
    public void Members_Allocate_Nothing()
    {
        int seen = 0;

        AllocationAssert.AtMost(0, () =>
        {
            var preview = new AimPreview(
                true, "skill.leap-slam", Vector3.UnitX, 2.5f, AimVerdict.Blocked, "Something is in the way.");
            seen += preview.Visible && preview != AimPreview.None ? 1 : 0;
            seen += preview.Equals(preview with { Verdict = AimVerdict.Possible }) ? 0 : 1;
            seen += preview.GetHashCode() & 1;
        });

        Assert.True(seen > 0);
    }
}

using System.Text.Json;
using Dream.Assets;
using Dream.Rendering.Equipment;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Casts;

/// <summary>
/// Bolt is instant: the release pose stands in the first frame drawn after the cast, along the aim, and the figure
/// recovers. It does so with each kind of weapon and with bare hands, without letting go of a second grip.
/// </summary>
public sealed class BoltCastTests
{
    private const string Bolt = "skill.bolt";

    // Longer than the longest clip clip_format.json allows, so a recovery that comes at all is seen.
    private const float ClipLimit = 4f;

    // One item of each kind of actions.json, in the hand that holds it; both null is bare hands.
    public static TheoryData<string?, string?> EachKind => new()
    {
        { null, null },
        { "held.weapon.dagger", null },
        { "held.weapon.sword", null },
        { "held.weapon.mace", null },
        { "held.weapon.greatsword", null },
        { "held.weapon.axe", null },
        { "held.weapon.spear", null },
        { "held.weapon.staff", null },
        { "held.weapon.bow", null },
        { "held.weapon.sword", "held.shield.buckler" },
        { "held.tool.torch", null },
    };

    // The kinds that two hands hold: carry two-hand or staff. A bow's other hand draws the string and grips nothing.
    public static TheoryData<string> TwoHanded => new()
    {
        "held.weapon.greatsword", "held.weapon.axe", "held.weapon.spear", "held.weapon.staff",
    };

    private static void AssertReleaseAlong(string? main, List<CastRun.Frame> frames, float degrees)
    {
        CastRun.Frame first = frames[0];
        float error = CastMeasures.AimError(
            first.Cast, first.Without, CastMeasures.Aim(degrees), CastRun.StaffHead(main), first.Cast.MainHandInLeft);
        Assert.True(error <= CastMeasures.AimDegrees,
            $"Bolt with {main ?? "bare hands"} aimed {degrees} degrees from the facing: in the first frame the nearest hand or "
            + $"staff head that left its place is {error:F1} degrees off the aim (limit {CastMeasures.AimDegrees}; infinity: "
            + $"nothing moved by 2 px); {CastRun.Clips(first.Cast)}");
    }

    [AcceptanceTheory("R278")]
    [InlineData(0f)]
    [InlineData(45f)]
    [InlineData(-45f)]
    [InlineData(90f)]
    [InlineData(-90f)]
    public void R278_BoltsReleasePoseComesAtOnceAlongTheAimAndRecovers(float degrees)
    {
        List<CastRun.Frame> frames = CastRun.Of(null, null, Bolt, degrees, ClipLimit);
        AssertReleaseAlong(null, frames, degrees);

        // Recovered: the hands are back within half of what would still count as another pose.
        float nearest = frames.Skip(1).Min(f => CastMeasures.HandsApart(f.Cast, f.Without));
        Assert.True(nearest <= CastMeasures.OtherPose / 2f,
            $"Bolt does not recover within {ClipLimit} s: a hand stays {nearest / Figure.Pixel:F1} px from where it is "
            + $"without the cast (limit {CastMeasures.OtherPose / 2f / Figure.Pixel} px)");
    }

    [AcceptanceTheory("R279")]
    [MemberData(nameof(EachKind))]
    public void R279_BoltReleasesAlongTheAimWithEachKindAndBareHands(string? main, string? off)
    {
        const float degrees = 45f;
        AssertReleaseAlong(main, CastRun.Of(main, off, Bolt, degrees, MotionStage.Frame), degrees);
    }

    // The second grip comes with the manifest of the held item.
    [AcceptanceTheory("R279")]
    [MemberData(nameof(TwoHanded))]
    public void R279_BothHandsStayOnTheirGripsThroughBolt(string main)
    {
        List<CastRun.Frame> frames = CastRun.Of(main, null, Bolt, 45f, 2f);
        Assert.True(EquipmentCatalog.Shipped.TryGet(main, out var item) && item.SecondHand is not null,
            $"the catalogue has no second grip for {main}, so where the other hand belongs is unknown");

        for (int i = 0; i < frames.Count; i++)
        {
            float off = CastMeasures.OffGrip(frames[i].Cast, item!.SecondHand!.Value);
            Assert.True(off <= Figure.Pixel,
                $"Bolt with {main}: in frame {i} the other hand is {off / Figure.Pixel:F1} px from the second grip "
                + $"(limit 1 px); {CastRun.Clips(frames[i].Cast)}");
        }
    }

    [Fact]
    public void TheRows_HoldEveryKindOfTheActionTable()
    {
        using JsonDocument table = JsonDocument.Parse(File.ReadAllText(AssetPaths.Animation("actions.json")));
        JsonElement items = table.RootElement.GetProperty("items");
        IEnumerable<string> held = EachKind.SelectMany(row => row.OfType<string>())
            .Select(id => items.GetProperty(id).GetString()!);

        Assert.Equal(
            table.RootElement.GetProperty("kinds").EnumerateObject().Select(k => k.Name).Order(),
            held.Append("unarmed").Distinct().Order());
    }
}

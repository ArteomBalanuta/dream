using Dream.Tests.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Fire;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R102_ThePlayerIsMarkedOnTheGroundTests
{
    [WorldLookFact("R102")]
    public void The_Ground_At_The_Players_Feet_Carries_A_Mark()
    {
        Ring ground = Ring.Filled(new Vector3(0.2f));
        Assert.True(MarkMeasures.IsMarked(ground.Painted(new Vector3(0.2f, 0.15f, 0f), 3), ground, ground), "R102: the measure accepts a golden ring");
        Assert.False(MarkMeasures.IsMarked(ground.Painted(new Vector3(-0.1f), 3), ground, ground), "R102: the measure refuses a shade");
        Assert.False(MarkMeasures.IsMarked(ground, ground, ground), "R102: the measure refuses bare ground");

        var seen = MarkRun.For("R102").Player;
        // A new flat billboard at the feet or a changed picture of the ground, at noon or at midnight.
        Assert.True(seen.Any(p => p.FlatSprites > 0 || MarkMeasures.IsMarked(p.With, p.Without, p.WithoutLater)),
            "R102: looked for a mark on the ground at the player's feet (ground brighter than without the player in 4 of the 5 "
            + "directions the body does not cover, or a flat billboard), measured "
            + string.Join(", ", seen.Select(p => $"{MarkMeasures.MarkedSectors(p.With, p.Without, p.WithoutLater)} directions and {p.FlatSprites} billboards at {p.Hour} h")));
    }
}

using Dream.Tests.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Fire;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R103_TheTargetIsMarkedOnTheGroundTests
{
    [WorldLookFact("R103")]
    public void The_Actor_In_Focus_Has_A_Mark_Of_Its_Own()
    {
        Ring ground = Ring.Filled(new Vector3(0.2f));
        Ring gold = ground.Painted(new Vector3(0.2f, 0.15f, 0f), 3);
        Ring red = ground.Painted(new Vector3(0.3f, 0f, 0f), 6);
        Assert.True(MarkMeasures.ChangedSectors(red, ground) >= 3, "R103: the measure accepts a red ring");
        Assert.True(MarkMeasures.ChangedSectors(ground, ground) == 0, "R103: the measure refuses an unchanged ground");
        Assert.True(MarkMeasures.Differ(MarkMeasures.Look(red, ground), MarkMeasures.Look(gold, ground)), "R103: the measure tells a red ring from a golden one");
        Assert.False(MarkMeasures.Differ(MarkMeasures.Look(gold, ground), MarkMeasures.Look(gold, ground)), "R103: the measure refuses two rings alike");

        MarkRun run = MarkRun.For("R103");
        int changed = MarkMeasures.ChangedSectors(run.Focused, run.Unfocused);
        Assert.True(changed >= 3,
            $"R103: looked for a mark at the feet of the wolf in CombatFocus (the picture changed in 3 of 8 directions), measured {changed}");
        Assert.False(MarkMeasures.IsMarked(run.Unfocused, run.Empty, run.EmptyLater),
            $"R103: looked for no second mark without a focus, measured the ground at the wolf brighter in "
            + $"{MarkMeasures.MarkedSectors(run.Unfocused, run.Empty, run.EmptyLater)} directions than without the wolf");

        var player = run.Player.FirstOrDefault(p => p.Hour == 0f && MarkMeasures.IsMarked(p.With, p.Without, p.WithoutLater));
        Assert.True(player.With != null, "R103: looked for the player's mark at midnight to compare the target's with, found none");
        (Vector3 Colour, float Radius) target = MarkMeasures.Look(run.Focused, run.Unfocused);
        (Vector3 Colour, float Radius) own = MarkMeasures.Look(player.With!, player.Without);
        Assert.True(MarkMeasures.Differ(target, own),
            $"R103: looked for a target mark that differs from the player's, measured colour {target.Colour} at {target.Radius:0.00} m "
            + $"against {own.Colour} at {own.Radius:0.00} m");
    }
}

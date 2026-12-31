using Xunit;

namespace Dream.Tests.Acceptance.Motion.Casts;

/// <summary>
/// Mend has a cast of its own that is clearly different from Bolt's. A test can only measure how far apart the hands
/// are; whether the two casts read as two spells is for the user to judge on their film strips:
/// <c>python tools/ui-assets/pictures strip clip cast-mend</c> and <c>... strip clip cast-bolt</c>, and the same for the
/// <c>-full</c>, <c>-two-hand</c>, <c>-staff</c> and <c>-right</c> clips that actions.json names.
/// </summary>
public sealed class MendCastTests
{
    // One row for each carry of the action table: one hand, a full off hand, two hands, a staff and a bow.
    [AcceptanceTheory("R280")]
    [InlineData("held.weapon.sword", null)]
    [InlineData("held.weapon.sword", "held.shield.buckler")]
    [InlineData("held.weapon.greatsword", null)]
    [InlineData("held.weapon.staff", null)]
    [InlineData("held.weapon.bow", null)]
    public void R280_MendsPoseIsAnotherThanBolts(string main, string? off)
    {
        // Bolt's main moment is its release, the first frame. Mend's is where its hands are farthest from the same
        // figure without the cast, within the 2 s a one-shot cast has ended in.
        CastRun.Frame bolt = CastRun.Of(main, off, "skill.bolt", 0f, MotionStage.Frame)[0];
        CastRun.Frame mend = CastRun.Of(main, off, "skill.mend", 0f, 2f)
            .MaxBy(f => CastMeasures.HandsApart(f.Cast, f.Without));
        string carry = off is null ? main : $"{main} and {off}";

        float released = CastMeasures.HandsApart(bolt.Cast, bolt.Without);
        Assert.True(released >= Figure.Visible, $"Bolt with {carry} moves no hand by 2 px in its first frame");

        float gesture = CastMeasures.HandsApart(mend.Cast, mend.Without);
        Assert.True(gesture >= Figure.Visible, $"Mend with {carry} never moves a hand by 2 px");

        float apart = CastMeasures.HandsApart(bolt.Cast, mend.Cast);
        Assert.True(apart >= CastMeasures.OtherPose,
            $"with {carry} the hands of Mend and Bolt are at most {apart / Figure.Pixel:F1} px apart at their main moments "
            + $"(limit 10 px); Mend {CastRun.Clips(mend.Cast)}, Bolt {CastRun.Clips(bolt.Cast)}");
    }
}

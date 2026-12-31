using Dream.Multiplayer.Protocol;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Casts;

/// <summary>
/// Another player's Cleave, Bolt and Mend play from the cast event a client receives today, with the protocol as it
/// is (the encoded messages themselves are held by R003's tests).
/// </summary>
public sealed class RemoteCastTests
{
    [AcceptanceTheory("R284", Timeout = 90_000)]
    [InlineData("skill.cleave", "cleave")]
    [InlineData("skill.bolt", "cast-bolt")]
    [InlineData("skill.mend", "cast-mend")]
    public async Task R284_AnotherPlayersCastPlaysFromTheCastEvent(string skill, string clip)
    {
        Assert.Equal(23, TransportEnvelope.CurrentProtocolVersion);

        await using CastScene scene = await CastScene.OpenAsync();
        (Figure before, List<Figure> after) = await scene.CastAsync(skill);

        // actions.json names the clips of a skill: the name itself, or with the carry behind it.
        static bool Is(string? name, string clip) => name == clip || name?.StartsWith(clip + "-", StringComparison.Ordinal) == true;
        Assert.True(after.Any(f => Is(f.Report.Clip, clip) || Is(f.Report.UpperClip, clip)),
            $"the other player's {skill} never plays {clip}; the clips drawn were "
            + string.Join(", ", after.Select(f => $"{f.Report.Clip}/{f.Report.UpperClip}").Distinct()));

        float gesture = after.Max(f => CastMeasures.HandsApart(before, f));
        Assert.True(gesture >= CastMeasures.OtherPose,
            $"the other player's {skill} moves no hand farther than {gesture / Figure.Pixel:F1} px (limit 10 px)");
    }
}

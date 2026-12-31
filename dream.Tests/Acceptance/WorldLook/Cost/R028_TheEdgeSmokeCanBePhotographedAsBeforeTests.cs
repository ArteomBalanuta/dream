using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Cost;

// R028: pictures of the violet smoke before and after go to the user. A test cannot see that they went, so it looks for
// what makes a picture of "before" possible: one value that holds the change (MistLook.EdgeLoudness).
public sealed class R028_TheEdgeSmokeCanBePhotographedAsBeforeTests
{
    [WorldLookFact("R028")]
    public void The_Loudness_Of_The_Smoke_Is_One_Value_That_Differs_From_Todays()
    {
        const string Looked = "R028: looked for MistLook.EdgeLoudness with a value that differs from today's (1, or that at night)";
        Type? mist = Late.Find("MistLook");
        Assert.True(mist != null, $"{Looked}; the game has no type MistLook");

        MistValue.Read loudness = MistValue.Of("R028", mist!, "EdgeLoudness");

        Assert.True(
            MistValue.DiffersFromToday(loudness),
            $"{Looked}; night [{string.Join(", ", loudness.Night)}], noon [{string.Join(", ", loudness.Noon)}]");
    }

    [WorldLookFact("R028")]
    public void The_Measure_Accepts_A_Quieter_Smoke_And_Refuses_Todays()
    {
        Assert.True(MistValue.DiffersFromToday(new MistValue.Read([1d], [0.5d])));
        Assert.True(MistValue.DiffersFromToday(new MistValue.Read([0.6d], [0.6d])));
        Assert.False(MistValue.DiffersFromToday(new MistValue.Read([1d], [1d])));
        Assert.False(MistValue.DiffersFromToday(new MistValue.Read([double.NaN], [0.5d])));
    }
}

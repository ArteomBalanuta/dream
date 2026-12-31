using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Cost;

// R027: pictures of the war mist before and after go to the user. A test cannot see that they went, so it looks for what
// makes a picture of "before" possible: one value that holds the change (MistLook.Veil).
public sealed class R027_TheWarMistCanBePhotographedAsBeforeTests
{
    [WorldLookFact("R027")]
    public void The_Veil_By_Day_Is_One_Value_That_Differs_From_Todays()
    {
        const string Looked = "R027: looked for MistLook.Veil with a value by day that differs from that at night, which is today's";
        Type? mist = Late.Find("MistLook");
        Assert.True(mist != null, $"{Looked}; the game has no type MistLook");

        MistValue.Read veil = MistValue.Of("R027", mist!, "Veil");

        // One number that does not follow the time is the day's own: that the night stays as it was is R024's.
        bool differs = veil.Night.Length > 1 || veil.Noon.Length > 1
            ? MistValue.DiffersFromNight(veil)
            : MistValue.DiffersFromToday(veil);
        Assert.True(differs, $"{Looked}; night [{string.Join(", ", veil.Night)}], noon [{string.Join(", ", veil.Noon)}]");
    }

    [WorldLookFact("R027")]
    public void The_Measure_Accepts_A_Thinner_Day_And_Refuses_An_Unchanged_One()
    {
        Assert.True(MistValue.DiffersFromNight(new MistValue.Read([1d, 0.8d], [0.4d, 0.8d])));
        Assert.False(MistValue.DiffersFromNight(new MistValue.Read([1d, 0.8d], [1d, 0.8d])));
        Assert.False(MistValue.DiffersFromNight(new MistValue.Read([], [])));
        Assert.True(MistValue.DiffersFromToday(new MistValue.Read([0.4d], [0.4d])));
        Assert.False(MistValue.DiffersFromToday(new MistValue.Read([1d], [1d])));
    }
}

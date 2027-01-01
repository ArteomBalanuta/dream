using Xunit;
using Existing = Dream.Tests.Acceptance.WorldLook.Places.R015_PlayerCanBeToldFromGroundTests;

namespace Dream.Tests.Acceptance.WorldLook.Places;

// Players mostly wear what they have found so far: parts of sets, pieces of several, a cloak over them. Judged by the
// same bar and the same named pairs as the full sets.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R015_MixedOutfitsCanBeToldFromGroundTests
{
    private const string Id = "R015";

    [WorldLookFact(Id)]
    public void InThePictureAtNoonAMixedOutfitStandsOutFromEveryGround()
    {
        NoonScene.Data data = NoonScene.GetMixed();
        Assert.True(data.StageError == null, $"{Id}: the stage could not be used: {data.StageError}");
        Assert.True(data.FigureError == null, $"{Id}: the player could not be looked at: {data.FigureError}");
        int expected = NoonScene.Grounds.Length * NoonScene.Mixed.Length;
        Assert.True(data.Players.Count == expected, $"{Id}: {data.Players.Count} of the {expected} readings were taken");
        string measured = string.Join(", ", data.Players.Select(Existing.Describe));
        Console.WriteLine($"{Id}: {measured}");

        List<string> faults = Existing.Faults(data.Players);
        faults.AddRange(Existing.Unseen(data.Players, NoonScene.Mixed));
        Assert.True(faults.Count == 0,
            $"{Id}: at noon (picture): {string.Join("; ", faults)}. Measured {measured}");
    }
}

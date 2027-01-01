using Dream.Tests.Acceptance.NewSkills.Support.Order;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R107_AssetsStayInsideTheLimitsTests
{
    // world-look: "The 16 MB limit of dream/ui holds"; decimal megabytes, as check_loader.py of the base counts.
    private const long UiLimit = 16_000_000;

    // graphics-overhaul: all new assets together add at most 60 MB to a bundle. "A small part" of that for this system is
    // at most a sixth (own reading).
    private const long OwnLimit = 60_000_000 / 6;

    [NewSkillsAcceptanceFact("R107")]
    public void AssetsOfThisSystemStayInsideBothLimits()
    {
        Dictionary<string, long> sizes = History.TrackedSizes("R107");
        List<Commit> own = History.Own(History.SinceStart("R107"));
        Assert.True(own.Count > 0, "R107: no commit of this system was found");
        Assert.True(Ui(sizes) > 0, "R107: dream/ui holds no tracked file");

        // The measures refuse what is too large.
        Assert.False(Ui(new Dictionary<string, long> { ["dream/ui/a.png"] = UiLimit + 1 }) <= UiLimit, "R107: the measure of dream/ui refuses nothing");
        Commit big = new("x", ["y"], "add", [new Change('A', "dream/audio/sfx/huge.wav")]);
        Assert.False(Added([big], new Dictionary<string, long> { ["dream/audio/sfx/huge.wav"] = OwnLimit + 1 }) <= OwnLimit,
            "R107: the measure of the new files refuses nothing");

        long ui = Ui(sizes);
        long added = Added(own, sizes);
        Assert.True(ui <= UiLimit, $"R107: dream/ui holds {ui} bytes, more than {UiLimit}");
        Assert.True(added <= OwnLimit, $"R107: the asset files this system added hold {added} bytes, more than {OwnLimit}");
    }

    private static long Ui(IReadOnlyDictionary<string, long> sizes) =>
        sizes.Where(f => f.Key.StartsWith("dream/ui/", StringComparison.Ordinal)).Sum(f => f.Value);

    // What the own commits added to the game's folder and is still there, sources apart: that is what a bundle carries.
    private static long Added(IEnumerable<Commit> own, IReadOnlyDictionary<string, long> sizes) =>
        own.SelectMany(c => c.Changes)
            .Where(c => c.Status == 'A' && c.Path.StartsWith("dream/", StringComparison.Ordinal)
                && !c.Path.EndsWith(".cs", StringComparison.Ordinal))
            .Select(c => c.Path).Distinct()
            .Sum(path => sizes.GetValueOrDefault(path));
}

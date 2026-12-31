using Dream.Tests.Acceptance.NewSkills.Support.Ground;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R123_NoSharedMeansIsBuiltTwiceTests
{
    [NewSkillsAcceptanceFact("R123")]
    public void ThisSystemBuildsNoPoolDecalRibbonOrLightMeansOfItsOwn()
    {
        Assert.True(Means.Judges(), "R123: the measure does not tell a second means from a use of the shared one");
        IReadOnlyList<(string Path, string Text)> files = OwnWork.SourceFiles("R123");
        Assert.True(files.Count > 0, "R123: this system's own commits touch no source file of the game");
        string[] own = [.. files.SelectMany(file => Means.OwnMeans(file.Path, file.Text))];
        Assert.True(own.Length == 0, $"R123: looked for means built a second time in {files.Count} files, found: {string.Join("; ", own)}");
    }
}

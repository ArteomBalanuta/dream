using System.Globalization;
using System.Text.RegularExpressions;
using Dream.Tests.Integration;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

// What the sources of the effects must not hold.
public class SkillEffectsBoundaryTests
{
    private static readonly (string Name, string Text)[] Sources =
    [
        .. Directory.EnumerateFiles(
                Path.Combine(RepoRoot.Find(), "dream", "Rendering", "SkillEffects"), "*.cs", SearchOption.AllDirectories)
            .Select(path => (Path.GetFileName(path), File.ReadAllText(path)))
    ];

    [Fact]
    public void The_Effects_Own_No_Means_Of_The_Game()
    {
        Assert.NotEmpty(Sources);
        Assert.All(Sources, source =>
        {
            foreach (string means in new[]
            {
                "GL.", "Dream.Client", "FxParticlePool", "ArrayPool", "ObjectPool", "FxRenderer", "FxFlashList",
                "ScreenKick", "KickMotion", "LookSettings", "IGameAudio", "SoundId"
            })
            {
                Assert.False(source.Text.Contains(means, StringComparison.Ordinal), $"{source.Name} names {means}");
            }
        });
    }

    [Fact]
    public void Only_One_File_Chooses_The_Cells()
    {
        Assert.All(Sources, source =>
        {
            if (source.Name != "SkillCells.cs")
            {
                Assert.False(source.Text.Contains("FxFrame.Ash0", StringComparison.Ordinal), source.Name);
            }

            if (source.Name == "FrostNovaLook.cs")
            {
                Assert.DoesNotContain("FxFrame.Bolt0", source.Text, StringComparison.Ordinal);
                Assert.DoesNotContain("FxFrame.Halo", source.Text, StringComparison.Ordinal);
            }

            // No cell of the atlas to come.
            Assert.DoesNotContain("FxCells", source.Text, StringComparison.Ordinal);
            foreach (Match cell in Regex.Matches(source.Text, @"(?:Cell\s*=|\(FxFrame\))\s*(\d+)"))
            {
                Assert.True(int.Parse(cell.Groups[1].Value, CultureInfo.InvariantCulture) <= 31, $"{source.Name}: {cell.Value}");
            }
        });
    }
}

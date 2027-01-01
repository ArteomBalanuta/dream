using Dream.Application;
using Dream.Assets;
using Dream.Rendering.Ui;
using Dream.Server;
using Dream.Simulation.Content;
using Xunit;

namespace Dream.Tests.Application;

public sealed class ContentValidateCliTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("validate-content-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_temp, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static (int Exit, string Out, string Err) Run(params string[] args)
    {
        StringWriter output = new();
        StringWriter error = new();
        int exit = ContentValidateCli.Run(args, output, error);
        return (exit, output.ToString(), error.ToString());
    }

    // A copy of the shipped content that a test can break.
    private string CopyShipped()
    {
        string dir = Path.Combine(_temp, "content");
        Directory.CreateDirectory(dir);
        foreach (string file in Directory.GetFiles(ContentCatalog.ShippedDirectory, "*.json"))
        {
            File.Copy(file, Path.Combine(dir, Path.GetFileName(file)));
        }

        return dir;
    }

    private static void Replace(string dir, string file, string from, string to)
    {
        string path = Path.Combine(dir, file);
        string text = File.ReadAllText(path);
        Assert.Contains(from, text);
        File.WriteAllText(path, text.Replace(from, to));
    }

    [Fact]
    public void ShippedContent_ExitsZeroAndPrintsTheSummary()
    {
        (int exit, string output, string err) = Run();

        Assert.Equal(0, exit);
        Assert.Equal(string.Empty, err);
        Assert.Contains("ok: digest=" + ContentCatalog.Shipped.ContentDigest, output);
        Assert.Contains($"items={ContentCatalog.Shipped.Items.Count} ", output);
        Assert.Matches(@"\(\d+ ms\)", output);
    }

    // The warnings follow the sprite table, so this holds whichever icons exist.
    [Fact]
    public void Every_Skill_Without_A_Sprite_Is_Named()
    {
        Assert.True(UiSpriteTable.TryLoad(AssetPaths.UiDirectory, out UiSpriteTable? sprites, out string error), error);

        (int exit, string output, string err) = Run();

        Assert.Equal(0, exit);
        Assert.Equal(string.Empty, err);
        Assert.Contains("skills=11 ", output);
        string[] expected = ContentCatalog.Shipped.Skills
            .Where(skill => !sprites!.Contains(skill.IconKey))
            .Select(skill => $"warning: skill '{skill.Key}' has no sprite for iconKey '{skill.IconKey}'")
            .ToArray();
        string[] actual = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => line.StartsWith("warning: skill ", StringComparison.Ordinal))
            .ToArray();
        Assert.Equal(expected, actual);
    }

    // The eight new skills wait for their icon sheet. Until it ships they are the only names without a sprite, so strict
    // refuses the shipped content for them alone. With the sheet this list goes, and strict exits zero again.
    private static readonly string[] SkillsWaitingForTheirIcon =
    [
        "skill.whirlwind",
        "skill.leap-slam",
        "skill.ground-slam",
        "skill.dash-strike",
        "skill.multishot",
        "skill.falling-star",
        "skill.frost-nova",
        "skill.war-cry",
    ];

    [Fact]
    public void ShippedContent_LacksOnlyTheSpritesOfTheEightNewSkills()
    {
        (int exit, string output, _) = Run("--strict");

        string[] warnings = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => line.Contains("warning:", StringComparison.Ordinal))
            .ToArray();
        Assert.Equal(SkillsWaitingForTheirIcon.Select(key => $"warning: skill '{key}' has no sprite for iconKey '{key}'"), warnings);
        Assert.Equal(ServerBootstrap.ContentInvalidExitCode, exit);
    }

    [Fact]
    public void ShippedContent_WithIconsForTheNewSkills_HasEverySprite_SoStrictExitsZero()
    {
        string dir = CopyShipped();
        foreach (string key in SkillsWaitingForTheirIcon)
        {
            Replace(dir, "skills.json", $"\"iconKey\": \"{key}\"", "\"iconKey\": \"skill.cleave\"");
        }

        (int exit, string output, _) = Run("--dir", dir, "--strict");

        Assert.DoesNotContain("warning:", output);
        Assert.Equal(0, exit);
    }

    [Fact]
    public void LootReferencingAMissingItem_ExitsEightNamingLootJson()
    {
        string dir = CopyShipped();
        Replace(dir, "loot.json", "\"gear.leather-cap\"", "\"gear.no-such-item\"");

        (int exit, string output, string err) = Run("--dir", dir);

        Assert.Equal(ServerBootstrap.ContentInvalidExitCode, exit);
        Assert.Contains("loot.json", err);
        Assert.DoesNotContain("ok:", output);
    }

    [Fact]
    public void MissingSkillIcon_WarnsAndExitsZero_ButStrictExitsEight()
    {
        string dir = CopyShipped();
        Replace(dir, "skills.json", "\"iconKey\": \"skill.cleave\"", "\"iconKey\": \"skill.no-such-icon\"");

        (int exit, string output, _) = Run("--dir", dir);
        Assert.Equal(0, exit);
        Assert.Contains("warning: skill 'skill.cleave' has no sprite for iconKey 'skill.no-such-icon'", output);

        (int strictExit, string strictOutput, _) = Run("--dir", dir, "--strict");
        Assert.Equal(ServerBootstrap.ContentInvalidExitCode, strictExit);
        Assert.Contains("warning:", strictOutput);
    }

    [Fact]
    public void UnreadableUiDirectory_WarnsInsteadOfFailing()
    {
        (int exit, string output, _) = Run("--ui", Path.Combine(_temp, "no-ui"));

        Assert.Equal(0, exit);
        Assert.Contains("warning: ui sprites not checked", output);
    }

    [Theory]
    [InlineData("--dir", "--strict")]
    [InlineData("--ui", "--strict")]
    [InlineData("--dir", "--ui")]
    public void OptionValueStartingWithDashes_IsAUsageError_NotAPath(string option, string next)
    {
        (int exit, string output, string err) = Run(option, next);

        Assert.Equal(1, exit);
        Assert.Contains("needs a value", err);
        Assert.Contains("usage:", err);
        Assert.Equal(string.Empty, output);
    }

    [Theory]
    [InlineData("--bogus")]
    [InlineData("--dir")]
    [InlineData("extra")]
    public void UnknownFlagOrMissingValue_ExitsOneWithUsage(string arg)
    {
        (int exit, string output, string err) = Run(arg);

        Assert.Equal(1, exit);
        Assert.Contains("usage:", err);
        Assert.Equal(string.Empty, output);
    }

    [Fact]
    public void TrySelectProcessMode_MapsTheFlag()
    {
        Assert.True(Program.TrySelectProcessMode(["--validate-content", "--strict"], out ProcessMode mode, out _, out _));
        Assert.Equal(ProcessMode.ValidateContent, mode);

        Assert.False(Program.TrySelectProcessMode(["--validate-contents"], out _, out _, out string? message));
        Assert.Contains("--validate-content", message);
    }
}

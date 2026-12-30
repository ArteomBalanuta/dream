using System.Linq;
using System.Text.Json;
using Dream.Tests.Integration;
using Xunit;

namespace Dream.Tests.Rendering.Contracts;

public class ActionTableContractTests
{
    private static readonly JsonElement Root = Load();

    private static string TablePath => Path.Combine(RepoRoot.Find(), "dream", "animations", "actions.json");

    private static JsonElement Load()
    {
        if (!File.Exists(TablePath))
        {
            return default;
        }

        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(TablePath));
        return document.RootElement.Clone();
    }

    private static JsonElement Section(string name)
    {
        Assert.True(Root.ValueKind == JsonValueKind.Object, "dream/animations/actions.json is missing");
        return Root.GetProperty(name);
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) ? value.GetString() : null;

    private static string[] Swings(JsonElement kind) =>
        kind.GetProperty("swings").EnumerateArray().Select(swing => swing.GetString()!).ToArray();

    private static string[] Pair(string kind) => [$"attack-{kind}-1", $"attack-{kind}-2"];

    [Theory]
    [InlineData("unarmed", "one-hand", null, null)]
    [InlineData("dagger", "one-hand", "hold-dagger", null)]
    [InlineData("one-hand-blade", "one-hand", "hold-one-hand", null)]
    [InlineData("one-hand-heavy", "one-hand", "hold-one-hand", null)]
    [InlineData("two-hand-blade", "two-hand", "hold-two-hand", "hold-two-hand-shoulder")]
    [InlineData("two-hand-heavy", "two-hand", "hold-two-hand", "hold-two-hand-shoulder")]
    [InlineData("spear", "two-hand", "hold-spear", "hold-spear-one")]
    [InlineData("staff", "staff", "hold-staff", "hold-staff-one")]
    [InlineData("bow", "bow", "hold-bow", "hold-bow-one")]
    [InlineData("shield", "one-hand", "hold-shield", null)]
    [InlineData("light", "one-hand", "hold-light", null)]
    public void Kinds_HaveTheirCarryAndHolds(string name, string carry, string? hold, string? holdFull)
    {
        JsonElement kind = Section("kinds").GetProperty(name);
        Assert.Equal(carry, Text(kind, "carry"));
        Assert.Equal(hold, Text(kind, "hold"));
        Assert.Equal(holdFull, Text(kind, "holdFull"));
        Assert.Equal(name == "bow" ? "left" : null, Text(kind, "hand"));
        Assert.Equal(name == "light" ? "hold-lantern" : null, Text(kind, "holdHanging"));
        string[] swings = name switch
        {
            "shield" => [],
            "bow" => ["attack-bow"],
            "light" => Pair("one-hand-heavy"),
            _ => Pair(name),
        };
        Assert.Equal(swings, Swings(kind));
    }

    [Fact]
    public void Kinds_AreElevenAndEveryNamedKindExists()
    {
        Assert.Equal("dream.actions/1", Section("schema").GetString());
        string[] kinds = Section("kinds").EnumerateObject().Select(kind => kind.Name).ToArray();
        Assert.Equal(11, kinds.Length);
        Assert.All(Section("items").EnumerateObject(), item => Assert.Contains(item.Value.GetString(), kinds));
    }

    [Theory]
    [InlineData("skill.bolt", "one-hand=cast-bolt full=cast-bolt-full two-hand=cast-bolt-two-hand staff=cast-bolt-staff bow=cast-bolt-right aim=True")]
    [InlineData("skill.mend", "one-hand=cast-mend full=cast-mend-full two-hand=cast-mend-two-hand staff=cast-mend-two-hand bow=cast-mend-right")]
    [InlineData("skill.cleave", "any=cleave guard=True")]
    public void Skills_HaveTheirClips(string key, string expected)
    {
        IEnumerable<string> row = Section("skills").GetProperty(key).EnumerateObject()
            .Select(entry => $"{entry.Name}={entry.Value}");
        Assert.Equal(expected, string.Join(' ', row));
    }

    [Fact]
    public void Skills_AreThoseOfTheShippedContent()
    {
        string path = Path.Combine(RepoRoot.Find(), "dream", "config", "content", "skills.json");
        using JsonDocument content = JsonDocument.Parse(File.ReadAllText(path));
        IEnumerable<string> shipped = content.RootElement.GetProperty("skills").EnumerateArray()
            .Select(skill => skill.GetProperty("key").GetString()!);

        Assert.Equal(shipped.Order(StringComparer.Ordinal),
            Section("skills").EnumerateObject().Select(skill => skill.Name).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("dagger", "weapon.dagger")]
    [InlineData("one-hand-blade", "weapon.sword weapon.short-sword weapon.iron-blade tool.blade")]
    [InlineData("one-hand-heavy", "weapon.hand-axe weapon.mace tool.builder")]
    [InlineData("two-hand-blade", "weapon.greatsword")]
    [InlineData("two-hand-heavy", "weapon.axe weapon.hammer tool.maul")]
    [InlineData("spear", "weapon.spear")]
    [InlineData("staff", "weapon.staff weapon.bone-staff")]
    [InlineData("bow", "weapon.bow weapon.short-bow")]
    [InlineData("shield", "shield.buckler shield.kite shield.tower")]
    [InlineData("light", "tool.torch tool.lantern gear.ward-lantern")]
    public void Items_HaveTheKindOfTheDecision(string kind, string ids)
    {
        foreach (string id in ids.Split(' '))
        {
            Assert.Equal(kind, Section("items").GetProperty($"held.{id}").GetString());
        }
    }

    [Fact]
    public void Items_AreTheShippedHeldIds()
    {
        string path = Path.Combine(RepoRoot.Find(), "dream", "config", "content", "items.json");
        string[] shipped = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(path), "\"(held\\.[a-z0-9.-]+)\"")
            .Select(match => match.Groups[1].Value)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();
        string[] listed = Section("items").EnumerateObject().Select(item => item.Name).ToArray();

        Assert.Equal(23, listed.Length);
        Assert.Equal(shipped, listed.Order(StringComparer.Ordinal));
        Assert.DoesNotContain("held.generic", listed);
    }

    [Fact]
    public void Clips_AreTheOnesTheMotionDesignCounts()
    {
        JsonElement[] kinds = Section("kinds").EnumerateObject().Select(kind => kind.Value).ToArray();
        string[] holds = kinds
            .SelectMany(kind => new[] { Text(kind, "hold"), Text(kind, "holdFull"), Text(kind, "holdHanging") })
            .OfType<string>().Distinct().ToArray();
        string[] swings = kinds.SelectMany(Swings).Distinct().ToArray();
        string[] casts = Section("skills").EnumerateObject()
            .SelectMany(skill => skill.Value.EnumerateObject())
            .Where(entry => entry.Value.ValueKind == JsonValueKind.String)
            .Select(entry => entry.Value.GetString()!)
            .Distinct().ToArray();

        Assert.Equal(13, holds.Length);
        Assert.Equal(17, swings.Length);
        // Seven casts, the two mirrored ones and Cleave.
        Assert.Equal(10, casts.Length);
        Assert.Contains("cleave", casts);
        Assert.Contains("cast-bolt-right", casts);
        Assert.Contains("cast-mend-right", casts);
    }

    [Fact]
    public void Table_IsSmallAndCopiedBesideTheGame()
    {
        string copied = Path.Combine(AppContext.BaseDirectory, "animations", "actions.json");

        Assert.True(File.Exists(copied), "actions.json is not in the output folder");
        Assert.InRange(new FileInfo(copied).Length, 1, 64_000);
    }
}

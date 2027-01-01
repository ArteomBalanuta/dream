using System.Globalization;
using System.Reflection;
using System.Text;
using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Xunit;

namespace Dream.Tests.Simulation.Content;

// What a row of skills.json must hold for its kind: the marks of its timeline and its measures. Every breach is a
// load error that names the file, the path and the reason.
public sealed class SkillContentRulesTests
{
    private const string Cleave =
        """{"key":"skill.cleave","displayName":"Cleave","description":"d","iconKey":"skill.cleave","kind":"MeleeArc","manaCost":5,"cooldownTicks":96,"range":3.5,"arcDegrees":120,"damagePercent":80,"marks":[{"at":8,"is":"StrikeBegin"},{"at":14,"is":"StrikeEnd"},{"at":30,"is":"End"}]}""";

    private const string Bolt =
        """{"key":"skill.bolt","displayName":"Bolt","description":"d","iconKey":"skill.bolt","kind":"RangedBolt","manaCost":10,"cooldownTicks":64,"range":18,"damagePercent":120}""";

    private const string Mend =
        """{"key":"skill.mend","displayName":"Mend","description":"d","iconKey":"skill.mend","kind":"SelfHeal","manaCost":15,"cooldownTicks":320,"healAmount":35}""";

    private const string Whirlwind =
        """{"key":"skill.whirlwind","displayName":"Whirlwind","description":"d","iconKey":"skill.whirlwind","kind":"MeleeSpin","manaCost":15,"cooldownTicks":384,"damagePercent":70,"radius":3,"lockTicks":52,"marks":[{"at":10,"is":"Strike"},{"at":30,"is":"Strike"},{"at":52,"is":"SpinEnd"},{"at":72,"is":"End"}]}""";

    private const string LeapSlam =
        """{"key":"skill.leap-slam","displayName":"Leap Slam","description":"d","iconKey":"skill.leap-slam","kind":"LeapStrike","manaCost":15,"cooldownTicks":512,"damagePercent":130,"range":7,"radius":2.5,"lockTicks":50,"marks":[{"at":10,"is":"Depart"},{"at":16,"is":"HoldBegin"},{"at":40,"is":"HoldEnd"},{"at":50,"is":"Arrive"},{"at":75,"is":"End"}]}""";

    private const string GroundSlam =
        """{"key":"skill.ground-slam","displayName":"Ground Slam","description":"d","iconKey":"skill.ground-slam","kind":"GroundWave","manaCost":15,"cooldownTicks":384,"damagePercent":120,"range":8,"width":2.4,"height":2,"lockTicks":20,"marks":[{"at":20,"is":"Strike"},{"at":44,"is":"WaveEnd"},{"at":48,"is":"End"}]}""";

    private const string DashStrike =
        """{"key":"skill.dash-strike","displayName":"Dash Strike","description":"d","iconKey":"skill.dash-strike","kind":"DashStrike","manaCost":10,"cooldownTicks":320,"damagePercent":110,"range":5,"width":2,"height":1.5,"lockTicks":21,"marks":[{"at":5,"is":"Depart"},{"at":9,"is":"HoldBegin"},{"at":11,"is":"HoldEnd"},{"at":21,"is":"Arrive"},{"at":42,"is":"End"}]}""";

    private const string Multishot =
        """{"key":"skill.multishot","displayName":"Multishot","description":"d","iconKey":"skill.multishot","kind":"BoltFan","manaCost":15,"cooldownTicks":256,"damagePercent":80,"range":14,"bolts":5,"spreadDegrees":40,"width":1.8,"height":1.5,"flightTicks":8,"lockTicks":14,"marks":[{"at":14,"is":"Release"},{"at":40,"is":"End"}]}""";

    private const string FallingStar =
        """{"key":"skill.falling-star","displayName":"Falling Star","description":"d","iconKey":"skill.falling-star","kind":"FallingStar","manaCost":25,"cooldownTicks":768,"damagePercent":200,"range":16,"radius":3,"clearAbove":6,"lockTicks":32,"marks":[{"at":32,"is":"Release"},{"at":56,"is":"Impact"},{"at":60,"is":"End"}]}""";

    private const string FrostNova =
        """{"key":"skill.frost-nova","displayName":"Frost Nova","description":"d","iconKey":"skill.frost-nova","kind":"RingBurst","manaCost":20,"cooldownTicks":512,"damagePercent":100,"radius":5,"lockTicks":14,"marks":[{"at":14,"is":"Strike"},{"at":22,"is":"RingFull"},{"at":44,"is":"End"}]}""";

    private const string WarCry =
        """{"key":"skill.war-cry","displayName":"War Cry","description":"d","iconKey":"skill.war-cry","kind":"Shout","manaCost":20,"cooldownTicks":1280,"strengthenPercent":25,"strengthenTicks":640,"lockTicks":14,"marks":[{"at":14,"is":"Strike"},{"at":56,"is":"End"}]}""";

    private static string Shipped(string file) => File.ReadAllText(Path.Combine(ContentCatalog.ShippedDirectory, file));

    private static ContentCatalog Load(params string[] rows) => LoadFile(
        "{\"version\":1,\"skills\":[" + string.Join(",", rows) + "],\"defaultQuickbar\":[]}");

    private static ContentCatalog LoadFile(string skillsJson) =>
        ContentCatalog.Load(
            Shipped(ContentCatalog.ItemsFileName),
            Shipped(ContentCatalog.EnemiesFileName),
            Shipped(ContentCatalog.LootFileName),
            Shipped(ContentCatalog.SpawnsFileName),
            Shipped(ContentCatalog.NpcsFileName),
            skillsJson);

    private static SkillDefinition Single(string row) => Load(row).Skills.Single();

    private static string Change(string row, string from, string to)
    {
        Assert.Contains(from, row, StringComparison.Ordinal);
        return row.Replace(from, to, StringComparison.Ordinal);
    }

    private static string Add(string row, string property) => "{" + property + "," + row[1..];

    // The row stands second, so the index in the path is the row's own.
    private static void AssertRefused(string row, string path, string reason)
    {
        string first = row.Contains("\"key\":\"skill.mend\"", StringComparison.Ordinal) ? Bolt : Mend;
        ContentValidationException failure = Assert.Throws<ContentValidationException>(() => Load(first, row));

        Assert.StartsWith($"Invalid content in skills.json at $.skills[1].{path}: ", failure.Message, StringComparison.Ordinal);
        Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
    }

    public static TheoryData<string, string, string, string, string> Changes() => new()
    {
        // The marks of each kind, in their order, then End.
        { Cleave, "\"StrikeBegin\"", "\"Strike\"", "marks", "StrikeBegin, StrikeEnd, End" },
        { Cleave, "{\"at\":14,\"is\":\"StrikeEnd\"},", "", "marks", "StrikeBegin, StrikeEnd, End" },
        { Cleave, "{\"at\":30,\"is\":\"End\"}", "{\"at\":30,\"is\":\"Impact\"}", "marks", "StrikeBegin, StrikeEnd, End" },
        { Whirlwind, "{\"at\":10,\"is\":\"Strike\"},{\"at\":30,\"is\":\"Strike\"},", "", "marks", "1 to 6 Strike, SpinEnd, End" },
        { Whirlwind, "\"SpinEnd\"", "\"Strike\"", "marks", "1 to 6 Strike, SpinEnd, End" },
        {
            Whirlwind,
            "{\"at\":10,\"is\":\"Strike\"},",
            "{\"at\":1,\"is\":\"Strike\"},{\"at\":2,\"is\":\"Strike\"},{\"at\":3,\"is\":\"Strike\"},{\"at\":4,\"is\":\"Strike\"},{\"at\":5,\"is\":\"Strike\"},{\"at\":6,\"is\":\"Strike\"},{\"at\":10,\"is\":\"Strike\"},",
            "marks",
            "2 to 8 marks"
        },
        { LeapSlam, "\"HoldBegin\"", "\"Strike\"", "marks", "Depart, HoldBegin, HoldEnd, Arrive, End" },
        { GroundSlam, "\"WaveEnd\"", "\"RingFull\"", "marks", "Strike, WaveEnd, End" },
        { DashStrike, "{\"at\":11,\"is\":\"HoldEnd\"},", "", "marks", "Depart, HoldBegin, HoldEnd, Arrive, End" },
        { Multishot, "\"Release\"", "\"Strike\"", "marks", "Release, End" },
        { FallingStar, "\"Impact\"", "\"Strike\"", "marks", "Release, Impact, End" },
        { FrostNova, "\"RingFull\"", "\"WaveEnd\"", "marks", "Strike, RingFull, End" },
        { WarCry, "\"Strike\"", "\"Release\"", "marks", "Strike, End" },
        { WarCry, "{\"at\":14,\"is\":\"Strike\"},", "", "marks", "2 to 8 marks" },
        { Cleave, "\"at\":14", "\"at\":8", "marks[1].at", "above the mark before" },
        { Cleave, "\"at\":14", "\"at\":7", "marks[1].at", "above the mark before" },
        { Cleave, "\"at\":30", "\"at\":641", "marks[2].at", "outside the range 0..640" },
        { Cleave, "\"at\":8", "\"at\":-1", "marks[0].at", "outside the range 0..640" },
        { Cleave, "\"StrikeEnd\"", "\"Swing\"", "marks[1].is", "unknown mark" },
        { Cleave, "\"StrikeEnd\"", "\"strikeEnd\"", "marks[1].is", "unknown mark" },
        { Cleave, "\"StrikeEnd\"", "\"2\"", "marks[1].is", "unknown mark" },

        // The lock ends nowhere, on the first mark or on the last but one.
        { Whirlwind, "\"lockTicks\":52", "\"lockTicks\":30", "lockTicks", "the first mark or the last but one" },
        { Whirlwind, "\"lockTicks\":52", "\"lockTicks\":72", "lockTicks", "the first mark or the last but one" },
        { Whirlwind, "\"lockTicks\":52", "\"lockTicks\":640", "lockTicks", "the first mark or the last but one" },
        { Whirlwind, "\"lockTicks\":52", "\"lockTicks\":-1", "lockTicks", "outside the range 0..640" },
        { Whirlwind, "\"lockTicks\":52", "\"lockTicks\":641", "lockTicks", "outside the range 0..640" },

        // No skill overlaps itself, and a bolt arrives while its cast still stands.
        { Cleave, "\"cooldownTicks\":96", "\"cooldownTicks\":29", "cooldownTicks", "below the last mark" },
        { WarCry, "\"cooldownTicks\":1280", "\"cooldownTicks\":55", "cooldownTicks", "below the last mark" },
        { Multishot, "\"flightTicks\":8", "\"flightTicks\":27", "flightTicks", "after the End mark" },

        // A leap and a dash must be able to travel as their marks and range say.
        { LeapSlam, "\"range\":7", "\"range\":19", "marks", "motion" },
        { LeapSlam, "\"at\":40", "\"at\":48", "marks", "motion" },
        { DashStrike, "\"lockTicks\":21", "\"lockTicks\":5", "marks", "motion" },
        { DashStrike, "\"lockTicks\":21,", "", "marks", "motion" },

        // Each new measure inside its limits.
        { Whirlwind, "\"radius\":3", "\"radius\":64.5", "radius", "outside the range 0..64" },
        { Whirlwind, "\"radius\":3", "\"radius\":-1", "radius", "outside the range 0..64" },
        { Whirlwind, "\"radius\":3", "\"radius\":1e999", "radius", "finite number" },
        { GroundSlam, "\"width\":2.4", "\"width\":16.5", "width", "outside the range 0..16" },
        { GroundSlam, "\"height\":2", "\"height\":16.5", "height", "outside the range 0..16" },
        { Multishot, "\"bolts\":5", "\"bolts\":9", "bolts", "outside the range 1..8" },
        { Multishot, "\"bolts\":5", "\"bolts\":0", "bolts", "outside the range 1..8" },
        { Multishot, "\"bolts\":5", "\"bolts\":1.5", "bolts", "expected an integer" },
        { Multishot, "\"spreadDegrees\":40", "\"spreadDegrees\":181", "spreadDegrees", "outside the range 0..180" },
        { Multishot, "\"flightTicks\":8", "\"flightTicks\":65", "flightTicks", "outside the range 1..64" },
        { Multishot, "\"flightTicks\":8", "\"flightTicks\":0", "flightTicks", "outside the range 1..64" },
        { FallingStar, "\"clearAbove\":6", "\"clearAbove\":16.5", "clearAbove", "outside the range 0..16" },
        { WarCry, "\"strengthenPercent\":25", "\"strengthenPercent\":501", "strengthenPercent", "outside the range 1..500" },
        { WarCry, "\"strengthenPercent\":25", "\"strengthenPercent\":0", "strengthenPercent", "outside the range 1..500" },
        { WarCry, "\"strengthenTicks\":640", "\"strengthenTicks\":6401", "strengthenTicks", "outside the range 1..6400" },
        { WarCry, "\"strengthenTicks\":640", "\"strengthenTicks\":0", "strengthenTicks", "outside the range 1..6400" },

        // A demanded measure that is 0.
        { Whirlwind, "\"radius\":3", "\"radius\":0", "radius", "above 0" },
        { Whirlwind, "\"damagePercent\":70", "\"damagePercent\":0", "damagePercent", "above 0" },
        { LeapSlam, "\"range\":7", "\"range\":0", "range", "above 0" },
        { GroundSlam, "\"width\":2.4", "\"width\":0", "width", "above 0" },
        { DashStrike, "\"height\":1.5", "\"height\":0", "height", "above 0" },
        { FallingStar, "\"clearAbove\":6", "\"clearAbove\":0", "clearAbove", "above 0" }
    };

    public static TheoryData<string, string> Demanded() => new()
    {
        { Cleave, "marks" },
        { Whirlwind, "marks" },
        { Whirlwind, "radius" },
        { Whirlwind, "damagePercent" },
        { LeapSlam, "range" },
        { LeapSlam, "radius" },
        { LeapSlam, "damagePercent" },
        { GroundSlam, "range" },
        { GroundSlam, "width" },
        { GroundSlam, "height" },
        { GroundSlam, "damagePercent" },
        { DashStrike, "range" },
        { DashStrike, "width" },
        { DashStrike, "height" },
        { DashStrike, "damagePercent" },
        { Multishot, "range" },
        { Multishot, "width" },
        { Multishot, "height" },
        { Multishot, "bolts" },
        { Multishot, "flightTicks" },
        { Multishot, "damagePercent" },
        { FallingStar, "range" },
        { FallingStar, "radius" },
        { FallingStar, "clearAbove" },
        { FallingStar, "damagePercent" },
        { FrostNova, "radius" },
        { FrostNova, "damagePercent" },
        { WarCry, "strengthenPercent" },
        { WarCry, "strengthenTicks" }
    };

    public static TheoryData<string, string> Unwanted() => new()
    {
        { Bolt, "\"marks\":[]" },
        { Bolt, "\"lockTicks\":0" },
        { Bolt, "\"radius\":1" },
        { Mend, "\"marks\":[{\"at\":1,\"is\":\"End\"}]" },
        { Mend, "\"strengthenTicks\":1" },
        { Cleave, "\"lockTicks\":0" },
        { Cleave, "\"radius\":1" },
        { Cleave, "\"flightTicks\":1" },
        { Whirlwind, "\"range\":1" },
        { Whirlwind, "\"arcDegrees\":360" },
        { Whirlwind, "\"healAmount\":0" },
        { Whirlwind, "\"width\":0" },
        { LeapSlam, "\"height\":1" },
        { GroundSlam, "\"radius\":1" },
        { DashStrike, "\"bolts\":1" },
        { Multishot, "\"radius\":1" },
        { FallingStar, "\"spreadDegrees\":0" },
        { FrostNova, "\"range\":5" },
        { WarCry, "\"damagePercent\":0" },
        { WarCry, "\"range\":1" }
    };

    [Theory]
    [MemberData(nameof(Changes))]
    public void Each_Broken_Rule_Names_Its_Path(string row, string from, string to, string path, string reason) =>
        AssertRefused(Change(row, from, to), path, reason);

    [Theory]
    [MemberData(nameof(Demanded))]
    public void A_Demanded_Property_That_Is_Missing_Is_Refused(string row, string property)
    {
        System.Text.Json.Nodes.JsonObject skill = System.Text.Json.Nodes.JsonNode.Parse(row)!.AsObject();
        Assert.True(skill.Remove(property));

        AssertRefused(skill.ToJsonString(), property, property == "marks" ? "needs marks" : "above 0");
    }

    [Theory]
    [MemberData(nameof(Unwanted))]
    public void A_Property_The_Kind_Does_Not_Take_Is_Refused(string row, string property)
    {
        string name = property[1..property.IndexOf('"', 1)];

        AssertRefused(Add(row, property), name, "does not take");
    }

    [Theory]
    [InlineData("[]", "marks", "2 to 8 marks")]
    [InlineData("{}", "marks", "expected an array")]
    [InlineData("null", "marks", "expected an array")]
    [InlineData("\"Strike\"", "marks", "expected an array")]
    [InlineData("[14,56]", "marks[0]", "expected an object")]
    [InlineData("[{\"at\":14,\"is\":\"Strike\",\"to\":1},{\"at\":56,\"is\":\"End\"}]", "marks[0].to", "unknown property")]
    [InlineData("[{\"at\":14,\"is\":\"Strike\",\"at\":15},{\"at\":56,\"is\":\"End\"}]", "marks[0].at", "duplicate property")]
    [InlineData("[{\"is\":\"Strike\"},{\"at\":56,\"is\":\"End\"}]", "marks[0].at", "missing required property")]
    [InlineData("[{\"at\":14},{\"at\":56,\"is\":\"End\"}]", "marks[0].is", "missing required property")]
    [InlineData("[{\"at\":14.5,\"is\":\"Strike\"},{\"at\":56,\"is\":\"End\"}]", "marks[0].at", "expected an integer")]
    [InlineData("[{\"at\":14,\"is\":0},{\"at\":56,\"is\":\"End\"}]", "marks[0].is", "expected a string")]
    public void Malformed_Marks_Are_Refused(string marks, string path, string reason)
    {
        string row = WarCry[..WarCry.IndexOf("\"marks\":", StringComparison.Ordinal)] + "\"marks\":" + marks + "}";

        AssertRefused(row, path, reason);
    }

    [Fact]
    public void An_Unknown_Kind_Is_Told_Every_Name()
    {
        ContentValidationException failure = Assert.Throws<ContentValidationException>(
            () => Load(Change(Cleave, "\"MeleeArc\"", "\"Meteor\"")));

        foreach (string name in new[]
        {
            "MeleeArc", "RangedBolt", "SelfHeal", "MeleeSpin", "LeapStrike", "GroundWave", "DashStrike", "BoltFan",
            "FallingStar", "RingBurst", "Shout"
        })
        {
            Assert.Contains(name, failure.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Every_Kind_Loads_With_Its_Measures()
    {
        ContentCatalog catalog = Load(
            Cleave, Bolt, Mend, Whirlwind, LeapSlam, GroundSlam, DashStrike, Multishot, FallingStar, FrostNova, WarCry);
        SkillDefinition Get(string key)
        {
            Assert.True(catalog.TryGetSkill(key, out SkillDefinition skill));
            return skill;
        }

        AssertSkill(Get("skill.cleave"), SkillKind.MeleeArc, 0, "8 StrikeBegin,14 StrikeEnd,30 End");
        AssertSkill(Get("skill.bolt"), SkillKind.RangedBolt, 0, string.Empty, maxTargets: 1);
        AssertSkill(Get("skill.mend"), SkillKind.SelfHeal, 0, string.Empty, maxTargets: 1);
        AssertSkill(Get("skill.whirlwind"), SkillKind.MeleeSpin, 52, "10 Strike,30 Strike,52 SpinEnd,72 End", radius: 3f);
        AssertSkill(Get("skill.leap-slam"), SkillKind.LeapStrike, 50, "10 Depart,16 HoldBegin,40 HoldEnd,50 Arrive,75 End", radius: 2.5f);
        AssertSkill(Get("skill.ground-slam"), SkillKind.GroundWave, 20, "20 Strike,44 WaveEnd,48 End", width: 2.4f, height: 2f);
        AssertSkill(Get("skill.dash-strike"), SkillKind.DashStrike, 21, "5 Depart,9 HoldBegin,11 HoldEnd,21 Arrive,42 End", width: 2f, height: 1.5f);
        AssertSkill(Get("skill.multishot"), SkillKind.BoltFan, 14, "14 Release,40 End", width: 1.8f, height: 1.5f, bolts: 5, spread: 40f, flight: 8);
        AssertSkill(Get("skill.falling-star"), SkillKind.FallingStar, 32, "32 Release,56 Impact,60 End", radius: 3f, clear: 6f);
        AssertSkill(Get("skill.frost-nova"), SkillKind.RingBurst, 14, "14 Strike,22 RingFull,44 End", radius: 5f);
        AssertSkill(Get("skill.war-cry"), SkillKind.Shout, 14, "14 Strike,56 End", percent: 25, ticks: 640);

        Assert.Equal(7f, Get("skill.leap-slam").Range);
        Assert.Equal(7f, Get("skill.leap-slam").Timing.Motion!.Value.Distance);
        Assert.Equal(SkillMotionKind.Dash, Get("skill.dash-strike").Timing.Motion!.Value.Kind);
        Assert.Null(Get("skill.cleave").Timing.Motion);
    }

    [Fact]
    public void The_Edges_Of_The_Rules_Load()
    {
        Assert.Equal(30, Single(Change(Cleave, "\"cooldownTicks\":96", "\"cooldownTicks\":30")).CooldownTicks);
        Assert.Equal(26, Single(Change(Multishot, "\"flightTicks\":8", "\"flightTicks\":26")).FlightTicks);
        Assert.Equal(0f, Single(Change(Multishot, "\"spreadDegrees\":40,", "")).SpreadDegrees);
        Assert.Equal(0, Single(Change(Whirlwind, "\"lockTicks\":52,", "")).Timing.LockTicks);
        Assert.Equal(10, Single(Change(Whirlwind, "\"lockTicks\":52", "\"lockTicks\":10")).Timing.LockTicks);
        Assert.Equal(3, Single(Add(FrostNova, "\"maxTargets\":3")).MaxTargets);
        // Six strikes make the longest timeline: 8 marks.
        Assert.Equal(8, Single(Change(
            Whirlwind,
            "{\"at\":10,\"is\":\"Strike\"},",
            "{\"at\":1,\"is\":\"Strike\"},{\"at\":2,\"is\":\"Strike\"},{\"at\":3,\"is\":\"Strike\"},{\"at\":4,\"is\":\"Strike\"},{\"at\":10,\"is\":\"Strike\"},")).Timing.Marks.Length);
        // The old three still load an older field their kind does not use.
        Assert.Equal(1, Single(Add(Bolt, "\"arcDegrees\":10")).MaxTargets);
    }

    [Theory]
    [InlineData(Whirlwind, "\"at\":72", "\"at\":73")]
    [InlineData(Whirlwind, "\"lockTicks\":52", "\"lockTicks\":10")]
    [InlineData(Whirlwind, "\"radius\":3", "\"radius\":3.25")]
    [InlineData(GroundSlam, "\"width\":2.4", "\"width\":2.5")]
    [InlineData(GroundSlam, "\"height\":2", "\"height\":2.5")]
    [InlineData(Multishot, "\"bolts\":5", "\"bolts\":6")]
    [InlineData(Multishot, "\"spreadDegrees\":40", "\"spreadDegrees\":41")]
    [InlineData(Multishot, "\"flightTicks\":8", "\"flightTicks\":9")]
    [InlineData(FallingStar, "\"clearAbove\":6", "\"clearAbove\":7")]
    [InlineData(WarCry, "\"strengthenPercent\":25", "\"strengthenPercent\":26")]
    [InlineData(WarCry, "\"strengthenTicks\":640", "\"strengthenTicks\":641")]
    public void The_Digest_Covers_Every_New_Field(string row, string from, string to)
    {
        string digest = Load(row).ContentDigest;

        Assert.NotEqual(digest, Load(Change(row, from, to)).ContentDigest);
        Assert.Equal(digest, Load(row.Replace(",", " ,\r\n ", StringComparison.Ordinal)).ContentDigest);
        CultureInfo culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.Equal(digest, Load(row).ContentDigest);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    // No row can change the kind of a mark alone, since each skill kind fixes its marks. So the line is asked
    // for directly, for two timelines that differ in one mark's kind.
    [Fact]
    public void The_Digest_Line_Tells_The_Kinds_Of_The_Marks_Apart()
    {
        MethodInfo? append = typeof(ContentCatalog).Assembly
            .GetType("Dream.Simulation.Skills.SkillContentRules")?
            .GetMethod("AppendDigest");
        Assert.NotNull(append);

        string Line(SkillMarkKind second)
        {
            StringBuilder text = new();
            SkillDefinition skill = Single(GroundSlam) with
            {
                Timing = SkillTiming.Create(
                    SkillKind.GroundWave,
                    [new(SkillMarkKind.Strike, 20), new(second, 44), new(SkillMarkKind.End, 48)],
                    20,
                    8f)
            };
            append.Invoke(null, [text, skill]);
            return text.ToString();
        }

        Assert.StartsWith("timing|", Line(SkillMarkKind.WaveEnd), StringComparison.Ordinal);
        Assert.NotEqual(Line(SkillMarkKind.WaveEnd), Line(SkillMarkKind.RingFull));
    }

    private static void AssertSkill(
        SkillDefinition skill,
        SkillKind kind,
        int lockTicks,
        string marks,
        int maxTargets = SkillDefinition.AllTargets,
        float radius = 0f,
        float width = 0f,
        float height = 0f,
        int bolts = 0,
        float spread = 0f,
        int flight = 0,
        float clear = 0f,
        int percent = 0,
        int ticks = 0)
    {
        Assert.Equal(kind, skill.Kind);
        Assert.Equal(lockTicks, skill.Timing.LockTicks);
        Assert.Equal(marks, string.Join(",", skill.Timing.Marks.ToArray().Select(m => $"{m.Tick} {m.Kind}")));
        Assert.Equal(maxTargets, skill.MaxTargets);
        Assert.Equal(
            (radius, width, height, bolts, spread, flight, clear, percent, ticks),
            (skill.Radius, skill.Width, skill.Height, skill.Bolts, skill.SpreadDegrees, skill.FlightTicks,
                skill.ClearAbove, skill.StrengthenPercent, skill.StrengthenTicks));
    }
}

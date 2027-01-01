using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dream.Rendering.Contracts;
using Dream.Tests.Acceptance.Motion.Stances;
using Dream.Tests.Integration;
using Xunit;

namespace Dream.Tests.Rendering.Contracts;

public class ClipFormatContractTests
{
    // Every joint a clip may key, without the side suffix. Half joints and cloth are computed, never keyed,
    // and root has limits of its own.
    private static readonly string[] KeyedJoints =
    [
        "pelvis", "spine1", "spine2", "neck", "head", "clavicle", "upperarm", "forearm", "hand", "fingers", "thigh", "shin",
        "foot", "toe",
    ];

    private static readonly JsonElement Root = Load();

    private static JsonElement Load()
    {
        string path = Path.Combine(RepoRoot.Find(), "tools", "ui-assets", "contracts", "clip_format.json");
        if (!File.Exists(path))
        {
            return default;
        }

        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.Clone();
    }

    private static JsonElement At(string path)
    {
        Assert.True(Root.ValueKind == JsonValueKind.Object, "tools/ui-assets/contracts/clip_format.json is missing");
        JsonElement element = Root;
        foreach (string name in path.Split('/'))
        {
            Assert.True(element.TryGetProperty(name, out JsonElement next), $"missing {path}");
            element = next;
        }

        return element;
    }

    private static double[] Numbers(string path) => At(path).EnumerateArray().Select(value => value.GetDouble()).ToArray();

    private static string[] Strings(string path) => At(path).EnumerateArray().Select(value => value.GetString()!).ToArray();

    private static string[] Names(string path) => At(path).EnumerateObject().Select(property => property.Name).ToArray();

    [Fact]
    public void HeaderAndLimits_AreTheDesignNumbers()
    {
        Assert.Equal(1, At("version").GetInt32());
        Assert.Equal("dreamClip", At("extrasKey").GetString());
        Assert.Equal(64, At("ticksPerSecond").GetInt32());
        Assert.Equal("^[a-z0-9-]+$", At("namePattern").GetString());
        Assert.Equal(160, At("limits/keys").GetInt32());
        Assert.Equal(4, At("limits/seconds").GetDouble());
        Assert.Equal(96_000, At("limits/bytes").GetInt32());
        Assert.Equal(4_000_000, At("limits/totalBytes").GetInt32());
        Assert.Equal(["loop", "once", "hold", "additive"], Strings("kinds"));
        Assert.Equal(["body", "upper", "right-arm", "left-arm"], Strings("layers"));
    }

    [Fact]
    public void Fields_AreTheFactsOfTheDesign()
    {
        Assert.Equal(
            [
                "version", "kind", "layer", "speed", "direction", "contacts", "strike", "marks", "grip", "legs", "chainAt",
                "settleAt", "length", "chest", "fallback", "mirror",
            ],
            Names("fields"));
        Assert.Equal(["both", "main"], Strings("fields/grip/values"));
        Assert.Equal("both", At("fields/grip/default").GetString());
        Assert.Equal(["gait", "clip", "led"], Strings("fields/legs/values"));
        Assert.Equal("gait", At("fields/legs/default").GetString());
        Assert.Equal(["rig"], Strings("fields/chest/values"));
        Assert.Equal(["swing"], Strings("fields/strike/for"));
        Assert.Equal(["skill"], Strings("fields/marks/for"));
        Assert.Equal(["gait"], Strings("fields/speed/for"));
        Assert.Equal(["gait"], Strings("fields/direction/for"));
    }

    [Theory]
    [InlineData("settleAt")]
    [InlineData("length")]
    public void SwingTimes_AreOptionalSeconds(string field)
    {
        Assert.Equal("number", At($"fields/{field}/type").GetString());
        Assert.Equal(["swing"], Strings($"fields/{field}/for"));
        Assert.False(At($"fields/{field}/required").GetBoolean());
        Assert.Equal("seconds", At($"fields/{field}/unit").GetString());
    }

    [Fact]
    public void SwingTimesAndLedLegs_SayWhenAndWhatTheyMean()
    {
        Assert.Equal(["chained swing"], Strings("fields/settleAt/requiredFor"));
        Assert.Contains("playback rate", At("fields/length/value").GetString());
        Assert.Contains("length of the file", At("fields/length/value").GetString());
        Assert.Contains("planted foot stays in the world", At("fields/legs/value").GetString());
        Assert.Contains("like clip", At("fields/legs/value").GetString());
        Assert.Equal(["gait", "turn", "landing", "air", "step", "led legs"], Strings("fields/contacts/requiredFor"));
    }

    [Fact]
    public void Contacts_NameTheTwoFeetAndNothingElse()
    {
        Assert.Equal(["left", "right"], Strings("fields/contacts/feet"));
        Assert.Contains("left and right and nothing else", At("fields/contacts/value").GetString());
    }

    [Theory]
    [InlineData("gait", "new phase = (new landing + old phase - old landing) modulo 1")]
    [InlineData("gait-reversal", "new phase = (new landing + stance share of the running gait - (old phase - old landing)) modulo 1")]
    [InlineData("gait-reversal", "landing is the start of the left foot's first stance")]
    [InlineData("landing-run", "startPhase is counted from the gait's landing")]
    public void Blends_CountAGaitsPhaseFromItsLanding(string name, string rule)
    {
        Assert.Contains(rule, At($"blends/{name}/value").GetString());
    }

    [Fact]
    public void Tracks_AreLinearOnOneGridAndRootMovesLittle()
    {
        Assert.Equal("LINEAR", At("tracks/interpolation").GetString());
        Assert.Equal(["pelvis", "root"], Strings("tracks/translation"));
        Assert.Equal(["shoulder-half", "elbow-half", "hip-half", "knee-half", "wrist-half", "cloak", "skirt", "wing"],
            Strings("tracks/neverKeyed"));
        Assert.Equal(1.5, At("root/side").GetDouble());
        Assert.Equal(4, At("root/up").GetDouble());
        Assert.Equal(0, At("root/min").GetDouble());
        Assert.Equal(90, At("root/turnPerKey").GetDouble());
    }

    [Fact]
    public void JointRange_CoversEveryKeyedJointWithOrderedLimits()
    {
        Assert.Equal("swing-twist", At("jointRangeMeasure").GetString());
        Assert.Equal(KeyedJoints, Names("jointRange"));
        foreach (string joint in KeyedJoints)
        {
            foreach (string axis in new[] { "flex", "side", "twist" })
            {
                double[] range = Numbers($"jointRange/{joint}/{axis}");
                Assert.Equal(2, range.Length);
                Assert.InRange(range[0], -180, 0);
                Assert.InRange(range[1], 0, 180);
            }
        }
    }

    [Theory]
    [InlineData("forearm", "flex", -135, 0)]
    [InlineData("forearm", "side", 0, 0)]
    [InlineData("shin", "flex", 0, 138)]
    [InlineData("shin", "side", 0, 0)]
    [InlineData("shin", "twist", 0, 0)]
    [InlineData("upperarm", "flex", -150, 60)]
    [InlineData("upperarm", "side", -90, 90)]
    [InlineData("clavicle", "flex", -40, 40)]
    [InlineData("clavicle", "side", -40, 40)]
    [InlineData("clavicle", "twist", -40, 40)]
    [InlineData("thigh", "flex", -100, 35)]
    [InlineData("thigh", "side", -45, 45)]
    [InlineData("spine1", "twist", -36, 36)]
    [InlineData("spine2", "twist", -36, 36)]
    [InlineData("neck", "twist", -40, 40)]
    [InlineData("head", "twist", -40, 40)]
    [InlineData("fingers", "side", 0, 60)]
    public void JointRange_KeepsTheMeasuredLimitsOfTheFigure(string joint, string axis, double low, double high)
    {
        Assert.Equal([low, high], Numbers($"jointRange/{joint}/{axis}"));
    }

    [Fact]
    public void JointRangeSums_BoundTheSpine()
    {
        JsonElement sum = Assert.Single(At("jointRangeSums").EnumerateArray().ToArray());
        Assert.Equal(["spine1", "spine2"], sum.GetProperty("joints").EnumerateArray().Select(joint => joint.GetString()!));
        Assert.Equal(72, sum.GetProperty("twist").GetDouble());
        Assert.Equal(60, sum.GetProperty("bend").GetDouble());
    }

    [Fact]
    public void JointRangeExceptions_LetOnlyThePelvisOfADyingBodyTurnFurther()
    {
        JsonElement exception = Assert.Single(At("jointRangeExceptions").EnumerateArray().ToArray());
        Assert.Equal("^die-[a-z0-9-]+$", exception.GetProperty("names").GetString());
        JsonProperty pelvis = Assert.Single(exception.GetProperty("jointRange").EnumerateObject().ToArray());
        Assert.Equal("pelvis", pelvis.Name);
        Assert.Equal(["flex", "side"], pelvis.Value.EnumerateObject().Select(part => part.Name));
        Assert.Equal([-90d, 90d], pelvis.Value.GetProperty("flex").EnumerateArray().Select(value => value.GetDouble()));
        Assert.Equal([-15d, 15d], pelvis.Value.GetProperty("side").EnumerateArray().Select(value => value.GetDouble()));

        // What every other clip keeps, and what the checks of body and armour pose.
        Assert.Equal([-20, 20], Numbers("jointRange/pelvis/flex"));
        Assert.Equal([-10, 10], Numbers("jointRange/pelvis/side"));
        Assert.Equal([-65, 65], Numbers("jointRange/pelvis/twist"));
    }

    [Theory]
    [InlineData("die-back", -84f)]
    [InlineData("die-front", 87f)]
    public void TheHarnessReadsADyingBodyThatLiesDown(string name, float flex)
    {
        Assert.Empty(HarnessProblems(Lying(name, flex)));
    }

    [Theory]
    [InlineData("fall-back", -84f)]
    [InlineData("undie-back", -84f)]
    [InlineData("diet", 87f)]
    [InlineData("die-back", -91f)]
    public void TheHarnessRefusesAnyOtherLyingBody(string name, float flex)
    {
        Assert.Equal($"pelvis: flex {flex:0} is out of range", Assert.Single(HarnessProblems(Lying(name, flex))));
    }

    [Fact]
    public void TheHarnessHoldsTheOtherJointsOfADyingBody()
    {
        MadeClip clip = Lying("die-back", -84f).Turn(HumanJoints.ThighL, _ => MadeClip.Flex(-102f));
        Assert.Equal("thigh-l: flex -102 is out of range", Assert.Single(HarnessProblems(clip)));
    }

    private static MadeClip Lying(string name, float flex)
    {
        MadeClip clip = MadeClip.Hold(name);
        clip.Meta["layer"] = "body";
        return clip.Turn(HumanJoints.Pelvis, _ => MadeClip.Flex(flex));
    }

    private static List<string> HarnessProblems(MadeClip clip) =>
        ClipRules.Problems(clip.Glb(), JsonNode.Parse(Root.GetRawText())!, "death");

    [Theory]
    [InlineData("gait", 0.25, true, 0)]
    [InlineData("idle-to-gait", 0.20, false, 0.67)]
    [InlineData("idle-to-gait-right", 0.20, false, 0.17)]
    [InlineData("gait-reversal", 0.25, false, 0)]
    [InlineData("landing-run", 0.16, false, 0.02)]
    [InlineData("gait-to-idle", 0.20, false, 0)]
    [InlineData("takeoff", 0.18, false, 0)]
    [InlineData("fall", 0.20, false, 0)]
    [InlineData("landing", 0.12, false, 0)]
    [InlineData("landing-out", 0.20, false, 0)]
    [InlineData("action-in", 0.10, false, 0)]
    [InlineData("action-out", 0.14, false, 0)]
    [InlineData("chain", 0.06, false, 0)]
    [InlineData("action-to-action", 0.10, false, 0)]
    [InlineData("enemy-gait", 0.20, true, 0)]
    [InlineData("enemy-idle", 0.20, false, 0)]
    [InlineData("enemy-bite-in", 0.10, false, 0)]
    [InlineData("enemy-bite-out", 0.14, false, 0)]
    [InlineData("enemy-hit", 0.08, false, 0)]
    [InlineData("enemy-death", 0.10, false, 0)]
    [InlineData("death-in", 0.18, false, 0)]
    [InlineData("death-out", 0, false, 0)]
    [InlineData("inertial", 0.25, false, 0)]
    public void Blends_HaveTheTimesOfTheDesign(string name, double seconds, bool matchPhase, double startPhase)
    {
        Assert.Equal(seconds, At($"blends/{name}/seconds").GetDouble());
        Assert.Equal(name == "inertial" ? "inertial" : "smoothstep", At($"blends/{name}/easing").GetString());
        Assert.Equal(matchPhase, At($"blends/{name}/matchPhase").GetBoolean());
        Assert.Equal(startPhase, At($"blends/{name}/startPhase").GetDouble());
    }

    [Fact]
    public void Blends_AreTwentyThree()
    {
        Assert.Equal(23, Names("blends").Length);
    }

    [Fact]
    public void Blends_OnTheMoveSayWhenTheyApply()
    {
        Assert.True(At("blends/gait-reversal/mirrorPhase").GetBoolean());
        Assert.Equal(100, At("blends/gait-reversal/overDegrees").GetDouble());
        Assert.Contains("stance share", At("blends/gait-reversal/value").GetString());
        Assert.Contains("-45 to -135", At("blends/idle-to-gait-right/value").GetString());
        Assert.Contains("jump-land-run", At("blends/landing-run/value").GetString());
    }

    [Theory]
    [InlineData("wolf", "enemies/wolf.glb", 0.60, 0.36, 1.7, 1.35)]
    [InlineData("hound", "enemies/hound.glb", 0.60, 0.26, 1.6, 1.0)]
    [InlineData("skeleton", "enemies/skeleton.glb", 1.2, 0.38, 1.6, 1.0)]
    public void Enemies_HaveSizeStrikeAndPlayback(
        string enemy, string file, double size, double strike, double fastest, double widen)
    {
        Assert.Equal(["wolf", "hound", "skeleton"], Names("enemies"));
        Assert.Equal(file, At($"enemies/{enemy}/file").GetString());
        Assert.Equal(size, At($"enemies/{enemy}/size").GetDouble());
        Assert.Equal(strike, At($"enemies/{enemy}/strike").GetDouble());
        Assert.Equal([0.6, fastest], Numbers($"enemies/{enemy}/playback"));
        Assert.Equal(widen, At($"enemies/{enemy}/widen/max").GetDouble());
    }

    [Theory]
    [InlineData("wolf", "walk", "AnimalArmature|Walk", 0.52)]
    [InlineData("wolf", "gallop", "AnimalArmature|Gallop", 1.52)]
    [InlineData("hound", "walk", "walk", 1.3)]
    [InlineData("hound", "gallop", "gallop", 3.8)]
    [InlineData("skeleton", "walk", "walk", 1.25)]
    [InlineData("skeleton", "run", "run", 3.6)]
    public void Enemies_HaveAGroundSpeedForEachGait(string enemy, string gait, string clip, double speed)
    {
        Assert.Equal(clip, At($"enemies/{enemy}/gaits/{gait}/clip").GetString());
        Assert.Equal(speed, At($"enemies/{enemy}/gaits/{gait}/speed").GetDouble());
    }

    [Theory]
    [InlineData("wolf")]
    [InlineData("hound")]
    [InlineData("skeleton")]
    public void Enemies_NameJointsAndClipsOfTheShippedModel(string enemy)
    {
        string file = At($"enemies/{enemy}/file").GetString()!;
        (string[] joints, string[] clips) = ReadModel(Path.Combine(RepoRoot.Find(), "dream", "animations", file));

        string[] widened = Strings($"enemies/{enemy}/widen/joints");
        Assert.All(widened, joint => Assert.Contains(joint, joints));
        Assert.Equal(enemy == "wolf", widened.Length > 0);
        foreach (JsonProperty gait in At($"enemies/{enemy}/gaits").EnumerateObject())
        {
            // The skeleton's run is not made yet.
            if (enemy == "skeleton" && gait.Name == "run")
            {
                continue;
            }

            Assert.Contains(gait.Value.GetProperty("clip").GetString(), clips);
        }
    }

    // The joint and clip names of a binary glTF, read from its JSON chunk.
    private static (string[] Joints, string[] Clips) ReadModel(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        int length = BitConverter.ToInt32(bytes, 12);
        using JsonDocument document = JsonDocument.Parse(Encoding.UTF8.GetString(bytes, 20, length));
        JsonElement root = document.RootElement;
        JsonElement nodes = root.GetProperty("nodes");
        string[] joints = root.GetProperty("skins")[0].GetProperty("joints").EnumerateArray()
            .Select(joint => nodes[joint.GetInt32()].GetProperty("name").GetString()!)
            .ToArray();
        string[] clips = root.GetProperty("animations").EnumerateArray()
            .Select(animation => animation.GetProperty("name").GetString()!)
            .ToArray();
        return (joints, clips);
    }
}

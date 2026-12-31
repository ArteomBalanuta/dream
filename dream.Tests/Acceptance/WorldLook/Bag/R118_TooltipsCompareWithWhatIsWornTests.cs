using System.Text.RegularExpressions;
using Dream.Rendering.Ui;
using Dream.Simulation.Inventory;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Bag;

// The tooltip of an item to wear shows the difference to what is worn, gains and losses alike, and none with nothing
// worn. Two tools of the starting bag with fixed stats make the numbers known: the maul has 8 Strength and -0.75
// Attack Speed, the lantern 1 and 0.1, so the maul is 7 Strength more and 0.85 Attack Speed less. Neither number
// stands in either item's own lines. A difference is a number; how it is laid out is free, and a loss is told from a
// gain by its sign or by its colour.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R118_TooltipsCompareWithWhatIsWornTests
{
    private const string Strength = @"(?<![\d.])([+-]?)7(?:\.0+)?(?![\d.])";
    private const string AttackSpeed = @"(?<![\d.])([+-]?)0?\.850?(?!\d)";

    [WorldLookFact("R118")]
    public void A_Tooltip_Shows_The_Difference_To_What_Is_Worn_In_Both_Directions()
    {
        ProveTheMeasure();
        Stage.Run("R118", stage =>
        {
            BagScreen.OpenBag(stage);
            BagScreen.EmptyMainHand(stage);
            InventorySlotSnapshot maul = BagScreen.InBag(stage, "tool.stone-maul");

            List<HudReader.Line> alone = BagScreen.Tooltip(stage, maul);
            Assert.True(!Found(alone, Strength).Any() && !Found(alone, AttackSpeed).Any() && !ClaimsAComparison(alone),
                $"R118: with nothing worn looked for no comparison and read {string.Join(" | ", alone.Select(l => l.Text))}");

            BagScreen.Wield(stage, BagScreen.InBag(stage, "tool.survey-lantern"));
            string? missing = Compare(BagScreen.Tooltip(stage, BagScreen.InBag(stage, "tool.stone-maul")), gainsStrength: true);
            Assert.True(missing == null, $"R118: the maul against the worn lantern: {missing}");

            BagScreen.Wield(stage, BagScreen.InBag(stage, "tool.stone-maul"));
            missing = Compare(BagScreen.Tooltip(stage, BagScreen.InBag(stage, "tool.survey-lantern")), gainsStrength: false);
            Assert.True(missing == null, $"R118: the lantern against the worn maul: {missing}");
        }, 1280, 1024);
    }

    private static IEnumerable<(string Sign, UiColor Tint)> Found(List<HudReader.Line> lines, string number) =>
        from line in lines
        from Match match in Regex.Matches(line.Text, number)
        select (match.Groups[1].Value, line.Tint);

    // Words that only a comparison uses.
    private static bool Compares(HudReader.Line line) =>
        Regex.IsMatch(line.Text, "worn|equipped|compare|^vs", RegexOptions.IgnoreCase)
        && !line.Text.StartsWith("Equipto", StringComparison.OrdinalIgnoreCase);

    // Judged as a whole, as the words may stand on two lines: saying that nothing is worn is true.
    private static bool ClaimsAComparison(List<HudReader.Line> lines) =>
        lines.Any(Compares) && !lines.Any(line => Regex.IsMatch(line.Text, "nothing|none|empty", RegexOptions.IgnoreCase));

    // What is missing of a comparison where Strength goes one way and Attack Speed the other; null when all is there.
    private static string? Compare(List<HudReader.Line> lines, bool gainsStrength)
    {
        string read = string.Join(" | ", lines.Select(l => l.Text));
        var strength = Found(lines, Strength).ToList();
        var speed = Found(lines, AttackSpeed).ToList();
        if (strength.Count == 0 || speed.Count == 0)
        {
            return $"looked for a difference of 7 Strength and 0.85 Attack Speed and read {read}";
        }

        var (gain, loss) = gainsStrength ? (strength[0], speed[0]) : (speed[0], strength[0]);
        bool told = gain.Sign != "-" && (loss.Sign == "-" || gain.Sign == "+" || loss.Tint != gain.Tint);
        return told ? null : $"looked for the loss to be told from the gain by sign or colour and read {read}";
    }

    private static void ProveTheMeasure()
    {
        static HudReader.Line Say(string text, byte red = 255) => new(text, default, new UiColor(red, 255, 255, 255));
        Assert.Null(Compare([Say("Strength8(+7)"), Say("AttackSpeed-0.75(-0.85)")], gainsStrength: true));
        Assert.Null(Compare([Say("7Strength", 0), Say("0.85AttackSpeed")], gainsStrength: false));
        Assert.NotNull(Compare([Say("+8Strength"), Say("-0.75AttackSpeed")], gainsStrength: true));
        Assert.NotNull(Compare([Say("7Strength"), Say("0.85AttackSpeed")], gainsStrength: true));
        Assert.False(ClaimsAComparison([Say("Comparedwithmainhand:"), Say("nothingworn")]));
        Assert.True(ClaimsAComparison([Say("Comparedwithmainhand:SurveyLantern")]));
    }
}

using System.Text.Json;
using Dream.Assets;
using Dream.Rendering.Contracts;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Stances;

// How each kind of the shipped action table is held, standing and walking.
public sealed class HoldTests
{
    private const float Walk = 1.72f;
    private const string Shield = "held.shield.kite";

    private static readonly float[] Speeds = [0f, Walk];

    public static TheoryData<string> Kinds => Rows(KindsWith("hold"));

    public static TheoryData<string> KindsWithAFullOffHand => Rows(KindsWith("holdFull"));

    [AcceptanceTheory("R064")]
    [MemberData(nameof(Kinds))]
    public void R064_TheArmIsRaisedToHoldTheItem(string kind)
    {
        string item = ItemOf(kind);
        bool shield = kind == "shield";
        foreach (float speed in Speeds)
        {
            List<Figure> with = Held(shield ? null : item, shield ? item : null, speed);
            List<Figure> without = Held(null, null, speed);
            // A shield and a bow with an empty off hand are on the left arm.
            bool left = shield || with[^1].MainHandInLeft;
            float raised = StanceMeasures.Raised(with, without, left);

            Assert.True(raised >= Figure.Visible,
                $"{kind} ({item}) at {speed} units/s: the holding hand is {raised / Figure.Pixel:0.0} px higher than empty-handed, need 2");
        }
    }

    [AcceptanceTheory("R286")]
    [InlineData("two-hand-blade")]
    [InlineData("two-hand-heavy")]
    [InlineData("staff")]
    public void R286_AGreatWeaponOrStaffIsHeldWithBothHands(string kind)
    {
        foreach (float speed in Speeds)
        {
            foreach ((Figure figure, int frame) in Held(ItemOf(kind), null, speed).Select((f, i) => (f, i)))
            {
                bool mainLeft = figure.MainHandInLeft;
                float off = StanceMeasures.OffShaft(figure, mainLeft);
                float apart = StanceMeasures.AlongShaft(figure, mainLeft);

                Assert.True(off <= Figure.Pixel,
                    $"{kind} at {speed} units/s, frame {frame}: the other hand is {off / Figure.Pixel:0.0} px off the shaft, at most 1");
                Assert.True(apart >= Figure.Visible,
                    $"{kind} at {speed} units/s, frame {frame}: the hands are {apart / Figure.Pixel:0.0} px apart on the shaft, need 2");
            }
        }
    }

    [AcceptanceFact("R286")]
    public void R286_TheSpearIsHeldAtTheSide()
    {
        foreach (float speed in Speeds)
        {
            foreach ((Figure figure, int frame) in Held(ItemOf("spear"), null, speed).Select((f, i) => (f, i)))
            {
                float lateral = StanceMeasures.Lateral(figure, figure.MainHandInLeft);
                float side = figure.MainHandInLeft ? lateral : -lateral;
                float chest = StanceMeasures.ShaftFromChest(figure, figure.MainHandInLeft);

                // .18 and .22 are the radii of the hips' and the chest's capsules (HumanJoints.Colliders).
                Assert.True(side >= .18f,
                    $"spear at {speed} units/s, frame {frame}: the hand is {side:0.00} units beside the middle of the hips, need .18");
                Assert.True(chest >= .22f,
                    $"spear at {speed} units/s, frame {frame}: the shaft is {chest:0.00} units from the chest's axis, need .22");
            }
        }
    }

    [AcceptanceFact("R286")]
    public void R286_TheBowIsHeldInTheOffHand()
    {
        foreach (float speed in Speeds)
        {
            List<Figure> bow = Held(ItemOf("bow"), null, speed);

            Assert.All(bow, f => Assert.True(f.MainHandInLeft, $"bow at {speed} units/s: it is not on the left hand"));
            float raised = StanceMeasures.Raised(bow, Held(null, null, speed), left: true);
            Assert.True(raised >= Figure.Visible,
                $"bow at {speed} units/s: the left hand is {raised / Figure.Pixel:0.0} px higher than empty-handed, need 2");
        }
    }

    [AcceptanceTheory("R287")]
    [MemberData(nameof(KindsWithAFullOffHand))]
    public void R287_AFullOffHandGivesAnotherStance(string kind)
    {
        foreach (float speed in Speeds)
        {
            List<Figure> free = Held(ItemOf(kind), null, speed);
            List<Figure> full = Held(ItemOf(kind), Shield, speed);
            float apart = free.Zip(full, StanceMeasures.Apart).Min();

            Assert.True(apart >= Figure.Visible,
                $"{kind} at {speed} units/s: with a shield the stance differs by {apart / Figure.Pixel:0.0} px, need 2");
            foreach ((Figure figure, int frame) in full.Select((f, i) => (f, i)))
            {
                string at = $"{kind} with a shield at {speed} units/s, frame {frame}";
                Assert.True(!figure.MainHandInLeft, $"{at}: the weapon left the right hand");
                float off = StanceMeasures.OffShaft(figure, mainLeft: false);
                Assert.True(off > Figure.Visible, $"{at}: the shield's hand is {off / Figure.Pixel:0.0} px from the shaft, so it grips it");
                if (kind.StartsWith("two-hand", StringComparison.Ordinal))
                {
                    // The pauldron's band ends .12 outside the body (D-41); a grip's radius and the joint's depth add the rest.
                    (float distance, bool above) = StanceMeasures.ShaftFromShoulder(figure);
                    Assert.True(distance <= .25f && above,
                        $"{at}: the shaft is {distance:0.00} units from the right shoulder and {(above ? "above" : "below")} it; on the shoulder is within .25, above");
                }
            }
        }
    }

    // The theory above takes its kinds from the table: none may drop out of it unseen.
    [Fact]
    public void EveryKindWithTwoStancesIsAsked() => Assert.Equal(
        ["bow", "spear", "staff", "two-hand-blade", "two-hand-heavy"],
        KindsWith("holdFull").Order(StringComparer.Ordinal));

    // A second and a half of frames after a second to settle, facing +Z.
    private static List<Figure> Held(string? mainHand, string? offHand, float speed)
    {
        MotionStage stage = MotionStage.Open();
        Walker walker = new();
        walker.Facts = walker.Facts with { MainHand = mainHand, OffHand = offHand };
        walker.Move(speed);
        walker.Run(stage, 1f);
        return walker.Run(stage, 1.5f);
    }

    private static JsonElement Table()
    {
        using JsonDocument table = JsonDocument.Parse(File.ReadAllText(AssetPaths.Animation("actions.json")));
        return table.RootElement.Clone();
    }

    private static string[] KindsWith(string field) =>
        [.. Table().GetProperty("kinds").EnumerateObject().Where(k => k.Value.TryGetProperty(field, out _)).Select(k => k.Name)];

    private static TheoryData<string> Rows(string[] kinds)
    {
        TheoryData<string> rows = [];
        foreach (string kind in kinds) rows.Add(kind);
        return rows;
    }

    private static string ItemOf(string kind)
    {
        string? item = Table().GetProperty("items").EnumerateObject()
            .Where(i => i.Value.GetString() == kind).Select(i => i.Name).FirstOrDefault();
        Assert.True(item is not null, $"actions.json names no item of the kind {kind}");
        return item!;
    }
}

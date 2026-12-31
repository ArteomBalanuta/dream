using System.Text.Json.Nodes;
using Dream.Rendering.Contracts;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Stances;

// A weapon kind and skills that no code knows, added to a temporary folder as a row and a clip.
public sealed class AddedByDataTests
{
    private const string Item = "held.weapon.made-up";
    private const float Walk = 1.72f;

    [AcceptanceFact("R288")]
    public void R288_AMadeUpWeaponKindHoldsAndSwingsByDataAlone()
    {
        using StageFolder folder = new();
        folder.Add(MadeSkills.Hold());
        folder.Add(MadeSkills.Swing("made-up-swing-1"));
        folder.Add(MadeSkills.Swing("made-up-swing-2"));
        folder.EditTable(table =>
        {
            table["kinds"]!["made-up-kind"] = new JsonObject
            {
                ["carry"] = "one-hand",
                ["hold"] = "made-up-hold",
                ["swings"] = new JsonArray("made-up-swing-1", "made-up-swing-2"),
            };
            table["items"]![Item] = "made-up-kind";
        });
        StageFolder.Scene scene = folder.Open();
        Walker walker = new();
        walker.Facts = walker.Facts with { MainHand = Item, AttackIntervalSeconds = 1f };

        List<Figure> held = scene.Run(walker, 60);
        float over = held[^1].Socket(HumanJoints.GripR).Row3.Y - held[^1].At(HumanJoints.Head).Y;
        Assert.True(over > 0f, $"the made-up hold puts the right hand over the head; it is {over:0.00} above it. {Said(scene)}");
        Assert.All(held, f => Assert.True(f.Socket(HumanJoints.GripL).Row3.Y < f.At(HumanJoints.Head).Y, "the left hand is up before any swing"));

        walker.Facts = walker.Facts with { AttackSerial = 1 };
        float highest = scene.Run(walker, 60).Max(f => f.Socket(HumanJoints.GripL).Row3.Y - f.At(HumanJoints.Head).Y);
        Assert.True(highest > 0f, $"the made-up swing throws the left hand over the head; it came {highest:0.00} above it. {Said(scene)}");
    }

    [AcceptanceFact("R288")]
    public void R288_AMadeUpSkillPlaysByARowAndAClip()
    {
        using StageFolder folder = WithSkills(MadeSkills.Slam);

        Played played = Cast(folder, MadeSkills.Slam);

        AssertPlayed(MadeSkills.Slam, played);
    }

    [AcceptanceFact("R291")]
    public void R291_TwoFurtherSkillsEachPlayTheirOwnClip()
    {
        using StageFolder folder = WithSkills(MadeSkills.Slam, MadeSkills.Volley);

        Played slam = Cast(folder, MadeSkills.Slam);
        Played volley = Cast(folder, MadeSkills.Volley);

        AssertPlayed(MadeSkills.Slam, slam);
        AssertPlayed(MadeSkills.Volley, volley);
        float arm = slam.Peak(HumanJoints.UpperarmL) - volley.Peak(HumanJoints.UpperarmL);
        float forearm = volley.Peak(HumanJoints.ForearmR) - slam.Peak(HumanJoints.ForearmR);
        Assert.True(arm >= 50f && forearm >= 50f,
            $"each skill moves its own joint at least 50 degrees more than the other does; slam's arm by {arm:0}, volley's forearm by {forearm:0}");
    }

    [AcceptanceTheory("R292")]
    [InlineData(MadeSkills.Spin)]
    [InlineData(MadeSkills.Leap)]
    [InlineData(MadeSkills.Slam)]
    [InlineData(MadeSkills.Dash)]
    [InlineData(MadeSkills.Volley)]
    [InlineData(MadeSkills.Area)]
    [InlineData(MadeSkills.Burst)]
    [InlineData(MadeSkills.Shout)]
    public void R292_AMadeUpClipOfEachBodyTypePlays(string type)
    {
        using StageFolder folder = WithSkills(type);

        Played played = Cast(folder, type, speed: type == MadeSkills.Spin ? Walk : 0f);

        AssertPlayed(type, played);
        switch (type)
        {
            case MadeSkills.Spin:
                float turns = StanceMeasures.Turns(played.Cast);
                Assert.True(turns >= 2f, $"the spin turns the figure {turns:0.0} times, need several (2 or more of the clip's 3)");
                int thigh = Figure.Index(HumanJoints.ThighL);
                float stride = played.Cast.Max(f => Figure.Degrees(played.Cast[0], f, thigh));
                Assert.True(stride >= 20f, $"the legs do not keep walking under the spin: the thigh swings {stride:0} degrees, need 20");
                break;
            case MadeSkills.Leap:
                AssertLeavesAndReturns(played, offset => offset.Y, MadeSkills.LeapUp);
                break;
            case MadeSkills.Dash:
                AssertLeavesAndReturns(played, offset => offset.Z, MadeSkills.DashForward);
                break;
        }
    }

    internal static StageFolder WithSkills(params string[] types)
    {
        StageFolder folder = new();
        foreach (string type in types)
        {
            folder.Add(MadeSkills.Clip(type));
            folder.EditTable(table => table["skills"]![MadeSkills.Key(type)] = new JsonObject { ["any"] = MadeSkills.Name(type) });
        }

        return folder;
    }

    /// <summary>
    /// Casts the made-up skill after half a second, and draws the same frames without the cast beside it. Frame 0 is the
    /// cast's, at age 0.
    /// </summary>
    internal static Played Cast(StageFolder folder, string type, float speed = 0f, float[]? marks = null)
    {
        StageFolder.Scene control = folder.Open(), cast = folder.Open();
        Walker still = new(), casting = new();
        still.Move(speed);
        casting.Move(speed);
        control.Run(still, 30);
        cast.Run(casting, 30);
        casting.Facts = casting.Facts with { SkillSerial = 1, SkillKey = MadeSkills.Key(type), SkillAgeSeconds = 0f, SkillMarks = marks };
        return new(control.Run(still, 150), cast.Run(casting, 150), cast.Log);
    }

    internal static void AssertPlayed(string type, Played played)
    {
        foreach ((string joint, float degrees) in MadeSkills.Probes(type))
        {
            // Half of what the clip turns: a blend or a layer may soften it, idle and gait do not come near.
            float turned = played.Peak(joint);
            Assert.True(turned >= degrees / 2f,
                $"the clip of the {type} does not play: {joint} turns {turned:0} degrees of its {degrees:0}. {string.Join("; ", played.Log)}");
        }
    }

    internal static void AssertLeavesAndReturns(Played played, Func<OpenTK.Mathematics.Vector3, float> along, float way)
    {
        float[] offsets = [.. StanceMeasures.RootOffsets(played.Control, played.Cast).Select(along)];
        float wanted = way * Figure.Scale / 2f;
        Assert.True(offsets.Max() >= wanted, $"the figure moves {offsets.Max():0.00} units with its root, need {wanted:0.00}");
        Assert.True(MathF.Abs(offsets[^1]) <= Figure.Pixel, $"the figure ends {offsets[^1] / Figure.Pixel:0.0} px from where it is, need 1");
    }

    private static string Said(StageFolder.Scene scene) => string.Join("; ", scene.Log);

    internal sealed record Played(List<Figure> Control, List<Figure> Cast, List<string> Log)
    {
        public float Peak(string joint) => StanceMeasures.Peak(Control, Cast, joint).Degrees;
    }
}

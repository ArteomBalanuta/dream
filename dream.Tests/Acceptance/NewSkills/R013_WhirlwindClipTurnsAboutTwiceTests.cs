using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Clips;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public class R013_WhirlwindClipTurnsAboutTwiceTests
{
    private const string Skill = "skill.whirlwind";

    // "About two turns".
    private const float Fewest = 1.5f;
    private const float Most = 2.5f;

    // "With the weapon out": in most of the spin, not necessarily all of it.
    private const float Share = 0.7f;

    [NewSkillsAcceptanceFact("R013")]
    public void The_clip_turns_the_body_about_twice_with_a_hand_held_out()
    {
        static Vector3 Facing(float turns, float t) => new(MathF.Sin(turns * MathF.Tau * t), 0f, MathF.Cos(turns * MathF.Tau * t));
        Assert.True(Math.Abs(ClipMotion.Turns(t => Facing(2f, t), 1f)) is >= Fewest and <= Most
            && ClipMotion.ShareHeldOut(_ => new Vector3(1f, 0f, 0f), 0f, 1f, 2f) >= Share,
            "R013: the measure refuses two turns with the hand out");
        Assert.True(Math.Abs(ClipMotion.Turns(t => Facing(1f, t), 1f)) < Fewest
            && ClipMotion.ShareHeldOut(_ => new Vector3(0.3f, 0f, 0f), 0f, 1f, 2f) < Share,
            "R013: the measure accepts one turn with the hand at the body");

        // The spin is timed from the first strike to the mark that ends it.
        SkillTiming timing = SkillTiming.Of(Skill);
        float from = timing.TickOf(SkillMarkKind.Strike) * ClipMotion.Tick;
        float to = timing.TickOf(SkillMarkKind.SpinEnd) * ClipMotion.Tick;
        SkillClipTable.CheckClips("R013", [Skill], (_, name) =>
        {
            ClipFile clip = SkillClipTable.Open("R013", name);
            List<string> wrong = [];
            float turns = Math.Abs(ClipMotion.Turns(t => clip.Axis(Part.Chest, Vector3.UnitZ, t), clip.Seconds));
            if (turns is < Fewest or > Most)
            {
                wrong.Add($"the chest turns {turns:0.00} times about the vertical, not {Fewest} to {Most}");
            }

            float held = new[] { Part.LeftHand, Part.RightHand }.Max(hand => ClipMotion.ShareHeldOut(
                t => clip.At(hand, t) - clip.At(Part.Pelvis, t), MathF.Min(from, clip.Seconds), MathF.Min(to, clip.Seconds), clip.Height));
            if (held < Share)
            {
                wrong.Add($"a hand is held away from the body in only {held:P0} of the spin");
            }

            return wrong;
        });
    }
}

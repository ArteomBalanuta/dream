using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Clips;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public class R020_GroundSlamClipIsAnOverheadBlowTests
{
    private const string Skill = "skill.ground-slam";

    [NewSkillsAcceptanceFact("R020")]
    public void Both_hands_go_from_above_the_head_down_to_the_ground_by_the_strike()
    {
        // A figure with its head at 2: the hands rise to 2.5 and are down at 0.3 when it strikes at 0.5 s.
        static Vector3 Slam(float t) => new(0f, t < 0.3f ? 1f + 5f * t : MathF.Max(2.5f - 11f * (t - 0.3f), 0.3f), 0f);
        static Vector3 Chop(float t) => new(0f, t < 0.3f ? 1f + 5f * t : MathF.Max(2.5f - 7f * (t - 0.3f), 1.2f), 0f);
        Assert.True(ClipMotion.OverheadLacks(Slam, Slam, _ => 2f, 1f, 0.5f, 2f) == null,
            "R020: the measure refuses an overhead blow into the ground");
        Assert.True(ClipMotion.OverheadLacks(Chop, Chop, _ => 2f, 1f, 0.5f, 2f) != null
            && ClipMotion.OverheadLacks(Slam, _ => Vector3.UnitY, _ => 2f, 1f, 0.5f, 2f) != null,
            "R020: the measure accepts a blow that stops at the waist or one with a hand that stays down");

        SkillClipTable.CheckClips("R020", [Skill], (skill, name) =>
        {
            ClipFile clip = SkillClipTable.Open("R020", name);
            float strike = SkillClipTable.Strikes(skill, ClipGlb.Read("R020", SkillClipTable.ClipPath(name)).Marks)[0].From;
            string? lacks = ClipMotion.OverheadLacks(t => clip.At(Part.LeftHand, t), t => clip.At(Part.RightHand, t),
                t => clip.At(Part.Head, t).Y, clip.Seconds, strike, clip.Height);
            return lacks == null ? [] : [lacks];
        });
    }
}

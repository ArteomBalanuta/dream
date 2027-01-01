using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Clips;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public class R031_WarCryClipOpensTheChestTests
{
    private const string Skill = "skill.war-cry";

    [NewSkillsAcceptanceFact("R031")]
    public void At_the_shout_the_head_is_back_and_the_chest_open()
    {
        // Where a part faces when it is tipped back by some degrees at the shout.
        static Func<float, Vector3> Tipped(float degrees) => t =>
        {
            float angle = MathHelper.DegreesToRadians(degrees) * Math.Clamp(t / 0.2f, 0f, 1f);
            return new Vector3(0f, MathF.Sin(angle), MathF.Cos(angle));
        };
        Assert.True(ClipMotion.ShoutLacks(Tipped(20f), Tipped(10f), 1f, 0.25f) == null,
            "R031: the measure refuses a head thrown back over an open chest");
        Assert.True(ClipMotion.ShoutLacks(Tipped(-20f), Tipped(10f), 1f, 0.25f) != null
            && ClipMotion.ShoutLacks(Tipped(20f), Tipped(0f), 1f, 0.25f) != null,
            "R031: the measure accepts a bowed head or a chest that stays");

        SkillClipTable.CheckClips("R031", [Skill], (skill, name) =>
        {
            ClipFile clip = SkillClipTable.Open("R031", name);
            float strike = SkillClipTable.Strikes(skill, ClipGlb.Read("R031", SkillClipTable.ClipPath(name)).Marks)[0].From;
            string? lacks = ClipMotion.ShoutLacks(t => clip.Axis(Part.Head, Vector3.UnitZ, t),
                t => clip.Axis(Part.Chest, Vector3.UnitZ, t), clip.Seconds, strike);
            return lacks == null ? [] : [lacks];
        });
    }
}

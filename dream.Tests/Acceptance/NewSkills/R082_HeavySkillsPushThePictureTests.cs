using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Cost;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R082 and D-24: Leap Slam, Ground Slam and Falling Star push the caster's picture on impact, and briefly.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R082_HeavySkillsPushThePictureTests
{
    private const string Id = "R082";

    [NewSkillsAcceptanceFact(Id)]
    public void EachHeavySkillPushesTheCastersPictureOnImpact()
    {
        PictureShift.CheckMeasure(Id);
        Push.CheckMeasure(Id);
        Skills.RequireCasts(Id, Skills.Heavy);

        Stage.Run(Id, stage =>
        {
            PushRecording.Settle(stage);
            List<string> faults = [];
            foreach (string skill in Skills.Heavy)
            {
                Cast cast = PushRecording.ByKey(stage, Id, skill);
                string? fault = cast.Start < 0
                    ? "the key started no cast"
                    : Push.Fault(cast.Shift, cast.Start, Skills.ImpactTick(Id, skill));
                if (fault != null)
                {
                    faults.Add($"{skill}: {fault}");
                }
            }

            Assert.True(faults.Count == 0, $"{Id}: looked for a short push of the caster's picture on impact. {string.Join("; ", faults)}");
        });
    }
}

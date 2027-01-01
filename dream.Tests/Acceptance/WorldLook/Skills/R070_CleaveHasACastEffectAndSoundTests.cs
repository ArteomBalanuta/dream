using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Skills;

// R070: Cleave has a cast effect and a cast sound, unlike the sounds of the other stages (REQ-008).
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R070_CleaveHasACastEffectAndSoundTests
{
    private const string Id = "R070";

    [WorldLookFact(Id)]
    public void CleaveHasACastEffectAndSound()
    {
        SkillMeasures.Check(Id);
        SkillRecording r = SkillRecording.Read(Id);
        SkillMeasures.Effect(Id, "an effect on the caster", SkillMeasures.Most(r.Quiet.Frames, r.CleaveMiss.Frames, r.Caster, SkillMeasures.CasterRadius));
        SkillMeasures.Sounds(Id, "the cast of Cleave", 1, r.CleaveMiss.Sounds, r.BoltMiss.Sounds, r.BoltHit.Sounds, r.Mend.Sounds, r.Quiet.Sounds);
    }
}

using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Skills;

// R075: Mend has a cast effect and a cast sound, unlike the sounds of the other stages (REQ-008).
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R075_MendHasACastEffectAndSoundTests
{
    private const string Id = "R075";

    [WorldLookFact(Id)]
    public void MendHasACastEffectAndSound()
    {
        SkillMeasures.Check(Id);
        SkillRecording r = SkillRecording.Read(Id);
        SkillMeasures.Effect(Id, "an effect on the caster", SkillMeasures.Most(r.Quiet.Frames, r.Mend.Frames, r.Caster, SkillMeasures.CasterRadius));
        SkillMeasures.Sounds(Id, "the cast of Mend", 1, r.Mend.Sounds, r.CleaveMiss.Sounds, r.CleaveHit.Sounds, r.BoltMiss.Sounds, r.BoltHit.Sounds, r.Quiet.Sounds);
    }
}

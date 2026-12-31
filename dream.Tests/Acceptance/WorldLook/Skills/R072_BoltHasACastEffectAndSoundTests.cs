using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Skills;

// R072: Bolt has a cast effect and a cast sound, unlike the sounds of the other stages (REQ-008).
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R072_BoltHasACastEffectAndSoundTests
{
    private const string Id = "R072";

    [WorldLookFact(Id)]
    public void BoltHasACastEffectAndSound()
    {
        SkillMeasures.Check(Id);
        SkillRecording r = SkillRecording.Read(Id);
        SkillMeasures.Effect(Id, "an effect on the caster", SkillMeasures.Most(r.Quiet.Frames, r.BoltMiss.Frames, r.Caster, SkillMeasures.CasterRadius));
        SkillMeasures.Sounds(Id, "the cast of Bolt", 1, r.BoltMiss.Sounds, r.CleaveMiss.Sounds, r.CleaveHit.Sounds, r.Mend.Sounds, r.Quiet.Sounds);
    }
}

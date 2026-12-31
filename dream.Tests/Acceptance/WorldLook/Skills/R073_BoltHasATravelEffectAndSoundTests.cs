using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Skills;

// R073: Bolt has a travel effect and a travel sound, unlike the sounds of the other stages (REQ-008). A cast without a
// target plays its cast and its travel, so it must play two sounds of its own.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R073_BoltHasATravelEffectAndSoundTests
{
    private const string Id = "R073";

    [WorldLookFact(Id)]
    public void BoltHasATravelEffectAndSound()
    {
        SkillMeasures.Check(Id);
        SkillRecording r = SkillRecording.Read(Id);
        float advance = SkillMeasures.Advance(r.Quiet.Frames, r.BoltMiss.Frames, r.Caster, r.Aim);
        Assert.True(
            advance >= SkillMeasures.TravelMetres,
            $"{Id}: looked for something that flies along the aim at least {SkillMeasures.TravelMetres} m on, measured {advance:0.0} m");
        SkillMeasures.Sounds(Id, "the cast and the travel of Bolt", 2, r.BoltMiss.Sounds, r.CleaveMiss.Sounds, r.CleaveHit.Sounds, r.Mend.Sounds, r.Quiet.Sounds);
    }
}

using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Skills;

// R074: Bolt has an impact effect and an impact sound, unlike the sounds of the other stages (REQ-008).
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R074_BoltHasAnImpactEffectAndSoundTests
{
    private const string Id = "R074";

    [WorldLookFact(Id)]
    public void BoltHasAnImpactEffectAndSound()
    {
        SkillMeasures.Check(Id);
        SkillRecording r = SkillRecording.Read(Id);
        // What the same cast without a target shows and plays at that spot is its cast or travel, not its impact.
        int extra = SkillMeasures.Most(r.Quiet.Frames, r.BoltHit.Frames, r.Target, SkillMeasures.TargetRadius)
            - SkillMeasures.Most(r.Quiet.Frames, r.BoltMiss.Frames, r.Target, SkillMeasures.TargetRadius);
        bool flash = SkillMeasures.NewLight(r.Quiet.Lights, r.BoltHit.Lights, r.Target, SkillMeasures.TargetRadius)
            && !SkillMeasures.NewLight(r.Quiet.Lights, r.BoltMiss.Lights, r.Target, SkillMeasures.TargetRadius);
        Assert.True(
            flash || extra >= SkillMeasures.Instances,
            $"{Id}: looked for an effect on the struck wolf: a new light or {SkillMeasures.Instances} more particles there than "
            + $"without a target, measured {extra} more and {(flash ? "a" : "no")} new light");
        SkillMeasures.Sounds(Id, "the impact of Bolt", 1, r.BoltHit.Sounds, [.. r.BoltMiss.Sounds, .. r.CleaveMiss.Sounds, .. r.CleaveHit.Sounds, .. r.Mend.Sounds, .. r.Quiet.Sounds]);
    }
}

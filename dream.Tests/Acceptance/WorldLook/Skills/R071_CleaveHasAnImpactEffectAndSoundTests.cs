using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Skills;

// R071: Cleave has an impact effect and an impact sound, unlike the sounds of the other stages (REQ-008).
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R071_CleaveHasAnImpactEffectAndSoundTests
{
    private const string Id = "R071";

    [WorldLookFact(Id)]
    public void CleaveHasAnImpactEffectAndSound()
    {
        SkillMeasures.Check(Id);
        SkillRecording r = SkillRecording.Read(Id);
        // What the same cast without a target shows and plays at that spot is its cast or travel, not its impact.
        int extra = SkillMeasures.Most(r.Quiet.Frames, r.CleaveHit.Frames, r.Target, SkillMeasures.TargetRadius)
            - SkillMeasures.Most(r.Quiet.Frames, r.CleaveMiss.Frames, r.Target, SkillMeasures.TargetRadius);
        bool flash = SkillMeasures.NewLight(r.Quiet.Lights, r.CleaveHit.Lights, r.Target, SkillMeasures.TargetRadius)
            && !SkillMeasures.NewLight(r.Quiet.Lights, r.CleaveMiss.Lights, r.Target, SkillMeasures.TargetRadius);
        Assert.True(
            flash || extra >= SkillMeasures.Instances,
            $"{Id}: looked for an effect on the struck wolf: a new light or {SkillMeasures.Instances} more particles there than "
            + $"without a target, measured {extra} more and {(flash ? "a" : "no")} new light");
        SkillMeasures.Sounds(Id, "the impact of Cleave", 1, r.CleaveHit.Sounds, [.. r.CleaveMiss.Sounds, .. r.BoltMiss.Sounds, .. r.BoltHit.Sounds, .. r.Mend.Sounds, .. r.Quiet.Sounds]);
    }
}

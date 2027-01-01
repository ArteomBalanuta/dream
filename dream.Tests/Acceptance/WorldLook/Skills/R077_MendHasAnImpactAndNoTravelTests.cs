using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Skills;

// R077: Mend has a cast and an impact, no travel (decision D-18): the impact is the moment the healing arrives, light
// and motes on the caster with a sound of its own. So one Mend must play two sounds of its own.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R077_MendHasAnImpactAndNoTravelTests
{
    private const string Id = "R077";

    [WorldLookFact(Id)]
    public void MendHasAnImpactAndNoTravel()
    {
        SkillMeasures.Check(Id);
        SkillRecording r = SkillRecording.Read(Id);
        SkillMeasures.Effect(Id, "the healing arriving on the caster", SkillMeasures.Most(r.Quiet.Frames, r.Mend.Frames, r.Caster, SkillMeasures.CasterRadius));
        float farthest = SkillMeasures.Farthest(r.Quiet.Frames, r.Mend.Frames, r.Caster);
        Assert.True(
            farthest <= SkillMeasures.MendReach,
            $"{Id}: looked for nothing that travels, all within {SkillMeasures.MendReach} m of the caster, measured {farthest:0.0} m");
        SkillMeasures.Sounds(Id, "the cast and the impact of Mend", 2, r.Mend.Sounds, r.CleaveMiss.Sounds, r.CleaveHit.Sounds, r.BoltMiss.Sounds, r.BoltHit.Sounds, r.Quiet.Sounds);
    }
}

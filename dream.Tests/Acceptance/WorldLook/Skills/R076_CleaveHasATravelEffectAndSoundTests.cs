using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Skills;

// R076: the sweep of the blade is Cleave's travel (decision D-17): a trail that follows the swing, with the sound of
// the swing; nothing flies away. A cast without a target plays its cast and its sweep, so it must play two sounds of
// its own.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R076_CleaveHasATravelEffectAndSoundTests
{
    private const string Id = "R076";

    [WorldLookFact(Id)]
    public void CleaveHasATravelEffectAndSound()
    {
        SkillMeasures.Check(Id);
        SkillRecording r = SkillRecording.Read(Id);
        float spread = SkillMeasures.Spread(r.Quiet.Frames, r.CleaveMiss.Frames, r.Caster, r.Aim);
        Assert.True(
            spread >= SkillMeasures.SweepDegrees,
            $"{Id}: looked for a trail across at least {SkillMeasures.SweepDegrees} degrees of the swing, measured {spread:0}");
        SkillMeasures.Sounds(Id, "the cast and the sweep of Cleave", 2, r.CleaveMiss.Sounds, r.BoltMiss.Sounds, r.BoltHit.Sounds, r.Mend.Sounds, r.Quiet.Sounds);
    }
}

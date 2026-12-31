using Dream.Tests.Acceptance.NewSkills.Support.Ground;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R005_EffectsKeepToTheApprovedLookTests
{
    [NewSkillsAcceptanceFact("R005")]
    public void TheEffectsAreNeitherEmptyNorFlatNorGarishBesideTheShippedOnes()
    {
        ArtStats[] example = [new ArtStats(400, 0.1f, 0.05f)];
        Assert.True(Measures.ArtFault(new ArtStats(500, 0.12f, 0.1f), example) == null, "R005: the measure refuses a sound effect");
        Assert.True(Measures.ArtFault(new ArtStats(20, 0.12f, 0.1f), example) != null, "R005: the measure accepts an empty effect");
        Assert.True(Measures.ArtFault(new ArtStats(500, 0.01f, 0.1f), example) != null, "R005: the measure accepts a flat effect");
        Assert.True(Measures.ArtFault(new ArtStats(500, 0.12f, 0.9f), example) != null, "R005: the measure accepts a garish effect");

        Looks looks = Looks.Day("R005");
        // Mend's effect lies on the caster's figure, which is left out of the count, so it is no measure here.
        ArtStats[] shipped = [.. new[] { "skill.cleave", "skill.bolt" }.Select(skill => looks.Casts[skill].Art).Where(art => art.Count > 250)];
        Assert.True(shipped.Length == 2, "R005: Cleave and Bolt did not both show an effect to compare with");
        Looks.AssertSeen("R005", looks.Casts);
        string[] faults = [.. Looks.Eight
            .Select(skill => (skill, fault: Measures.ArtFault(looks.Casts[skill].Art, shipped)))
            .Where(one => one.fault != null)
            .Select(one => $"{one.skill} {one.fault}")];
        Assert.True(faults.Length == 0, $"R005: {string.Join("; ", faults)}");
    }
}

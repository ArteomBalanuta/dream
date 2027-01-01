using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support.Poses;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

using Figure = Dream.Tests.Acceptance.NewSkills.Support.Poses.Figure;

public sealed class R076_WeaponsHaveClipVariantsWhereNeededTests
{
    [NewSkillsAcceptanceFact("R076")]
    public void EveryShippedWeaponReachesItsVariantAndAVariantIsAnotherPose()
    {
        Figure.Proven("R076");
        Assert.False(Figure.Differs([Figure.Standing], [Figure.Standing]), "R076: the measure takes a copy for a variant");
        Pose raised = Figure.Standing with { RightArm = Figure.Standing.RightArm with { End = new(-0.3f, 1.7f, 0.1f) } };
        Assert.True(Figure.Differs([Figure.Standing], [raised]), "R076: the measure does not see another pose");

        SkillClips clips = new("R076");

        // A weapon the table gives no kind never gets the variant of its kind.
        string[] weapons = [.. ContentCatalog.Shipped.Items.Select(item => item.VisualId)
            .Where(visual => visual.StartsWith("held.weapon.", StringComparison.Ordinal)).Distinct()];
        Assert.True(weapons.Length > 0, "R076: the content ships no held weapon");
        string[] lost = [.. weapons.Where(visual => clips.KindOf(visual) == null)];
        Assert.True(lost.Length == 0, $"R076: the table gives no kind to {string.Join(", ", lost)}");

        List<string> wrong = [];
        foreach (string skill in SkillClips.Eight)
        {
            string shared = clips.ClipFor(skill, "one-hand-blade");
            foreach (string variant in clips.Variants(skill))
            {
                if (variant != shared && !Figure.Differs(clips.Poses(shared), clips.Poses(variant)))
                {
                    wrong.Add($"{skill}: the variant {variant} poses the arms as {shared} does");
                }
            }
        }

        // R025 and R026 ask that the bow draws and nothing else does, so Multishot needs a variant for the bow at least.
        if (clips.ClipFor("skill.multishot", "bow") == clips.ClipFor("skill.multishot", "one-hand-blade"))
        {
            wrong.Add("skill.multishot: a bow plays the same clip as a sword, it has no variant for the bow");
        }

        Assert.True(wrong.Count == 0, $"R076: {string.Join("; ", wrong)}");
    }
}

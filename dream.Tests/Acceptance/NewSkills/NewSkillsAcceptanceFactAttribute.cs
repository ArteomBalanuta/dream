using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace Dream.Tests.Acceptance.NewSkills;

// An acceptance test of one requirement of the new skills: skipped unless DREAM_ACCEPTANCE=1, so the suites stay
// green while the feature is missing. The id is offered as a trait: NewSkills=<id>.
[TraitDiscoverer("Dream.Tests.Acceptance.NewSkills.NewSkillsAcceptanceFactTraitDiscoverer", "dream.Tests")]
public sealed class NewSkillsAcceptanceFactAttribute : FactAttribute, ITraitAttribute
{
    public const string EnvironmentVariable = "DREAM_ACCEPTANCE";
    public const string TraitName = "NewSkills";

    public NewSkillsAcceptanceFactAttribute(string requirementId)
    {
        RequirementId = requirementId;
        Skip = SkipReason(Environment.GetEnvironmentVariable(EnvironmentVariable));
    }

    public string RequirementId { get; }

    public static string? SkipReason(string? value) =>
        string.Equals(value, "1", StringComparison.Ordinal)
            ? null
            : $"Acceptance test; set {EnvironmentVariable}=1 to run it.";
}

public sealed class NewSkillsAcceptanceFactTraitDiscoverer : ITraitDiscoverer
{
    public IEnumerable<KeyValuePair<string, string>> GetTraits(IAttributeInfo traitAttribute)
    {
        var requirementId = (string)traitAttribute.GetConstructorArguments().Single();
        return [new(NewSkillsAcceptanceFactAttribute.TraitName, requirementId)];
    }
}

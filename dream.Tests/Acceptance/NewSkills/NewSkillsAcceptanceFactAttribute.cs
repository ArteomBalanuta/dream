using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace Dream.Tests.Acceptance.NewSkills;

[TraitDiscoverer("Dream.Tests.Acceptance.NewSkills.NewSkillsAcceptanceFactTraitDiscoverer", "dream.Tests")]
public sealed class NewSkillsAcceptanceFactAttribute : FactAttribute, ITraitAttribute
{
    public const string EnvironmentVariable = "DREAM_ACCEPTANCE";
    public const string TraitName = "NewSkills";

    public NewSkillsAcceptanceFactAttribute(string requirementId)
    {
        RequirementId = requirementId;
    }

    public string RequirementId { get; }

    public static string? SkipReason(string? value) => throw new NotImplementedException();
}

public sealed class NewSkillsAcceptanceFactTraitDiscoverer : ITraitDiscoverer
{
    public IEnumerable<KeyValuePair<string, string>> GetTraits(IAttributeInfo traitAttribute) => [];
}

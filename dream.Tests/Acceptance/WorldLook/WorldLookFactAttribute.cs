using Xunit;
using Xunit.Sdk;

namespace Dream.Tests.Acceptance.WorldLook;

[TraitDiscoverer("Dream.Tests.Acceptance.WorldLook.WorldLookFactTraitDiscoverer", "dream.Tests")]
public sealed class WorldLookFactAttribute : FactAttribute, ITraitAttribute
{
    public const string EnvironmentVariable = "DREAM_ACCEPTANCE";
    public const string TraitName = "WorldLook";

    public WorldLookFactAttribute(string requirementId) => RequirementId = requirementId;

    public string RequirementId { get; }

    public static string? SkipReason(string? value) => throw new NotImplementedException();
}

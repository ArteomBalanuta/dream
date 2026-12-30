using Xunit;
using Xunit.Sdk;

namespace Dream.Tests.Acceptance.WorldLook;

// An acceptance test of one requirement: skipped unless DREAM_ACCEPTANCE=1, so the suites stay green while
// the feature is missing. The id is offered as a trait: WorldLook=<id>.
[TraitDiscoverer("Dream.Tests.Acceptance.WorldLook.WorldLookFactTraitDiscoverer", "dream.Tests")]
public sealed class WorldLookFactAttribute : FactAttribute, ITraitAttribute
{
    public const string EnvironmentVariable = "DREAM_ACCEPTANCE";
    public const string TraitName = "WorldLook";

    public WorldLookFactAttribute(string requirementId)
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

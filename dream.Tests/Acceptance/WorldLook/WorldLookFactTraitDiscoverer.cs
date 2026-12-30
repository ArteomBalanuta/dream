using Xunit.Abstractions;
using Xunit.Sdk;

namespace Dream.Tests.Acceptance.WorldLook;

public sealed class WorldLookFactTraitDiscoverer : ITraitDiscoverer
{
    public IEnumerable<KeyValuePair<string, string>> GetTraits(IAttributeInfo traitAttribute)
    {
        var requirementId = (string)traitAttribute.GetConstructorArguments().Single();
        return [new(WorldLookFactAttribute.TraitName, requirementId)];
    }
}

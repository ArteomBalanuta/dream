using System.Collections;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace Dream.Tests.Acceptance;

/// <summary>
/// A fact that proves the requirements it names, e.g. <c>[AcceptanceFact("R012", "R013")]</c>. It is skipped unless
/// <c>DREAM_ACCEPTANCE</c> is <c>1</c>, which <c>tools/dev/acceptance.ps1</c> sets. The ids must be written as string
/// literals: the runner finds the tests of a requirement by reading the sources.
/// </summary>
[TraitDiscoverer("Dream.Tests.Acceptance.AcceptanceFactAttribute+Discoverer", "dream.Tests")]
[AttributeUsage(AttributeTargets.Method)]
public sealed class AcceptanceFactAttribute : FactAttribute, ITraitAttribute
{
    public AcceptanceFactAttribute(params string[] requirements)
    {
        Requirements = requirements;
        Skip = SkipFor(Environment.GetEnvironmentVariable(Variable));
    }

    public IReadOnlyList<string> Requirements { get; }

    internal const string Variable = "DREAM_ACCEPTANCE";

    /// <summary>The skip reason for this value of the variable, or null when the test is to run.</summary>
    internal static string? SkipFor(string? value) =>
        value == "1" ? null : "acceptance test: run it with tools/dev/acceptance.ps1";

    /// <summary>Gives each named id as a trait <c>Requirement</c>, for both acceptance attributes.</summary>
    public sealed class Discoverer : ITraitDiscoverer
    {
        public IEnumerable<KeyValuePair<string, string>> GetTraits(IAttributeInfo traitAttribute)
        {
            var requirements = (IEnumerable)traitAttribute.GetConstructorArguments().Single();
            foreach (var requirement in requirements)
            {
                var id = requirement is ITypeInfo ? null : requirement as string;
                if (id is not null) yield return new KeyValuePair<string, string>("Requirement", id);
            }
        }
    }
}

/// <summary>The theory form of <see cref="AcceptanceFactAttribute"/>.</summary>
[TraitDiscoverer("Dream.Tests.Acceptance.AcceptanceFactAttribute+Discoverer", "dream.Tests")]
[AttributeUsage(AttributeTargets.Method)]
public sealed class AcceptanceTheoryAttribute : TheoryAttribute, ITraitAttribute
{
    public AcceptanceTheoryAttribute(params string[] requirements)
    {
        Requirements = requirements;
        Skip = AcceptanceFactAttribute.SkipFor(Environment.GetEnvironmentVariable(AcceptanceFactAttribute.Variable));
    }

    public IReadOnlyList<string> Requirements { get; }
}

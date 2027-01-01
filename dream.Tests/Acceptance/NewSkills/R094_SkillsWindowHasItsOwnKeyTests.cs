using Dream.Tests.Acceptance.NewSkills.Support.Window;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R094_SkillsWindowHasItsOwnKeyTests
{
    [NewSkillsAcceptanceFact("R094")]
    public void AKeyThatNothingElseUsesOpensTheSkillsWindow()
    {
        Assert.DoesNotContain(Keys.V, WindowMeasures.KeysFreeAtTheBase);
        Assert.Contains(Keys.K, WindowMeasures.KeysFreeAtTheBase);
        Assert.Empty(WindowMeasures.OtherUses([new("K", "Skills")], "K"));
        Assert.Single(WindowMeasures.OtherUses([new("K", "Skills"), new("J / K", "Jump")], "K"));

        WindowReading reading = WindowReading.Shared;
        Assert.True(reading.Failure == null, $"R094: the screen could not be looked at: {reading.Failure}");
        Assert.True(reading.Key != null, $"R094: none of the {WindowMeasures.KeysFreeAtTheBase.Length} keys that the base binds to nothing "
            + "opens a window that names the skills");
        List<Control> others = WindowMeasures.OtherUses(reading.Controls, reading.KeyName!);
        Assert.True(others.Count == 0, $"R094: the list of controls also gives {reading.KeyName} to: "
            + string.Join(", ", others.Select(control => control.Effect)));
    }
}

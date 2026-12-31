using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Fades;

[Collection(nameof(RenderThreadAffinityCollection))]
public sealed class R108_ButtonsShowAPressTests
{
    [WorldLookFact("R108")]
    public void EveryKindOfButtonDrawsDifferentlyWhileHeldDown()
    {
        Assert.True(new Press("made-up button", "a", "b", "c").Problem == null, "R108: the measure refuses a button with a pressed state");
        Assert.True(new Press("made-up button", "a", "b", "b").Problem != null, "R108: the measure accepts a button without one");

        FadeTakes takes = FadeTakes.Get;
        List<string> problems = [.. takes.Presses.Select(p => p.Problem).OfType<string>()];
        Assert.True(problems.Count == 0, $"R108: looked for a pressed state: {string.Join("; ", problems)}");
        takes.Require("R108", "buttons");
        takes.Require("R108", "shop");
        takes.Require("R108", "pause");
        Assert.True(takes.Presses.Count == 5, $"R108: looked at 5 kinds of button, measured {takes.Presses.Count}");
    }
}

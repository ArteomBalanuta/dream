using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.History;

public sealed class R149_CostlyFinishComesLastTests
{
    [WorldLookFact("R149")]
    public void The_Switch_For_Shadows_Lands_After_The_Visible_Work()
    {
        SourceFile[] work =
        [
            MadeUp.Code("Marks", "shades.Draw(ContactShades);"),
            MadeUp.Code("Hits", "HitReactions.Update(seconds);"),
            MadeUp.Code("Mist", "float veil = MistLook.Veil(day);"),
            MadeUp.Code("Target", "_combatFocus = CombatFocus.On(kind, id, relation, radius);"),
        ];
        SourceFile shadows = MadeUp.Code("Shadows", "if (look.IsOn(LookPass.Shadows))");
        SourceFile table = new("dream/Client/Menu/Rows.cs", "Row(LookPass.Shadows);");
        static string? Rule(IReadOnlyList<Landing> landings) =>
            Order.Fault(landings, Signs.BeforeShadowSwitch, [Signs.ShadowSwitch], thenRequired: true);
        Assert.True(MadeUp.Judge(Rule, [table], work, [shadows]) == null, "R149: the measure refuses a good history");
        Assert.True(MadeUp.Judge(Rule, [shadows], work) != null, "R149: the measure accepts shadows before the visible work");
        Assert.True(MadeUp.Judge(Rule, work, [table]) != null, "R149: the measure takes the menu table for the switch");

        string? fault = Rule(Landings.OfRepository("R149"));

        // Origin: spec 8, "costly finish (2.5) last"; the four things before it are those of the requirement.
        Assert.True(fault == null, $"R149: looked for the switch for shadows no earlier than ground marks, hits, mist by day and the target, measured: {fault}");
    }
}

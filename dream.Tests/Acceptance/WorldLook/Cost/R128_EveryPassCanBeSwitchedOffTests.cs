using Dream.Rendering.LookContracts;
using Dream.Rendering.Ui.Menu;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Cost;

// R128: each pass of LookPass has a row in Options, and with it off the pass issues no draw. That a pass costs
// noticeable GPU time, and what it gains, stays with the Mayor.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R128_EveryPassCanBeSwitchedOffTests
{
    [WorldLookFact("R128")]
    public void Every_Pass_Has_A_Row_And_Draws_Nothing_When_Off()
    {
        IReadOnlyList<MenuOptionRow> rows = PassSwitches.Rows("R128");
        PassSwitches.Drawn drawn = PassSwitches.InTheScene;
        Assert.True(drawn.Passes != null, $"R128: looked for the draws of each pass; they could not be measured: {drawn.Error}");

        List<string> faults = [];
        foreach (LookPass pass in PassSwitches.All)
        {
            bool hasRow = PassSwitches.RowOf(pass, rows) != null;
            PassSwitches.Amount amount = drawn.Passes![pass];
            if (!hasRow || !PassSwitches.IsGone(pass, amount))
            {
                string measured = pass == LookPass.AmbientLife ? "particle instances" : "draw calls of a frame";
                faults.Add($"{pass}: row {(hasRow ? "found" : "missing")}, {amount.On:0.#} {measured} on and {amount.Off:0.#} off");
            }
        }

        Assert.True(faults.Count == 0, $"R128: looked for a row in Options and fewer draws when off; {string.Join("; ", faults)}");
    }

    [WorldLookFact("R128")]
    public void The_Measure_Accepts_A_Switched_Off_Pass_And_Refuses_One_Still_Drawn()
    {
        Assert.True(PassSwitches.IsGone(LookPass.Bloom, new PassSwitches.Amount(40, 37)));
        Assert.False(PassSwitches.IsGone(LookPass.Bloom, new PassSwitches.Amount(40, 40)));
        Assert.True(PassSwitches.IsGone(LookPass.AmbientLife, new PassSwitches.Amount(60, 20)));
        Assert.False(PassSwitches.IsGone(LookPass.AmbientLife, new PassSwitches.Amount(21, 20)));

        MenuOptionRow row = MenuOptionRow.Toggle("War Mist", () => true, _ => { });
        Assert.Same(row, PassSwitches.RowOf(LookPass.WarMist, [MenuOptionRow.Header("Mist"), row]));
        Assert.Null(PassSwitches.RowOf(LookPass.Shadows, [row]));
    }
}

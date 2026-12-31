using Dream.Rendering.LookContracts;
using Dream.Rendering.Ui.Menu;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Cost;

// R127: the frame rate is measured with every switchable pass on (D-14), so that has to be what ships.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R127_EveryPassIsOnByDefaultTests
{
    // A pass ships on when the game has it, the values nobody has changed leave it on, its row reads on, and the scene
    // draws it then.
    internal static bool ShipsOn(bool supported, bool onInFull, bool? rowReadsOn, bool drawnByDefault) =>
        supported && onInFull && rowReadsOn == true && drawnByDefault;

    [WorldLookFact("R127")]
    public void Every_Switchable_Pass_Is_On_And_Drawn_When_Nothing_Was_Changed()
    {
        IReadOnlyList<LookPass> unsupported = PassSwitches.Unsupported(Late.Find("LookPassSupport"));
        IReadOnlyList<MenuOptionRow> rows = PassSwitches.Rows("R127");
        PassSwitches.Drawn drawn = PassSwitches.InTheScene;
        Assert.True(drawn.Passes != null, $"R127: looked for what the scene draws by default; it could not be measured: {drawn.Error}");

        List<string> faults = [];
        foreach (LookPass pass in PassSwitches.All)
        {
            MenuOptionRow? row = PassSwitches.RowOf(pass, rows);
            bool? reads = row?.GetToggle?.Invoke();
            PassSwitches.Amount amount = drawn.Passes![pass];
            bool supported = !unsupported.Contains(pass);
            bool onInFull = LookSettings.Full.IsOn(pass);
            bool isDrawn = PassSwitches.IsGone(pass, amount);
            if (!ShipsOn(supported, onInFull, reads, isDrawn))
            {
                faults.Add(
                    $"{pass}: supported {supported}, on in LookSettings.Full {onInFull}, row {(row == null ? "missing" : $"reads {reads}")}, " +
                    $"drawn {amount.On:0.#} on against {amount.Off:0.#} off");
            }
        }

        Assert.True(faults.Count == 0, $"R127: looked for every switchable pass on and drawn by default; {string.Join("; ", faults)}");
    }

    [WorldLookFact("R127")]
    public void The_Measure_Accepts_A_Shipped_Pass_And_Refuses_One_That_Is_Off_Or_Not_Drawn()
    {
        Assert.True(ShipsOn(true, true, true, true));
        Assert.False(ShipsOn(true, true, false, true));
        Assert.False(ShipsOn(true, true, true, false));
        Assert.False(ShipsOn(false, true, true, true));
        Assert.False(ShipsOn(true, true, null, true));
    }
}

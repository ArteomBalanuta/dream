using Dream.Tests.Acceptance.NewSkills.Support.Saves;
using Dream.Multiplayer.Protocol;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R069: when a message gets new fields for the skills, the protocol has a new version.
public sealed class R069_ChangedMessagesHaveANewProtocolVersionTests
{
    [NewSkillsAcceptanceFact("R069")]
    public void MessagesThatDifferFromTheBaseCarryAnotherProtocolNumber()
    {
        string[] rows = WireShape.OfTheGame();
        Assert.True(rows.Count(r => r.StartsWith("kind ", StringComparison.Ordinal)) >= 20, "R069: the game's message kinds were not found");

        string? problem = WireShape.Judge(BaseWireTable.ProtocolNumber, BaseWireTable.Rows,
            TransportEnvelope.CurrentProtocolVersion, rows);

        Assert.True(problem == null, $"R069: {problem}");
    }

    [NewSkillsAcceptanceFact("R069")]
    public void ANewFieldUnderTheOldNumberIsRefused()
    {
        string[] grown = [.. BaseWireTable.Rows, "CastEventDelta.StartTick"];
        int number = BaseWireTable.ProtocolNumber;

        Assert.True(WireShape.Judge(number, BaseWireTable.Rows, number, grown) != null, "R069: a new field passed under the old number");
        Assert.True(WireShape.Judge(number, BaseWireTable.Rows, number + 1, grown) == null, "R069: a new field with a new number failed");
    }
}

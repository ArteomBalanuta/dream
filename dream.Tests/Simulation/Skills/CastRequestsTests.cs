using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Content;
using Dream.Simulation.Skills;

namespace Dream.Tests.Simulation.Skills;

public sealed class CastRequestsTests
{
    private static readonly PlayerSessionId A = new("requests-a");
    private static readonly PlayerSessionId B = new("requests-b");

    private static SkillDefinition Dash()
    {
        Assert.True(ContentCatalog.Shipped.TryGetSkill("skill.dash-strike", out SkillDefinition? skill));
        return skill!;
    }

    private static PlayerActionMessage Request(PlayerSessionId session, ulong sequence, ulong? startCommand)
        => new(session, sequence, new SkillUseIntent("skill.dash-strike", StartCommand: startCommand));

    [Fact]
    public void At_Most_Four_Wait()
    {
        CastRequests requests = new();
        SkillDefinition dash = Dash();
        PlayerActionMessage[] sent = [.. Enumerable.Range(1, 5).Select(i => Request(A, (ulong)i, (ulong)(100 + i)))];

        for (int i = 0; i < 4; i++)
        {
            Assert.True(requests.TryAdd(sent[i], dash, 10));
        }

        Assert.False(requests.TryAdd(sent[4], dash, 10));
        // The refused one counts as taken too: it has its answer already.
        Assert.All(sent, message => Assert.True(requests.WasTaken(message)));
        Assert.False(requests.WasTaken(Request(A, 5, 105)));
        Assert.False(requests.IsNewer(A, 5));
        Assert.True(requests.IsNewer(A, 6));
        Assert.True(requests.IsNewer(B, 1));
        Assert.True(requests.TryAdd(Request(B, 1, null), dash, 10));

        // Nothing of A is due before its command.
        Assert.False(requests.TryTakeOne(A, 100, 11, out _, out _, out _));
        Assert.True(requests.TryTakeOne(A, 101, 11, out PlayerActionMessage message, out SkillDefinition skill, out bool tooLate));
        Assert.Same(sent[0], message);
        Assert.Same(dash, skill);
        Assert.False(tooLate);
        Assert.True(requests.TryAdd(Request(A, 6, 106), dash, 11));

        requests.Remove(A);
        Assert.False(requests.TryTakeOne(A, 1000, 12, out _, out _, out _));
        Assert.True(requests.IsNewer(A, 1));
        Assert.True(requests.TryTakeOne(B, null, 12, out _, out _, out _));
    }
}

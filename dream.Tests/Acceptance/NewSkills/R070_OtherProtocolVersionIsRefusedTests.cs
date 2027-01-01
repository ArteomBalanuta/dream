using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Saves;
using Dream.Multiplayer.Protocol;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R070: a peer of another protocol version is refused with the message that exists today.
public sealed class R070_OtherProtocolVersionIsRefusedTests
{
    [NewSkillsAcceptanceFact("R070")]
    public void APeerOneBelowAndOneAboveIsRefusedWithTheMessageOfTheBase()
    {
        int current = TransportEnvelope.CurrentProtocolVersion;
        Arena.Run("R070", arena =>
        {
            foreach (int version in new[] { current - 1, current + 1 })
            {
                string? problem = Problem(version, current, OtherPeer.Greet(arena, version));
                Assert.True(problem == null, $"R070: {problem}");
            }
        });
    }

    [NewSkillsAcceptanceFact("R070")]
    public void AnotherTextOrAnOpenConnectionIsRefused()
    {
        const string Expected = "Client uses protocol v22; this server uses v23.";

        Assert.True(Problem(22, 23, new PeerReply(Expected, true)) == null, "R070: the message of the base failed");
        Assert.True(Problem(22, 23, new PeerReply("Unsupported protocol version 22.", true)) != null, "R070: another text passed");
        Assert.True(Problem(22, 23, new PeerReply(null, true)) != null, "R070: a close without a message passed");
        Assert.True(Problem(22, 23, new PeerReply(Expected, false)) != null, "R070: a connection left open passed");
    }

    // The text is that of ProtocolVersionMismatchException.FromClient at the base.
    private static string? Problem(int version, int current, PeerReply reply)
    {
        string expected = $"Client uses protocol v{version}; this server uses v{current}.";
        if (reply.Reason != expected)
        {
            return $"a peer of v{version} was told '{reply.Reason ?? "nothing"}', not '{expected}'";
        }

        return reply.Closed ? null : $"the connection of a peer of v{version} stayed open";
    }
}

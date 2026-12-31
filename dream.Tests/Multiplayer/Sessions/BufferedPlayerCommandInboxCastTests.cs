using Xunit;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Players;
using Dream.Tests.Utilities;

namespace Dream.Tests.Multiplayer.Sessions;

// A cast starts with a command the client names in its request. KeepStart keeps the inbox from
// skipping or trimming that command.
public class BufferedPlayerCommandInboxCastTests
{
    private static readonly PlayerSessionId Session = new("caster");

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(40)]
    public void A_Kept_Start_Is_Popped_At_Its_Own_Tick(int starved)
    {
        BufferedPlayerCommandInbox inbox = Warmed();
        Starve(inbox, starved);
        inbox.KeepStart(Session, 10);
        Send(inbox, 2, 60);

        ulong popped = Pop(inbox);
        while (popped < 10)
        {
            popped = Pop(inbox);
        }

        Assert.Equal(10UL, popped);
    }

    [Fact]
    public void The_Ticks_Before_A_Kept_Start_Are_Still_Skipped()
    {
        BufferedPlayerCommandInbox inbox = Warmed();
        Starve(inbox, 3);
        inbox.KeepStart(Session, 10);
        Send(inbox, 2, 20);

        Assert.Equal(5UL, Pop(inbox));
    }

    [Fact]
    public void No_Debt_From_Before_Is_Spent_After_A_Kept_Start()
    {
        BufferedPlayerCommandInbox inbox = Warmed();
        Starve(inbox, 40);
        inbox.KeepStart(Session, 10);
        Send(inbox, 2, 20);

        Assert.Equal(10UL, Pop(inbox));
        Assert.Equal(0, inbox.GetSkipDebtTicks(Session));
        for (ulong expected = 11; expected <= 20; expected++)
        {
            Assert.Equal(expected, Pop(inbox));
        }
    }

    [Fact]
    public void Starving_During_The_Cast_Is_Skipped_As_Before()
    {
        BufferedPlayerCommandInbox inbox = Warmed();
        inbox.KeepStart(Session, 3);
        Starve(inbox, 20);
        Send(inbox, 2, 3);
        Assert.Equal(3UL, Pop(inbox));

        Starve(inbox, 5);
        Send(inbox, 4, 12);

        Assert.Equal(9UL, Pop(inbox));
    }

    [Fact]
    public void The_Idle_Tail_Is_Trimmed_Only_Up_To_A_Kept_Start()
    {
        BufferedPlayerCommandInbox inbox = new();
        inbox.Enqueue(Frame(1, forward: 1f));
        Pop(inbox);
        Starve(inbox, 18);
        inbox.KeepStart(Session, 24);
        Send(inbox, 2, 17, forward: 1f);
        Send(inbox, 18, 30);

        Assert.Equal(24UL, Pop(inbox));
    }

    [Fact]
    public void Nothing_Is_Shed_For_64_Ticks_After_A_Kept_Start()
    {
        BufferedPlayerCommandInbox inbox = Warmed();
        inbox.KeepStart(Session, 2);
        Send(inbox, 2, 8);

        ulong next = 9;
        for (ulong expected = 2; expected <= 2 + 64; expected++)
        {
            Assert.Equal(expected, Pop(inbox));
            Assert.Equal(6, inbox.GetPendingTicks(Session));
            inbox.Enqueue(Frame(next++));
        }

        bool shed = false;
        for (int i = 0; i < 2 * BufferedPlayerCommandInbox.ShedWindowTicks && !shed; i++)
        {
            Pop(inbox);
            shed = inbox.GetPendingTicks(Session) == 1;
            inbox.Enqueue(Frame(next++));
        }

        Assert.True(shed, "the shed never resumed");
    }

    // The shed's window ends while the start still waits in the ring.
    [Fact]
    public void Nothing_Is_Shed_While_A_Kept_Start_Waits()
    {
        BufferedPlayerCommandInbox inbox = Warmed();
        inbox.KeepStart(Session, 36);
        Send(inbox, 2, 8);

        ulong next = 9;
        for (ulong expected = 2; expected <= 50; expected++)
        {
            Assert.Equal(expected, Pop(inbox));
            inbox.Enqueue(Frame(next++));
        }
    }

    [Fact]
    public void Only_Four_Numbers_Are_Kept()
    {
        BufferedPlayerCommandInbox inbox = Warmed();
        for (ulong kept = 10; kept <= 50; kept += 10)
        {
            inbox.KeepStart(Session, kept);
        }

        ulong next = 2;
        for (ulong kept = 10; kept <= 50; kept += 10)
        {
            Starve(inbox, 30);
            Send(inbox, next, kept + 2);
            next = kept + 3;

            ulong first = Pop(inbox);
            Assert.Equal(kept < 50 ? kept : kept + 2, first);
            for (ulong popped = first; popped < kept + 2;)
            {
                popped = Pop(inbox);
            }
        }
    }

    [Fact]
    public void A_Number_Already_Popped_Takes_No_Place()
    {
        BufferedPlayerCommandInbox inbox = Warmed();
        Send(inbox, 2, 5);
        for (int i = 0; i < 4; i++)
        {
            Pop(inbox);
        }

        for (ulong old = 2; old <= 5; old++)
        {
            inbox.KeepStart(Session, old);
        }

        inbox.KeepStart(Session, 10);
        Starve(inbox, 30);
        Send(inbox, 6, 20);

        Assert.Equal(10UL, Pop(inbox));
    }

    // A number that no command reaches neither stops a skip nor holds the shed back.
    [Fact]
    public void A_Far_Number_Changes_Nothing()
    {
        BufferedPlayerCommandInbox inbox = Warmed();
        inbox.KeepStart(Session, 1_000_000);
        Starve(inbox, 10);
        Send(inbox, 2, 20);
        Assert.Equal(12UL, Pop(inbox));

        ulong next = 21;
        bool shed = false;
        for (int i = 0; i < 2 * BufferedPlayerCommandInbox.ShedWindowTicks && !shed; i++)
        {
            Pop(inbox);
            shed = inbox.GetPendingTicks(Session) == 1;
            inbox.Enqueue(Frame(next++));
        }

        Assert.True(shed);
    }

    [Fact]
    public void A_Number_Kept_Before_The_First_Command_Holds()
    {
        BufferedPlayerCommandInbox inbox = new();
        inbox.KeepStart(Session, 2);
        inbox.Enqueue(Frame(1));
        Pop(inbox);
        Starve(inbox, 10);
        Send(inbox, 2, 5);

        Assert.Equal(2UL, Pop(inbox));
    }

    [Fact]
    public void Remove_Forgets_The_Kept_Numbers()
    {
        BufferedPlayerCommandInbox inbox = Warmed();
        inbox.KeepStart(Session, 10);
        inbox.Remove(Session);
        inbox.Enqueue(Frame(1));
        Pop(inbox);
        Starve(inbox, 40);
        Send(inbox, 2, 20);

        Assert.Equal(20UL, Pop(inbox));
    }

    // Two frames a tick make the sender fast on the ninth, with the kept number still pending.
    [Fact]
    public void A_Fast_Sender_Starts_With_The_Folded_Command()
    {
        BufferedPlayerCommandInbox inbox = new();
        inbox.KeepStart(Session, 12);
        ulong next = 1;
        ulong popped = 0;
        while (!inbox.IsFastSender(Session))
        {
            Assert.True(popped < 12, "the kept number was popped before the sender became fast");
            Send(inbox, next, next + 1);
            next += 2;
            popped = Pop(inbox);
        }

        Assert.Equal(next - 1, popped);
        Assert.True(popped >= 12);
        Assert.Equal(0, inbox.GetPendingTicks(Session));
    }

    [Fact]
    public void Keeping_And_Popping_Allocate_Nothing()
    {
        BufferedPlayerCommandInbox inbox = Warmed();
        ulong sequence = 1;

        AllocationAssert.AtMost(
            0,
            () =>
            {
                sequence++;
                inbox.KeepStart(Session, sequence);
                inbox.Enqueue(Frame(sequence));
                inbox.TryPop(Session, out _);
            });
    }

    // Command 1 received and popped.
    private static BufferedPlayerCommandInbox Warmed()
    {
        BufferedPlayerCommandInbox inbox = new();
        inbox.Enqueue(Frame(1));
        Pop(inbox);
        return inbox;
    }

    private static void Starve(BufferedPlayerCommandInbox inbox, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            Assert.False(inbox.TryPop(Session, out _));
        }
    }

    private static void Send(BufferedPlayerCommandInbox inbox, ulong first, ulong last, float forward = 0f)
    {
        for (ulong sequence = first; sequence <= last; sequence++)
        {
            inbox.Enqueue(Frame(sequence, forward));
        }
    }

    private static ulong Pop(BufferedPlayerCommandInbox inbox)
    {
        Assert.True(inbox.TryPop(Session, out PlayerCommandFrame frame));
        return frame.Sequence;
    }

    private static PlayerCommandFrame Frame(ulong sequence, float forward = 0f)
    {
        return new PlayerCommandFrame(
            Session,
            sequence,
            PlayerModeSwitchIntent.None,
            new PlayerMoveIntent(forward, 0f),
            PlayerLookIntent.None,
            PrimaryUsePressed: false);
    }
}

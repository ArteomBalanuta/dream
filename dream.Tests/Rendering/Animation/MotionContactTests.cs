using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Xunit;

namespace Dream.Tests.Rendering.ActorAnimation;

public sealed class MotionContactTests
{
    private static List<FootContact> Listen(MotionRig rig, int frames)
    {
        List<FootContact> heard = [];
        for (int i = 0; i < frames; i++)
        {
            rig.Step();
            heard.AddRange(rig.System.Contacts.ToArray());
        }

        return heard;
    }

    [Fact]
    public void AWalkGivesOneContactForEachStep()
    {
        MotionRig rig = new();
        rig.Move(.64f);
        rig.Run(.5f);

        List<FootContact> heard = Listen(rig, 240);

        Assert.InRange(heard.Count(c => c.Foot == 0), 3, 5);
        Assert.InRange(heard.Count(c => c.Foot == 1), 3, 5);
        Assert.All(heard, c =>
        {
            Assert.Equal(rig.Facts.Actor, c.Actor);
            Assert.Equal(.64f, c.Speed, 3);
            Assert.InRange(c.Position.Y, 0f, .15f);
        });
    }

    [Fact]
    public void StandingAndTheFirstFrameGiveNone()
    {
        MotionRig rig = new();
        Assert.Empty(Listen(rig, 120));

        MotionRig walking = new();
        walking.Move(.64f);
        Assert.Empty(Listen(walking, 1));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void TheAirAndTheDeadGiveNone(bool grounded, bool alive)
    {
        MotionRig rig = new();
        rig.Move(.64f);
        rig.Facts = rig.Facts with { Grounded = grounded, IsAlive = alive };

        Assert.Empty(Listen(rig, 180));
    }
}

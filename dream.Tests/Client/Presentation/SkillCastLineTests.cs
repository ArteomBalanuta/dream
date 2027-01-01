using Dream.Client.Presentation;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Presentation;

public sealed class SkillCastLineTests
{
    private static readonly float[] Marks = [0.125f, 0.21875f, 0.46875f];

    [Fact]
    public void CastsComeOut_InTheOrderTheyCame_WithWhatTheyBrought()
    {
        SkillCastLine line = new();
        line.Add("skill.bolt", Vector3.UnitX, default, 2.0);
        line.Add("skill.cleave", Vector3.UnitZ, Marks, 2.5);

        Assert.Equal(2, line.Count);
        Assert.True(line.TryTake(out SkillCast first));
        Assert.Equal(("skill.bolt", Vector3.UnitX, 2.0), (first.Key, first.Direction, first.ArrivedSeconds));
        Assert.True(first.Marks.IsEmpty);
        Assert.True(line.TryTake(out SkillCast second));
        Assert.Equal(("skill.cleave", Vector3.UnitZ, 2.5), (second.Key, second.Direction, second.ArrivedSeconds));
        Assert.Equal(Marks, second.Marks.ToArray());
        Assert.False(line.TryTake(out _));
        Assert.Equal(0, line.Count);
    }

    [Fact]
    public void ANinthCast_DropsTheOldest_AndThatIsLoggedOnce()
    {
        List<string> log = [];
        SkillCastLine line = new(log.Add);
        for (int i = 1; i <= SkillCastLine.Capacity + 2; i++)
        {
            line.Add($"skill.{i}", Vector3.UnitX, default, i);
        }

        Assert.Equal(8, line.Count);
        Assert.Single(log);
        for (int i = 3; i <= 10; i++)
        {
            Assert.True(line.TryTake(out SkillCast cast));
            Assert.Equal($"skill.{i}", cast.Key);
        }
    }

    [Fact]
    public void LeavingCombat_DropsTheCastsThatNeedIt_AndKeepsTheOrderOfTheOthers()
    {
        SkillCastLine line = new();
        // Twice round the ring first, so the entries that stay have to move across its end.
        for (int i = 0; i < 13; i++)
        {
            line.Add("skill.mend", Vector3.UnitX, default, i);
            line.TryTake(out _);
        }

        line.Add("skill.cleave", Vector3.UnitX, default, 20);
        line.Add("skill.mend", Vector3.UnitX, default, 21);
        line.Add("skill.bolt", Vector3.UnitX, default, 22);
        line.Add("skill.mend", Vector3.UnitX, default, 23);
        line.DropCombatCasts();

        Assert.Equal(2, line.Count);
        Assert.True(line.TryTake(out SkillCast first));
        Assert.True(line.TryTake(out SkillCast second));
        Assert.Equal((21.0, 23.0), (first.ArrivedSeconds, second.ArrivedSeconds));
    }

    [Fact]
    public void Clear_EmptiesTheLine()
    {
        SkillCastLine line = new();
        line.Add("skill.bolt", Vector3.UnitX, default, 1);
        line.Clear();

        Assert.Equal(0, line.Count);
        Assert.False(line.TryTake(out _));
    }

    [Fact]
    public void AFullAndOverflowingLine_AllocatesNothing()
    {
        SkillCastLine line = new(static _ => { });
        int taken = 0;

        AllocationAssert.AtMost(0, () =>
        {
            for (int i = 0; i < 10; i++)
            {
                line.Add("skill.bolt", Vector3.UnitX, Marks, i);
            }

            line.DropCombatCasts();
            line.Add("skill.mend", Vector3.UnitX, default, 11);
            while (line.TryTake(out _))
            {
                taken++;
            }
        });

        Assert.True(taken > 0);
    }
}

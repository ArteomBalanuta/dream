using System.Reflection;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Utilities;
using Xunit;

namespace Dream.Tests.Simulation.SkillContracts;

public sealed class CastMessagesTests
{
    private static (string Name, Type Type)[] FieldsOf<T>() =>
        typeof(T).GetConstructors()
            .Single(constructor => constructor.GetParameters().Length > 0)
            .GetParameters()
            .Select(parameter => (parameter.Name!, parameter.ParameterType))
            .ToArray();

    [Fact]
    public void The_Messages_Have_Their_Final_Form()
    {
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(CastEndReason)));
        Assert.Equal(["Died", "LeftCombat"], Enum.GetNames<CastEndReason>());
        Assert.Equal(1, (byte)CastEndReason.Died);
        Assert.Equal(2, (byte)CastEndReason.LeftCombat);

        Assert.Equal(
            [("ActorId", typeof(int)), ("StartTick", typeof(ulong)), ("Tick", typeof(ulong)), ("Reason", typeof(CastEndReason))],
            FieldsOf<CastEndDelta>());
        Assert.Equal(
            [("ActorId", typeof(int)), ("StartTick", typeof(ulong)), ("EndTick", typeof(ulong)), ("Percent", typeof(int))],
            FieldsOf<StrengthenDelta>());

        foreach (Type type in new[] { typeof(CastEndDelta), typeof(StrengthenDelta) })
        {
            Assert.True(type.IsValueType);
            Assert.Equal(4, type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Length);
        }
    }

    [Fact]
    public void Extreme_Numbers_Never_Throw()
    {
        var end = new CastEndDelta(int.MinValue, ulong.MaxValue, 0, (CastEndReason)byte.MaxValue);
        var strengthen = new StrengthenDelta(int.MaxValue, ulong.MaxValue, 0, int.MinValue);

        Assert.Equal(end, end with { });
        Assert.Equal(strengthen, strengthen with { });
        Assert.NotEqual(end, default);
        Assert.NotEqual(strengthen, default);
        Assert.NotEmpty(end.ToString());
        Assert.NotEmpty(strengthen.ToString());
    }

    [Fact]
    public void Members_Allocate_Nothing()
    {
        ulong seen = 0;

        AllocationAssert.AtMost(0, () =>
        {
            var end = new CastEndDelta(3, 100, 120, CastEndReason.Died);
            var strengthen = new StrengthenDelta(3, 100, 740, 25);
            (int actor, ulong start, ulong tick, CastEndReason reason) = end;
            seen += (ulong)actor + start + tick + (ulong)reason + strengthen.EndTick + (ulong)strengthen.Percent;
            seen += end.Equals(end) && strengthen == strengthen with { } ? 1UL : 0UL;
            seen += (ulong)(end.GetHashCode() & 1) + (ulong)(strengthen.GetHashCode() & 1);
        });

        Assert.True(seen > 0);
    }
}

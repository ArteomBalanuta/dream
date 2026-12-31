using Dream.Client.Presentation;
using Dream.Simulation.Content;
using Dream.Simulation.World;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Presentation;

public sealed class SkillCastFactsTests
{
    [Theory]
    [InlineData(SkillKind.MeleeArc)]
    [InlineData(SkillKind.RangedBolt)]
    [InlineData(SkillKind.SelfHeal)]
    public void KeyOf_IsTheFirstShippedSkillOfTheCastsKind(SkillKind kind)
    {
        string expected = ContentCatalog.Shipped.Skills.First(skill => skill.Kind == kind).Key;

        Assert.Equal(expected, SkillCastFacts.KeyOf(Cast(kind)));
    }

    [Fact]
    public void KeyOf_AKindNoSkillHas_IsNull_AndAKnownOneIsNot()
    {
        Assert.NotNull(SkillCastFacts.KeyOf(Cast(SkillKind.MeleeArc)));
        Assert.Null(SkillCastFacts.KeyOf(Cast((SkillKind)99)));
    }

    [Fact]
    public void MarksOf_AMeleeArc_AreTheEndsOfWindupActiveAndRecovery()
    {
        Assert.Equal([8f / 64f, 14f / 64f, 30f / 64f], SkillCastFacts.MarksOf("skill.cleave").ToArray());
        Assert.True(SkillCastFacts.MarksOf("skill.bolt").IsEmpty);
        Assert.True(SkillCastFacts.MarksOf("skill.mend").IsEmpty);
        Assert.True(SkillCastFacts.MarksOf("skill.unheard-of").IsEmpty);
    }

    [Theory]
    [InlineData("skill.cleave", true)]
    [InlineData("skill.bolt", true)]
    [InlineData("skill.mend", false)]
    [InlineData("skill.unheard-of", false)]
    public void NeedsCombat_IsTrueForTheSkillsTheServerRefusesOutsideCombat(string key, bool needs)
    {
        Assert.Equal(needs, SkillCastFacts.NeedsCombat(key));
    }

    [Fact]
    public void TheFacts_AllocateNothing()
    {
        CastEventDelta cast = Cast(SkillKind.MeleeArc);
        int seen = 0;

        AllocationAssert.AtMost(0, () =>
        {
            string? key = SkillCastFacts.KeyOf(in cast);
            if (key is not null && SkillCastFacts.NeedsCombat(key))
            {
                seen += SkillCastFacts.MarksOf(key).Length;
            }
        });

        Assert.True(seen > 0);
    }

    private static CastEventDelta Cast(SkillKind kind) => new(2, kind, Vector3.Zero, Vector3.UnitX, 3f);
}

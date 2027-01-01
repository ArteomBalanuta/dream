using System.Runtime.CompilerServices;
using Dream.Client.Scenes;
using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using Dream.Rendering.SkillEffects.Looks;
using Dream.Tests.Rendering.SkillContracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

// The signatures the looks of the skills are built on.
public class SkillFxSignatureTests
{
    [Fact]
    public void The_Scene_Draws_Nothing_Yet()
    {
        FxInstance[] destination = new FxInstance[8];
        PlayScene scene = (PlayScene)RuntimeHelpers.GetUninitializedObject(typeof(PlayScene));
        scene.UpdateCastEffects(null!, 0f, 1f / 64f);
        Assert.Equal(5, scene.WriteCastEffects(destination, 5));
        Assert.All(destination, quad => Assert.Equal(default, quad));
        Assert.Equal(64, SkillFxDirector.MaxCasts);
        Assert.Equal(512, SkillFxDirector.HeldBudget);
    }

    [Fact]
    public void A_Cast_View_Holds_What_The_Cast_Says()
    {
        ScriptedRunningCasts casts = new();
        casts.Cast("skill.dash-strike", 7, 0.1f, isLocal: true, origin: new Vector3(1f, 2f, 3f),
            direction: Vector3.UnitX);

        CastView view = CastView.From(in casts[0]);
        Assert.Equal((casts[0].Serial, 7, true, "skill.dash-strike", 0.1f),
            (view.Serial, view.CasterActorId, view.IsLocal, view.SkillKey, view.AgeSeconds));
        Assert.Equal((casts[0].Marks, Vector3.UnitX, (Vector3?)null, new Vector3(1f, 2f, 3f)),
            (view.Marks, view.Direction, view.Target, view.Feet));
        Assert.Equal((float.PositiveInfinity, float.PositiveInfinity), (view.EndedAtSeconds, view.BodyStopsAtSeconds));
    }

    [Theory]
    [InlineData("skill.whirlwind", SkillLook.Whirlwind)]
    [InlineData("skill.leap-slam", SkillLook.LeapSlam)]
    [InlineData("skill.ground-slam", SkillLook.GroundSlam)]
    [InlineData("skill.dash-strike", SkillLook.DashStrike)]
    [InlineData("skill.multishot", SkillLook.Multishot)]
    [InlineData("skill.falling-star", SkillLook.FallingStar)]
    [InlineData("skill.frost-nova", SkillLook.FrostNova)]
    [InlineData("skill.war-cry", SkillLook.WarCry)]
    [InlineData("skill.cleave", SkillLook.None)]
    [InlineData("nothing", SkillLook.None)]
    public void A_Skill_Names_Its_Look(string skillKey, SkillLook look) => Assert.Equal(look, SkillLooks.Of(skillKey));

    [Fact]
    public void Each_Look_And_Sound_Has_Its_Name()
    {
        Type[] looks =
        [
            typeof(WhirlwindLook), typeof(LeapSlamLook), typeof(GroundSlamLook), typeof(DashStrikeLook),
            typeof(MultishotLook), typeof(FallingStarLook), typeof(FrostNovaLook), typeof(WarCryLook),
            typeof(AuraLook), typeof(AimMarkLook)
        ];

        Assert.All(looks, look => Assert.True(look.IsAbstract && look.IsSealed, look.Name));
        Assert.Equal(17, Enum.GetValues<SkillSound>().Length);
    }
}

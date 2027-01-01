using System.Runtime.CompilerServices;
using Dream.Client.Scenes;
using Dream.Rendering.Effects;
using Dream.Rendering.SkillContracts;
using Dream.Rendering.SkillEffects;
using Dream.Rendering.SkillEffects.Looks;
using Dream.Tests.Rendering.SkillContracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

// The signatures the looks of the skills are built on. None of them shows anything yet.
public class SkillFxSignatureTests
{
    private sealed class Stage : ISkillFxStage
    {
        public int Calls;

        public bool Emit(in FxParticle particle)
        {
            Calls++;
            return true;
        }

        public void HoldLight(Vector3 position, float radius, Vector3 color) => Calls++;

        public void Kick(Vector3 direction, float strength, float seconds) => Calls++;

        public void Sound(SkillSound sound, Vector3 position, float volume, float pitch) => Calls++;
    }

    private sealed class World : ISkillFxWorld
    {
        public bool TryBody(int actorId, out Vector3 centre)
        {
            centre = Vector3.Zero;
            return true;
        }

        public bool TryGround(Vector3 near, out float y)
        {
            y = 0f;
            return true;
        }

        public float FreeLength(Vector3 origin, Vector3 direction, float range) => range;

        public bool HoldsBow(int actorId) => false;
    }

    [Fact]
    public void Nothing_Is_Drawn_Yet()
    {
        Stage stage = new();
        ScriptedRunningCasts casts = new();
        casts.Cast("skill.dash-strike", 7, 0.1f, isLocal: true, origin: new Vector3(1f, 2f, 3f),
            direction: Vector3.UnitX);
        FxInstance[] destination = new FxInstance[8];
        AimPreview aim = new(true, "skill.leap-slam", Vector3.One, 2.5f, AimVerdict.Possible, null);

        SkillFxDirector director = new(stage, new World());
        SkillFxFrame frame = new(1f / 64f, Vector3.Zero,
            new FxViewBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ), 0f, 1f, false, 1d);
        director.Advance(casts, in frame);
        Assert.Equal(3, director.WriteHeld(destination, 3, in aim));
        director.OnDamage(9, Vector3.One);
        director.Clear();
        Assert.Equal(64, SkillFxDirector.MaxCasts);
        Assert.Equal(512, SkillFxDirector.HeldBudget);

        CastView view = CastView.From(in casts[0]);
        Assert.Equal((casts[0].Serial, 7, true, "skill.dash-strike", 0.1f),
            (view.Serial, view.CasterActorId, view.IsLocal, view.SkillKey, view.AgeSeconds));
        Assert.Equal((casts[0].Marks, Vector3.UnitX, (Vector3?)null, new Vector3(1f, 2f, 3f)),
            (view.Marks, view.Direction, view.Target, view.Feet));
        Assert.Equal((float.PositiveInfinity, float.PositiveInfinity), (view.EndedAtSeconds, view.BodyStopsAtSeconds));

        Assert.False(new HeldQuads().TryAdd(default));
        Assert.Equal(0, GroundFigures.CutRing(Vector3.Zero, 3f, 12, 0f, 1.06f, destination));
        new SkillHitSounds(stage).OnDamage([view], 9, Vector3.One);

        PlayScene scene = (PlayScene)RuntimeHelpers.GetUninitializedObject(typeof(PlayScene));
        scene.UpdateCastEffects(null!, 0f, 1f / 64f);
        Assert.Equal(5, scene.WriteCastEffects(destination, 5));

        Assert.Equal(0, stage.Calls);
        Assert.All(destination, quad => Assert.Equal(default, quad));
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

using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Rendering.SkillEffects.Support;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

// Which damage sounds as a skill's. Whirlwind strikes at ticks 10 and 30 in a radius of 3 m, Dash Strike from
// tick 5 to 21 over 5 m, Multishot from its release at 14 for 8 ticks over 14 m. 0.2 s are 12.8 ticks.
public class SkillHitSoundsTests
{
    private const string Whirlwind = "skill.whirlwind";
    private const string Dash = "skill.dash-strike";
    private const string Multishot = "skill.multishot";

    private static readonly Vector3 Near = new(2f, 0.9f, 0f);

    private readonly FakeStage _stage = new();
    private readonly FakeWorld _world = new();
    private readonly SkillHitSounds _hits;

    public SkillHitSoundsTests()
    {
        _world.Bodies[1] = new Vector3(0f, 0.9f, 0f);
        _world.Bodies[2] = new Vector3(0f, 0.9f, 0f);
        _hits = new SkillHitSounds(_stage, _world);
    }

    private static CastView View(
        string key, float tick, int serial = 1, int caster = 1, float endedAtTick = float.PositiveInfinity) => new(
        serial, caster, false, key, tick / 64f, SkillTiming.Of(key).MarkSeconds, Vector3.UnitX, null, Vector3.Zero,
        endedAtTick / 64f, endedAtTick / 64f);

    private int Damage(CastView cast, Vector3 place, int target = 9) => _hits.OnDamage([cast], target, place);

    [Fact]
    public void A_Hit_Sounds_Once_Per_Strike()
    {
        // 0.19 s before the first strike and after the second.
        Assert.Equal(0, Damage(View(Whirlwind, 10f - 12.2f), Near));
        (SkillSound sound, Vector3 place, float volume, float pitch) = Assert.Single(_stage.Sounds);
        Assert.Equal((SkillSound.WhirlwindHit, Near, 0.7f), (sound, place, volume));
        Assert.InRange(pitch, 0.96f, 1.04f);

        // Further targets of the same strike are its, and are silent.
        Assert.Equal(0, Damage(View(Whirlwind, 10f), Near, target: 10));
        Assert.Equal(0, Damage(View(Whirlwind, 12f), -Near + new Vector3(0f, 1.8f, 0f), target: 11));
        Assert.Single(_stage.Sounds);

        Assert.Equal(0, Damage(View(Whirlwind, 30f + 12.2f), Near));
        Assert.Equal(2, _stage.Sounds.Count);

        // The dash counts its whole way for its whole time, the arrows their whole fan for their flight.
        Assert.Equal(0, Damage(View(Dash, 5f, serial: 2), new Vector3(5.5f, 0.9f, 0.9f)));
        Assert.Equal(0, Damage(View(Dash, 33f, serial: 2), new Vector3(1f, 0.9f, 0f)));
        Assert.Equal(0, Damage(View(Multishot, 22f, serial: 3), new Vector3(13f, 0.9f, 4f)));
        Assert.Equal(0, Damage(View(Multishot, 34f, serial: 3), new Vector3(6f, 0.9f, -1f)));
        Assert.Equal(
            [SkillSound.WhirlwindHit, SkillSound.WhirlwindHit, SkillSound.DashStrikeHit, SkillSound.MultishotHit],
            _stage.Sounds.Select(heard => heard.Sound));

        // The youngest of two casters, wherever it stands in the list.
        _stage.Sounds.Clear();
        CastView old = View(Whirlwind, 14f, serial: 4), young = View(Whirlwind, 8f, serial: 5, caster: 2);
        Assert.Equal(1, _hits.OnDamage([old, young], 9, Near));
        Assert.Equal(0, _hits.OnDamage([young, old], 9, Near));
        Assert.Single(_stage.Sounds);

        _stage.Keep = false;
        CastView[] casts = [old, young, View(Dash, 10f, serial: 6), View(Multishot, 16f, serial: 7)];
        AllocationAssert.AtMost(0, () => _hits.OnDamage(casts, 9, Near));
    }

    [Fact]
    public void Other_Damage_Is_Silent()
    {
        // 0.21 s before the first strike and after the second.
        Assert.Equal(-1, Damage(View(Whirlwind, 10f - 13.5f), Near));
        Assert.Equal(-1, Damage(View(Whirlwind, 30f + 13.5f), Near));

        // Outside the area, the caster itself, a value that is not finite, no cast at all.
        Assert.Equal(-1, Damage(View(Whirlwind, 10f), new Vector3(3.6f, 1.25f, 0f)));
        Assert.Equal(-1, Damage(View(Dash, 10f), new Vector3(3f, 0.9f, 1.6f)));
        Assert.Equal(-1, Damage(View(Multishot, 18f), new Vector3(3f, 0.9f, 3f)));
        Assert.Equal(-1, Damage(View(Whirlwind, 10f), Near, target: 1));
        Assert.Equal(-1, Damage(View(Whirlwind, 10f), new Vector3(float.NaN, 0f, 0f)));
        Assert.Equal(-1, _hits.OnDamage([], 9, Near));

        // No strike counts after an early end.
        Assert.Equal(-1, Damage(View(Whirlwind, 10f, endedAtTick: 8f), Near));
        Assert.Equal(-1, Damage(View(Whirlwind, 30f, endedAtTick: 20f), Near));

        // Skills whose hits have no sound of their own.
        CastView cleave = View(Whirlwind, 10f) with { SkillKey = "skill.cleave" };
        Assert.Equal(-1, Damage(cleave, Near));
        Assert.Equal(-1, Damage(View(Whirlwind, 10f) with { SkillKey = "skill.nothing" }, Near));
        Assert.Equal(-1, Damage(View("skill.frost-nova", 16f), Near));

        Assert.Empty(_stage.Sounds);
    }

    [Fact]
    public void Arrows_Spark_On_Their_Targets()
    {
        DirectorRig rig = new(new LookTable());
        rig.World.Bodies[1] = new Vector3(0f, 0.9f, 0f);
        // The fan opens where the arrows left, not where the cast began.
        rig.Casts.Add(Multishot, local: true, origin: new Vector3(0f, 0f, 30f));
        rig.Draw();
        rig.Run(18f / 64f);
        int before = rig.Stage.Particles.Count;

        for (int target = 0; target < 7; target++)
        {
            Vector3 place = new(6f, 0.9f, (target - 3) * 0.5f);
            rig.Director.OnDamage(2 + target, place);

            FxParticle[] sparks = rig.Stage.Particles.Skip(before).ToArray();
            before = rig.Stage.Particles.Count;
            Assert.Equal(target < 6 ? 4 : 0, sparks.Length);
            Assert.All(sparks, spark =>
            {
                Assert.Equal(FxParticleKind.Spark, spark.Kind);
                Assert.InRange((spark.Position - place).Length, 0f, 0.01f);
            });
        }

        Assert.Single(rig.Stage.Sounds, heard => heard.Sound == SkillSound.MultishotHit);
        Assert.Empty(rig.Faults);
    }
}

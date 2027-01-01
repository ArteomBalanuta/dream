using Dream.Rendering.Effects;
using Dream.Rendering.SkillContracts;
using Dream.Rendering.SkillEffects;
using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Rendering.SkillEffects.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

// The rules over all looks. What a single look shows is in the test class of that look.
public class SkillLookTests
{
    private const string Star = "skill.falling-star", Dash = "skill.dash-strike";

    public static TheoryData<string> Skills => new(Crowd.Keys);

    // A cast of a skill with what its look needs to show all of itself: a target, or a body on its way.
    internal static LookBench Bench(string key)
    {
        LookBench bench = new(key);
        if (key == Star)
        {
            bench.Target = new Vector3(7f, 0f, 0f);
        }

        // 5 m between departure and stop, as the dash goes.
        if (key == Dash)
        {
            bench.Path = tick => new Vector3(5f * Math.Clamp((tick - 5f) / 16f, 0f, 1f), 0f, 0f);
        }

        return bench;
    }

    [Fact]
    public void Every_Skill_With_Marks_Has_A_Look()
    {
        LookTable looks = new();
        SkillDefinition[] marked = ContentCatalog.Shipped.Skills
            .Where(skill => skill.Timing.Marks.Length > 0 && skill.Key != "skill.cleave")
            .ToArray();

        Assert.True(marked.Length >= 8);
        Assert.All(marked, skill =>
        {
            SkillLook look = SkillLooks.Of(skill.Key);
            Assert.True(look != SkillLook.None, $"{skill.Key} has marks and no look");
            Assert.InRange(looks.MarksNeeded(look), 1, skill.Timing.Marks.Length);
        });
    }

    // The exceptions are those the design names: the star, and the shards of ice, none larger than 0.7 m.
    [Theory]
    [MemberData(nameof(Skills))]
    public void Nothing_Covers_The_Fight(string key)
    {
        Func<int, FxInstance, bool>? excepted = key switch
        {
            Star => (tick, quad) =>
                tick >= 32 && tick < 56 && LookRules.Across(new Vector3(7f, 0f, 0f), quad.Position) < 0.1f,
            "skill.frost-nova" => (_, quad) =>
                quad.Stretch >= 0f && (int)quad.Frame is (int)FxFrame.Bolt0 or (int)FxFrame.Bolt0 + 1 &&
                2f * quad.HalfSize <= 0.7f,
            _ => null
        };
        // Thin lines and not a ring: at the least room the dash keeps three of at most 5 m.
        Func<int, (int Quads, float Area)>? least = key switch
        {
            Star => tick => tick < 56 ? (14, 4f) : (LookRules.LeastQuads, LookRules.LeastArea),
            Dash => _ => (LookRules.LeastQuads, 7f),
            _ => null
        };
        LookRules.Check(() => Bench(key), excepted, least);
    }

    [Theory]
    [MemberData(nameof(Skills))]
    public void Each_Level_Keeps_Its_Limits(string key)
    {
        (LookDetail Detail, int Quads, int Particles)[] limits =
            [(LookDetail.Full, 24, 48), (LookDetail.Half, 14, 24), (LookDetail.Core, 8, 10)];
        bool[]? shown = null;
        foreach ((LookDetail detail, int quads, int particles) in limits)
        {
            LookBench bench = Bench(key);
            bench.Detail = detail;
            bool[] cores = new bool[bench.LastTick + 32];
            for (int tick = 0; tick < cores.Length; tick++)
            {
                (FxInstance[] core, FxInstance[] all) = bench.Write(tick);
                cores[tick] = core.Length > 0;
                Assert.InRange(all.Length, 0, quads);
                Assert.InRange(LookRules.Area(all), 0f, 700f);
            }

            LookBench played = Bench(key);
            played.Detail = detail;
            Assert.InRange(played.Play().Particles.Count, 0, particles);

            // The core is there at every level whenever it is there in full.
            shown ??= cores;
            Assert.Equal(shown, cores);
        }
    }

    [Theory]
    [MemberData(nameof(Skills))]
    public void Nonsense_Harms_No_Look(string key)
    {
        // What the director lets through to a look: far and huge places, no direction, no target, no body, no
        // ground, and a world that answers nonsense about the way.
        Vector3 far = new(1e6f, -1e6f, 1e6f);
        Action<LookBench>[] benches =
        [
            bench => bench.Direction = Vector3.Zero,
            bench => bench.Direction = far,
            bench => bench.Target = null,
            bench => bench.Target = far,
            bench => bench.HasBody = false,
            bench => bench.Path = _ => far,
            bench => bench.World.Ground = _ => null,
            bench => bench.World.Ground = _ => float.NaN,
            bench => bench.World.Free = float.NaN,
            bench => bench.World.Free = -1f,
            bench => bench.Marks = bench.Marks.Select((_, i) => 1e6f - 8f + i).ToArray()
        ];
        foreach (Action<LookBench> twist in benches)
        {
            LookBench bench = Bench(key);
            twist(bench);
            for (int tick = 0; tick <= 100; tick += 2)
            {
                Finite(bench.Write(tick).All);
                if (bench.TryLight(tick, out LookLight light))
                {
                    Finite(light.Place);
                    Finite(light.Colour);
                }
            }

            // Playing walks every tick up to the last mark.
            if (bench.LastTick < 1000)
            {
                Finite(bench.Play());
            }
        }

        // And the whole way through the director, with everything a cast can get wrong.
        float[] shipped = SkillTiming.Of(key).MarkSeconds.ToArray();
        float[][] marks =
        [
            [], shipped[..1], shipped[..^1], shipped.Reverse().ToArray(), shipped.Select(_ => float.NaN).ToArray(),
            shipped.Select((_, i) => 1e30f * (i + 1)).ToArray(), shipped
        ];
        Vector3[] vectors = [new(float.NaN), new(float.PositiveInfinity), new(1e30f), new(1e6f), Vector3.Zero];
        float[] ages = [float.NaN, float.PositiveInfinity, 1e30f, -1e30f, 0f];
        foreach (float[] wrong in marks)
        {
            foreach (Vector3 vector in vectors)
            {
                foreach (float age in ages)
                {
                    DirectorRig rig = new(new LookTable());
                    rig.World.Bodies[1] = new Vector3(0f, 0.5f, 0f);
                    rig.ViewCentre = age == 0f && wrong.Length == 1 ? vector : Vector3.Zero;
                    rig.Casts.Add(
                        key, local: true, age: age, origin: age == 0f ? Vector3.Zero : vector, direction: vector,
                        target: vector, marks: wrong);
                    rig.Draw();
                    for (int step = 0; step < 24; step++)
                    {
                        rig.Step(4f / 64f);
                        Finite(rig.Quads.Take(rig.End));
                        rig.Director.OnDamage(2, vector);
                    }

                    Finite(rig.Stage);
                    Assert.Empty(rig.Faults.Where(fault => fault.Fault is not InvalidOperationException));
                }
            }
        }
    }

    private static void Finite(Vector3 value) =>
        Assert.True(float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z), value.ToString());

    private static void Finite(IEnumerable<FxInstance> quads) => Assert.All(quads, quad =>
    {
        Finite(quad.Position);
        Finite(new Vector3(quad.HalfSize, quad.Rotation, quad.Stretch));
        Finite(new Vector3(quad.Frame, quad.DepthBias, 0f));
    });

    private static void Finite(FakeStage stage)
    {
        Assert.All(stage.Particles, particle =>
        {
            Finite(particle.Position);
            Finite(particle.Velocity);
            Finite(new Vector3(particle.Life, particle.StartHalfSize, particle.EndHalfSize));
            Finite(new Vector3(particle.Rotation, particle.Age, particle.Color.W));
            Finite(new Vector3(particle.Color.X, particle.Color.Y, particle.Color.Z));
        });
        Assert.All(stage.Sounds, sound => Finite(sound.Place));
        Assert.All(stage.Kicks, kick => Finite(kick.Direction));
        Assert.All(stage.Lights, light =>
        {
            Finite(light.Place);
            Finite(light.Colour);
        });
    }
}

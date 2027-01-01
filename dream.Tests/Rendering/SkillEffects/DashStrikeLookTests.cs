using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using Dream.Tests.Rendering.SkillEffects.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

// Dash Strike: off at tick 5, held from 9 to 11, stops at 21, over at 42; 5 m far.
public class DashStrikeLookTests
{
    private const string Key = "skill.dash-strike";
    private const int Depart = 5, Held = 11, Stop = 21;

    // 5 m along +X between departure and stop, or as far as a wall lets it.
    private static Vector3 Dash(float ticks, float wall = 5f) =>
        new(MathF.Min(5f * Math.Clamp((ticks - Depart) / (Stop - Depart), 0f, 1f), wall), 0f, 0f);

    private static LookBench Bench() => new(Key) { Path = ticks => Dash(ticks) };

    // The look remembers where the body was, so it is shown every tick up to the one asked for.
    private static (FxInstance[] Core, FxInstance[] All) WalkTo(LookBench bench, int tick)
    {
        for (int at = 0; at < tick; at++)
        {
            bench.Write(at);
        }

        return bench.Write(tick);
    }

    private static IEnumerable<FxInstance> Lines(IEnumerable<FxInstance> quads) =>
        quads.Where(quad => quad.Frame is (float)FxFrame.Bolt0 or (float)FxFrame.Bolt0 + 1f);

    private static IEnumerable<FxInstance> Edge(IEnumerable<FxInstance> quads) =>
        quads.Where(quad => quad.Frame == (float)FxFrame.Trail);

    private static IEnumerable<FxInstance> Cuts(IEnumerable<FxInstance> quads) =>
        quads.Where(quad => quad.Stretch < 0f && quad.Frame == 29f);

    // The length of a line piece seen from the side, as AddLine stretches it.
    private static float Length(in FxInstance quad) => 2f * quad.Stretch * quad.HalfSize * 0.625f / 1.35f;

    [Theory]
    [InlineData((int)LookDetail.Full, (int)LookRoom.Enough, 5)]
    [InlineData((int)LookDetail.Half, (int)LookRoom.Enough, 3)]
    [InlineData((int)LookDetail.Core, (int)LookRoom.Enough, 3)]
    [InlineData((int)LookDetail.Full, (int)LookRoom.Little, 5)]
    [InlineData((int)LookDetail.Full, (int)LookRoom.Least, 3)]
    public void The_Lines_Follow_The_Body(int detail, int room, int lines)
    {
        LookBench bench = Bench();
        (bench.Detail, bench.Room) = ((LookDetail)detail, (LookRoom)room);
        Assert.Empty(WalkTo(bench, Depart - 1).All);

        bench = Bench();
        (bench.Detail, bench.Room) = ((LookDetail)detail, (LookRoom)room);
        (FxInstance[] core, _) = WalkTo(bench, 15);
        Assert.Equal(lines, core.Length);
        Assert.Equal(lines, Lines(core).Count());
        float body = Dash(15).X;
        Assert.All(core, quad =>
        {
            float head = quad.Position.X + (Length(in quad) / 2f), tail = quad.Position.X - (Length(in quad) / 2f);
            Assert.InRange(head, body - 0.01f, body + 0.01f);
            Assert.InRange(tail, -0.01f, body);
        });
        if (lines == 5)
        {
            Assert.Equal([0.18f, 0.40f, 0.66f, 0.80f, 0.95f], core.Select(quad => quad.Position.Y).Order(),
                (a, b) => MathF.Abs(a - b) < 0.05f);
            Assert.Equal([-0.20f, -0.10f, 0.02f, 0.10f, 0.16f], core.Select(quad => quad.Position.Z).Order(),
                (a, b) => MathF.Abs(a - b) < 0.01f);
        }

        // Gone 0.16 s after the stop.
        Assert.Empty(Lines(bench.Write(Stop + 11).All));
    }

    [Fact]
    public void Against_A_Wall_The_Lines_Are_As_Long_As_The_Way_Made()
    {
        LookBench bench = new(Key) { Path = ticks => Dash(ticks, wall: 1.5f) };
        (FxInstance[] core, FxInstance[] all) = WalkTo(bench, 14);

        Assert.Equal(5, core.Length);
        Assert.All(core, quad => Assert.InRange(Length(in quad), 0.1f, 1.51f));
        Assert.All(Cuts(all), quad => Assert.InRange(quad.Position.X + quad.HalfSize * 0.75f, 0f, 1.51f));
    }

    [Fact]
    public void Other_Marks_Move_The_Lines()
    {
        LookBench bench = new(Key) { Path = ticks => Dash(ticks - 20f) };
        bench.Marks = [25f / 64f, 29f / 64f, 31f / 64f, 41f / 64f, 62f / 64f];

        Assert.Empty(WalkTo(bench, 24).All);
        for (int tick = 25; tick <= 35; tick++)
        {
            bench.Write(tick);
        }

        Assert.Equal(5, Lines(bench.Write(36).All).Count());
        Assert.NotEmpty(Edge(bench.Write(36).All));
    }

    [Fact]
    public void The_Edge_Swings_From_Right_To_Left_And_Cuts_Open_Beside_The_Way()
    {
        LookBench bench = Bench();
        (FxInstance[] core, FxInstance[] all) = WalkTo(bench, Held + 2);
        FxInstance[] early = Edge(all.Skip(core.Length)).ToArray();
        Assert.NotEmpty(early);
        Assert.All(early, quad => Assert.True(quad.Position.Z > 0f, $"on the right, not {quad.Position}"));

        for (int tick = Held + 3; tick < Stop; tick++)
        {
            bench.Write(tick);
        }

        (core, all) = bench.Write(Stop);
        FxInstance[] edge = Edge(all).ToArray();
        Assert.Equal(11, edge.Length);
        Assert.True(edge[0].Position.Z < 0f, $"on the left, not {edge[0].Position}");
        Assert.All(edge, quad =>
        {
            Assert.InRange(LookRules.Across(Dash(Stop), quad.Position), 0.65f, 1.2f);
            Assert.InRange(quad.Position.Y, 0.5f, 0.8f);
        });

        FxInstance[] cuts = Cuts(all).ToArray();
        Assert.NotEmpty(cuts);
        Assert.All(cuts, quad => Assert.InRange(MathF.Abs(LookRules.Bow(in quad).Z), 0.9f, 1.25f));

        bench.Detail = LookDetail.Half;
        (core, all) = bench.Write(Stop);
        Assert.Equal(5, Edge(all).Count());
        Assert.InRange(Cuts(all).Count(), 1, 4);
    }

    [Fact]
    public void A_Cut_Dash_Keeps_Its_Lines()
    {
        // Cut on the way: the body goes on to the stop, and only the lines go with it.
        DirectorRig rig = Cut(endedAt: 10, bodyStopsAt: Stop, out List<int> lines, out List<int> edge);
        Assert.Contains(12, lines);
        Assert.Contains(Stop, lines);
        Assert.DoesNotContain(40, lines);
        Assert.Empty(edge);
        Assert.Equal(SkillSound.DashStrikeCast, Assert.Single(rig.Stage.Sounds).Sound);
        Assert.DoesNotContain(rig.Stage.Particles, particle => particle.Kind == FxParticleKind.Ring);

        // Cut before the departure: nothing of the dash.
        rig = Cut(endedAt: 3, bodyStopsAt: 3, out lines, out edge);
        Assert.Empty(lines);
        Assert.Empty(edge);
        Assert.Empty(rig.Stage.Particles);
        Assert.Empty(rig.Stage.Sounds);
    }

    private static DirectorRig Cut(int endedAt, int bodyStopsAt, out List<int> lines, out List<int> edge)
    {
        DirectorRig rig = new(new LookTable());
        int serial = rig.Casts.Add(Key, local: true);
        rig.Casts.End(serial, endedAt / 64f, bodyStopsAt / 64f);
        lines = [];
        edge = [];
        for (int tick = 0; tick <= Stop + 30; tick++)
        {
            rig.World.Bodies[1] = Dash(Math.Min(tick, bodyStopsAt)) + new Vector3(0f, 0.5f, 0f);
            if (tick == 0)
            {
                rig.Draw();
            }
            else
            {
                rig.Step();
            }

            FxInstance[] drawn = rig.Quads.Take(rig.End).ToArray();
            if (Lines(drawn).Any())
            {
                lines.Add(tick);
            }

            if (Edge(drawn).Any())
            {
                edge.Add(tick);
            }
        }

        Assert.Empty(rig.Faults);
        return rig;
    }

    [Fact]
    public void Without_A_Direction_There_Are_No_Lines()
    {
        LookBench bench = Bench();
        bench.Direction = Vector3.Zero;

        Assert.Empty(WalkTo(bench, 15).All);
        Assert.False(bench.TryLight(15, out _));

        LookBench heard = new(Key) { Direction = Vector3.Zero };
        FakeStage stage = heard.Play();
        Assert.Empty(stage.Particles);
        Assert.Equal(SkillSound.DashStrikeCast, Assert.Single(stage.Sounds).Sound);
    }

    [Fact]
    public void Sounds_Push_And_Light_Are_Those_Of_The_Design()
    {
        LookBench bench = Bench();
        FakeStage stage = bench.Play();
        Assert.Equal(SkillSound.DashStrikeCast, Assert.Single(stage.Sounds).Sound);
        Assert.Empty(stage.Kicks);
        Assert.Equal(16, stage.Particles.Count(particle => particle.Kind == FxParticleKind.Ash));

        // A skid of two cracks, 1.2 m before the stop, for 3 s.
        FxParticle[] cracks = stage.Particles.Where(particle => particle.Kind == FxParticleKind.Ring).ToArray();
        Assert.Equal(2, cracks.Length);
        Assert.All(cracks, crack =>
        {
            Assert.Equal(3f, crack.Life);
            Assert.InRange(crack.Position.X, 3.8f, 4.5f);
            Assert.InRange(MathF.Abs(crack.Position.Z), 0.08f, 0.2f);
        });

        // The sound at the departure; dust there, on the way and at the stop.
        DirectorRig rig = new(new LookTable());
        rig.Casts.Add(Key, local: true);
        List<(int Tick, int Sounds)> heard = [];
        List<int> dust = [];
        for (int tick = 0; tick <= 42; tick++)
        {
            int sounds = rig.Stage.Sounds.Count, before = rig.Stage.Particles.Count;
            rig.World.Bodies[1] = Dash(tick) + new Vector3(0f, 0.5f, 0f);
            if (tick == 0)
            {
                rig.Draw();
            }
            else
            {
                rig.Step();
            }

            if (rig.Stage.Sounds.Count > sounds)
            {
                heard.Add((tick, rig.Stage.Sounds.Count - sounds));
            }

            dust.AddRange(rig.Stage.Particles.Skip(before)
                .Where(particle => particle.Kind == FxParticleKind.Ash).Select(_ => tick));
        }

        Assert.Equal([(Depart, 1)], heard);
        Assert.Equal(6, dust.Count(tick => tick == Depart));
        Assert.Equal(6, dust.Count(tick => tick > Depart && tick < Stop));
        Assert.Equal(4, dust.Count(tick => tick == Stop));
        Assert.Empty(rig.Faults);

        // A light with the body that rises over 0.1 s; no flash.
        bench = Bench();
        bench.Flashes = 0f;
        Vector3 peak = new Vector3(0.85f, 0.88f, 0.90f) * 0.6f;
        Assert.False(bench.TryLight(Depart - 1, out _));
        Assert.True(bench.TryLight(Depart + 3.2f, out LookLight light));
        Assert.Equal(3.4f, light.Radius);
        Assert.InRange((light.Colour - (peak * 0.5f)).Length, 0f, 0.01f);
        Assert.True(bench.TryLight(16, out light));
        Assert.InRange((light.Colour - peak).Length, 0f, 0.01f);
        Assert.InRange(LookRules.Across(Dash(16), light.Place), 0f, 0.01f);
        Assert.False(bench.TryLight(Stop + 11, out _));
    }

    // Thin lines, not a ring: at the least room they are those of the core, three lines of at most 5 m.
    [Fact]
    public void It_Keeps_The_Fight_Visible() => LookRules.Check(Bench, least: _ => (8, 7f));
}

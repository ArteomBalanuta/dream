using Dream.Rendering.Effects;
using Dream.Rendering.SkillContracts;
using Dream.Rendering.SkillEffects;
using Dream.Tests.Rendering.SkillEffects.Support;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

// The director's rules, proven with a look written for the test: cue n at mark n of the cast.
public class SkillFxDirectorTests
{
    private const string Leap = "skill.leap-slam";    // marks at ticks 10, 16, 40, 50, 75
    private const string Dash = "skill.dash-strike";  // 5, 9, 11, 21, 42
    private const string Star = "skill.falling-star"; // 32, 56, 60
    private const string Nova = "skill.frost-nova";   // 14, 22, 44

    private static float Ticks(int ticks) => ticks / 64f;

    private static DirectorRig Rig(int actor = 1)
    {
        DirectorRig rig = new();
        rig.World.Bodies[actor] = new Vector3(0f, 0.9f, 0f);
        return rig;
    }

    private static int FiredCount(DirectorRig rig, int cue) => rig.Looks.Fired.Count(fired => fired.Cue == cue);

    private static int Cores(DirectorRig rig) => rig.Quads.Take(rig.End).Count(quad => quad.HalfSize == TestLooks.CoreHalf);

    [Theory]
    [InlineData(30)]
    [InlineData(64)]
    [InlineData(144)]
    public void Every_Cue_Fires_Once_In_The_Frame_Of_Its_Mark(int framesPerSecond)
    {
        DirectorRig rig = Rig();
        int leap = rig.Casts.Add(Leap, local: true);
        // Two marks that fall into one frame, and marks the shipped skill does not have.
        int other = rig.Casts.Add(Leap, marks: [Ticks(20), Ticks(20) + 0.001f, 0.9f]);
        Dictionary<(int, int), int> expected = [];
        rig.Draw();

        for (int frame = 0; frame < framesPerSecond * 3 / 2; frame++)
        {
            rig.Step(1f / framesPerSecond);
            foreach (int serial in new[] { leap, other })
            {
                for (int i = 0; i < rig.Casts.Count; i++)
                {
                    RunningCast cast = rig.Casts[i];
                    for (int mark = 0; cast.Serial == serial && mark < cast.Marks.Length; mark++)
                    {
                        if (cast.Passed(cast.Marks.Span[mark]))
                        {
                            expected[(serial, mark)] = rig.Looks.Step;
                        }
                    }
                }
            }
        }

        Assert.Equal(8, expected.Count);
        Assert.Equal(8, rig.Looks.Fired.Count);
        Assert.All(rig.Looks.Fired, fired => Assert.Equal(expected[(fired.Serial, fired.Cue)], fired.Step));
        Assert.Equal([0, 1], rig.Looks.Fired.Where(fired => fired.Serial == other && fired.Cue < 2).Select(fired => fired.Cue));
        Assert.Empty(rig.Faults);
    }

    [Fact]
    public void A_Cast_Learnt_Late_Shows_Only_What_Lasts()
    {
        DirectorRig rig = Rig();
        int serial = rig.Casts.Add(Leap, age: -0.2f);
        rig.Draw();
        Assert.Equal((0, 0), (rig.End, rig.Looks.Fired.Count));

        // 0.1 s behind the second mark the cue still fires; the first is over 0.15 s late.
        rig = Rig();
        serial = rig.Casts.Add(Leap, age: Ticks(16) + 0.1f);
        rig.Draw();
        Assert.Equal(1, Assert.Single(rig.Looks.Fired).Cue);

        rig = Rig();
        serial = rig.Casts.Add(Leap, age: Ticks(16) + 0.3f);
        rig.Draw();
        Assert.Empty(rig.Looks.Fired);
        Assert.NotNull(rig.CoreOf(serial));
    }

    [Theory]
    [InlineData(30)]
    [InlineData(64)]
    [InlineData(144)]
    public void An_End_Fires_What_It_Includes(int framesPerSecond)
    {
        float step = 1f / framesPerSecond;
        foreach ((int end, int fired) in new[] { (50, 1), (49, 0) })
        {
            DirectorRig rig = Rig();
            int serial = rig.Casts.Add(Leap, age: Ticks(48));
            rig.Draw();
            rig.Casts.End(serial, Ticks(end));

            // Mark and end lie between two frames at 30 a second.
            for (int i = 0; i < 20; i++)
            {
                rig.Step(step);
            }

            Assert.Equal(fired, FiredCount(rig, 3));
            Assert.Equal(0, FiredCount(rig, 4));
        }

        // Refused at age 0: only what begins there.
        DirectorRig refused = Rig();
        int cast = refused.Casts.Add(Leap, marks: [0f, 0.5f]);
        refused.Casts.End(cast, 0f);
        refused.Draw();
        refused.Step(step);
        refused.Run(1f, step);
        Assert.Equal(0, Assert.Single(refused.Looks.Fired).Cue);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(64)]
    [InlineData(144)]
    public void What_Ends_Or_Vanishes_Fades(int framesPerSecond)
    {
        float step = 1f / framesPerSecond;
        foreach (bool ends in new[] { true, false })
        {
            DirectorRig rig = Rig();
            int serial = rig.Casts.Add(Leap, age: 0.5f);
            rig.Draw();
            Assert.Equal(255, DirectorRig.Red(rig.CoreOf(serial)!.Value));
            int fired = rig.Looks.Fired.Count;

            if (ends)
            {
                rig.Casts.End(serial, 0.5f);
            }

            rig.Casts.Remove(serial);

            byte last = 255;
            float gone = 0f;
            while (gone < 0.19f)
            {
                rig.Step(step);
                gone += step;
                if (gone >= 0.2f)
                {
                    break;
                }

                FxInstance quad = rig.CoreOf(serial)!.Value;
                Assert.Equal(0.5f, quad.Position.Y);
                Assert.InRange(DirectorRig.Red(quad), 0, last - 1);
                Assert.InRange(DirectorRig.Red(quad), (255f * (1f - (gone / 0.2f))) - 2f, (255f * (1f - (gone / 0.2f))) + 2f);
                last = DirectorRig.Red(quad);
            }

            rig.Run(0.1f, step);
            Assert.Equal(0, rig.End);
            rig.Run(1f, step);
            Assert.Equal((0, fired), (rig.End, rig.Looks.Fired.Count));
        }
    }

    [Fact]
    public void An_Ended_Cast_Is_Not_Opened_Again()
    {
        DirectorRig rig = Rig();
        int serial = rig.Casts.Add(Leap, age: 0.1f);
        rig.Step();
        rig.Run(0.15f);
        rig.Casts.End(serial, rig.Casts.Of(serial).AgeSeconds);
        rig.Run(0.4f);

        // Faded, and still listed.
        Assert.Equal(1, rig.Casts.Count);
        Assert.Equal(0, rig.End);
        Assert.All(rig.Looks.Fired.GroupBy(fired => fired.Cue), cue => Assert.Single(cue));

        rig = Rig();
        serial = rig.Casts.Add(Leap);
        rig.Looks.FailingCast = serial;
        rig.Run(1.5f);
        Assert.Equal("cast-effects", Assert.Single(rig.Faults).Source);
        Assert.Equal(0, rig.End);
        Assert.Empty(rig.Looks.Fired);
    }

    // The landing has a place of its own, so a caster whose body was never known does not blow at the take-off.
    [Fact]
    public void A_Landing_Without_A_Body_Is_At_The_Target()
    {
        Vector3 feet = new(1f, 2f, 3f), target = new(6f, 2f, 3f);
        foreach (Vector3? aimed in new Vector3?[] { target, null })
        {
            DirectorRig rig = new();                // no body for anyone
            int serial = rig.Casts.Add(Leap, origin: feet, target: aimed);
            rig.Draw();
            for (int tick = 1; tick <= 55; tick++)
            {
                rig.Step();
            }

            Assert.Equal((aimed ?? feet) + new Vector3(0f, 0.85f, 0f), rig.Looks.Frames[serial].LandingEye);
        }
    }

    [Fact]
    public void The_Places_Of_Release_And_Landing_Are_Kept()
    {
        Vector3 eye = new(0f, 0.35f, 0f);
        DirectorRig rig = Rig();
        int serial = rig.Casts.Add(Leap, local: true);
        rig.Draw();
        Vector3 released = default, landed = default;
        for (int tick = 1; tick <= 70; tick++)
        {
            Vector3 body = new(tick * 0.1f, 0.9f, 0f);
            rig.World.Bodies[1] = body;
            rig.Step();
            LookFrame frame = rig.Looks.Frames[serial];
            released = tick == 10 ? body + eye : released;
            landed = tick == 50 ? body + eye : landed;
            Assert.Equal(body + eye, frame.Eye);
            Assert.Equal(tick < 10 ? body + eye : released, frame.ReleaseEye);
            Assert.Equal(tick < 50 ? body + eye : landed, frame.LandingEye);
        }

        // First seen after both: the feet at the start, and the target.
        Vector3 feet = new(1f, 2f, 3f), target = new(7f, 2f, 3f);
        foreach (Vector3? aimed in new Vector3?[] { target, null })
        {
            rig = Rig();
            serial = rig.Casts.Add(Leap, age: 1f, origin: feet, target: aimed);
            rig.Draw();
            rig.Step();
            Assert.Equal(feet + new Vector3(0f, 0.85f, 0f), rig.Looks.Frames[serial].ReleaseEye);
            Assert.Equal((aimed ?? feet) + new Vector3(0f, 0.85f, 0f), rig.Looks.Frames[serial].LandingEye);
        }

        // A skill that does not arrive anywhere keeps the eye.
        rig = Rig();
        serial = rig.Casts.Add(Nova);
        rig.Draw();
        rig.Run(0.5f);
        rig.World.Bodies[1] = new Vector3(5f, 0.9f, 0f);
        rig.Step();
        Assert.Equal(rig.Looks.Frames[serial].Eye, rig.Looks.Frames[serial].LandingEye);
        Assert.Equal(new Vector3(0f, 1.25f, 0f), rig.Looks.Frames[serial].ReleaseEye);
    }

    [Fact]
    public void The_Body_Goes_On_After_An_End()
    {
        DirectorRig rig = Rig();
        int serial = rig.Casts.Add(Dash);
        rig.Draw();
        for (int tick = 1; tick <= 32; tick++)
        {
            if (tick == 13)
            {
                rig.Casts.End(serial, Ticks(12), Ticks(21));
            }

            rig.World.Bodies[1] = new Vector3(tick * 0.1f, 0.9f, 0f);
            rig.Step();
            if (tick > Ticks(21) * 64 + 12)
            {
                continue;
            }

            LookFrame frame = rig.Looks.Frames[serial];
            Assert.Equal(Ticks(Math.Min(tick, 12)), frame.Age);
            Assert.Equal(Ticks(Math.Min(tick, 21)), frame.BodyAge);
            Assert.Equal(Math.Min(tick, 21) * 0.1f, frame.Body.X, 4);
            Assert.Equal(Math.Clamp(1f - (Ticks(tick - 12) / 0.2f), 0f, 1f), frame.Fade, 4);
            Assert.Equal(Math.Clamp(1f - (Ticks(tick - 21) / 0.2f), 0f, 1f), frame.BodyFade, 4);
        }

        // Asked for as long as the body is shown, and no longer.
        Assert.Equal(Ticks(21), rig.Looks.Frames[serial].BodyAge);
        rig.Looks.Frames.Clear();
        rig.Run(0.2f);
        rig.Looks.Frames.Clear();
        rig.Step();
        Assert.Empty(rig.Looks.Frames);
    }

    [Fact]
    public void A_Finished_Cast_Is_Drawn_While_It_Is_Listed()
    {
        DirectorRig rig = Rig();
        int serial = rig.Casts.Add(Leap);
        rig.Draw();
        rig.Run(Ticks(75) + 0.45f);
        Assert.Equal(1, rig.Casts.Count);
        Assert.Equal(255, DirectorRig.Red(rig.CoreOf(serial)!.Value));

        rig.Run(0.1f);
        Assert.Equal(0, rig.Casts.Count);
        Assert.Equal(0, rig.End);
    }

    [Fact]
    public void A_Newer_Cast_Ends_Nothing()
    {
        DirectorRig rig = Rig();
        int star = rig.Casts.Add(Star);
        rig.Draw();
        rig.Run(0.3f);
        int nova = rig.Casts.Add(Nova);
        rig.Run(0.3f);
        int shot = rig.Casts.Add("skill.multishot");
        rig.Run(Ticks(57) - 0.6f);

        Assert.NotNull(rig.CoreOf(star));
        Assert.NotNull(rig.CoreOf(nova));
        Assert.NotNull(rig.CoreOf(shot));
        Assert.Contains(rig.Looks.Fired, fired => fired.Serial == star && fired.Cue == 1);
    }

    [Fact]
    public void The_Least_Important_Cast_Gives_Way()
    {
        DirectorRig rig = new();
        int Add(int actor, float distance, bool local = false, float age = 0.1f)
        {
            rig.World.Bodies[actor] = new Vector3(distance, 0.9f, 0f);
            return rig.Casts.Add(Leap, actor, age, local);
        }

        int own = Add(1, 25f, local: true);
        List<int> others = [.. Enumerable.Range(2, 62).Select(actor => Add(actor, actor * 0.3f))];
        int past = Add(64, 1f, age: Ticks(60));
        rig.Draw();
        Assert.Equal(SkillFxDirector.MaxCasts, Cores(rig));

        int first = Add(65, 20f);
        rig.Draw();
        Assert.Null(rig.CoreOf(past));
        Assert.NotNull(rig.CoreOf(first));
        Assert.All(others, serial => Assert.NotNull(rig.CoreOf(serial)));

        // Then the farthest that is not the player's own, and never that one.
        int second = Add(66, 0.5f);
        rig.Draw();
        Assert.NotNull(rig.CoreOf(second));
        Assert.Null(rig.CoreOf(first));
        Assert.NotNull(rig.CoreOf(own));

        // One farther than all gets no slot.
        int last = Add(67, 28f);
        rig.Draw();
        Assert.Null(rig.CoreOf(last));

        List<int> near = [.. Enumerable.Range(68, 61).Select(actor => Add(actor, (actor - 67) * 0.01f))];
        Assert.Equal(128, rig.Casts.Count);
        rig.Draw();
        Assert.Equal(SkillFxDirector.MaxCasts, Cores(rig));
        Assert.NotNull(rig.CoreOf(own));
        Assert.NotNull(rig.CoreOf(second));
        Assert.All(near, serial => Assert.NotNull(rig.CoreOf(serial)));
    }

    [Fact]
    public void Detail_Is_Given_Out_Nearest_First()
    {
        DirectorRig rig = new();
        int Add(int actor, float distance, bool local = false)
        {
            rig.World.Bodies[actor] = new Vector3(distance, 0.9f, 0f);
            return rig.Casts.Add(Leap, actor, 0.1f, local);
        }

        // Listed farthest first.
        List<int> others = [.. Enumerable.Range(0, 20).Select(i => Add(i + 2, 20f - i))];
        int own = Add(1, 29f, local: true);
        rig.Draw();

        Assert.Equal(LookDetail.Full, rig.Looks.Frames[own].Detail);
        for (int i = 0; i < 20; i++)
        {
            int nearness = 19 - i;
            LookDetail expected = nearness < 8 ? LookDetail.Full : nearness < 16 ? LookDetail.Half : LookDetail.Core;
            Assert.Equal(expected, rig.Looks.Frames[others[i]].Detail);
        }

        // Fixed when first seen; a newcomer takes no level that has no place left.
        rig.World.Bodies[2] = Vector3.Zero;
        int late = Add(40, 0.1f);
        rig.Draw();
        Assert.Equal(LookDetail.Core, rig.Looks.Frames[others[0]].Detail);
        Assert.Equal(LookDetail.Core, rig.Looks.Frames[late].Detail);
    }

    [Fact]
    public void Far_Casts_Are_Only_Heard()
    {
        foreach ((float distance, bool drawn) in new[] { (29f, true), (31f, false) })
        {
            DirectorRig rig = Rig();
            rig.Looks.Light = frame => new LookLight(frame.Body, 4f, Vector3.One);
            rig.ViewCentre = new Vector3(distance, 0.9f, 0f);
            int serial = rig.Casts.Add(Leap, age: Ticks(10));
            rig.Draw();

            Assert.Single(rig.Stage.Sounds);
            Assert.Equal(drawn, rig.CoreOf(serial) is not null);
            Assert.Equal(drawn ? 1 : 0, rig.Stage.Lights.Count);
            Assert.Equal(drawn ? 1 : 0, rig.Stage.Particles.Count);
            Assert.Equal(drawn ? 1 : 0, rig.Stage.Kicks.Count);
        }

        // A star whose target is near is drawn, however far the caster.
        DirectorRig star = new();
        star.World.Bodies[1] = new Vector3(40f, 0.9f, 0f);
        int cast = star.Casts.Add(Star, target: new Vector3(1f, 0f, 0f));
        star.Draw();
        Assert.NotNull(star.CoreOf(cast));
    }

    [Fact]
    public void A_Lost_Body_Stays_Where_It_Was()
    {
        DirectorRig rig = new();
        Vector3 feet = new(1f, 0f, 2f);
        int serial = rig.Casts.Add(Leap, origin: feet);
        rig.Draw();
        Assert.False(rig.Looks.Frames[serial].HasBody);

        rig.World.Bodies[1] = new Vector3(3f, 0.9f, 2f);
        rig.Step();
        rig.World.Bodies.Clear();
        rig.Step();
        Assert.True(rig.Looks.Frames[serial].HasBody);
        Assert.Equal(new Vector3(3f, 0.9f, 2f), rig.Looks.Frames[serial].Body);

        // The ground is probed at most 24 times in a frame, and the rest a frame later.
        DirectorRig crowd = new();
        crowd.Looks.AsksHeights = true;
        for (int actor = 1; actor <= 30; actor++)
        {
            crowd.World.Bodies[actor] = new Vector3(actor * 0.5f, 0.9f, 0f);
            crowd.Casts.Add(Leap, actor);
        }

        crowd.Draw();
        Assert.Equal(24, crowd.World.GroundProbes);
        crowd.Draw();
        Assert.Equal(48, crowd.World.GroundProbes);
    }

    [Fact]
    public void At_Most_Four_Lights()
    {
        DirectorRig rig = new();
        for (int actor = 1; actor <= 7; actor++)
        {
            rig.World.Bodies[actor] = new Vector3(actor, 0.9f, 0f);
            rig.Casts.Add(Leap, actor, 0.1f, local: actor == 7);
        }

        rig.World.Bodies[8] = new Vector3(0.5f, 0.9f, 0f);
        rig.Casts.Add(Leap, 8, 0.1f);

        // The own one is the weakest; the cast of actor 8 has a light of colour zero.
        rig.Looks.Light = frame => new LookLight(
            frame.Body, 4f, frame.Cast.CasterActorId == 8 ? Vector3.Zero : frame.Cast.IsLocal ? new Vector3(0.1f) : Vector3.One);
        rig.Draw();

        Assert.Equal([7f, 1f, 2f, 3f], rig.Stage.Lights.Select(light => light.Place.X));

        // A light fades with its cast.
        rig.Stage.Lights.Clear();
        rig.Casts.End(7, 0.1f);
        rig.Casts.Advance(0.1f);
        rig.Draw(0.1f);
        Assert.Equal(0.05f, rig.Stage.Lights[0].Colour.X, 3);
    }

    [Fact]
    public void Clear_Forgets_Everything()
    {
        DirectorRig rig = Rig();
        int serial = rig.Casts.Add(Leap);
        rig.Draw();
        rig.Run(0.5f);
        rig.Director.Clear();
        Assert.Equal(0, rig.Director.WriteHeld(rig.Quads, 0, AimPreview.None));

        // The cast is still listed: it is taken up anew, at its right moment.
        int fired = rig.Looks.Fired.Count;
        rig.Step();
        Assert.NotNull(rig.CoreOf(serial));
        Assert.Equal(fired, rig.Looks.Fired.Count);
        rig.Run(0.8f);
        Assert.Single(rig.Looks.Fired, entry => entry.Cue == 3);
    }

    [Fact]
    public void Equal_Input_Gives_Equal_Bytes()
    {
        static DirectorRig Play()
        {
            DirectorRig rig = new();
            for (int actor = 1; actor <= 5; actor++)
            {
                rig.World.Bodies[actor] = new Vector3(actor, 0.9f, -actor);
                rig.Casts.Add(actor % 2 == 0 ? Leap : Star, actor, local: actor == 3, target: Vector3.One);
            }

            rig.Looks.Light = frame => new LookLight(frame.Body, 4f, Vector3.One * frame.Random(0).NextFloat());
            rig.Run(0.5f, 1f / 30f);
            return rig;
        }

        DirectorRig one = Play(), two = Play();
        Assert.Equal(one.End, two.End);
        Assert.Equal(one.Quads, two.Quads);
        Assert.Equal(one.Stage.Sounds, two.Stage.Sounds);
        Assert.Equal(one.Stage.Lights, two.Stage.Lights);
    }

    [Fact]
    public void A_Look_Gets_Its_Frame()
    {
        DirectorRig rig = Rig();
        rig.World.Bows.Add(1);
        int serial = rig.Casts.Add(Leap, age: 0.25f, local: true, direction: Vector3.UnitZ);
        rig.Draw();
        LookFrame frame = rig.Looks.Frames[serial];

        Assert.Equal((LookDetail.Full, LookRoom.Enough, true), (frame.Detail, frame.Room, frame.HoldsBow));
        Assert.Equal("skill.leap-slam", frame.Skill.Key);
        Assert.Equal((0.25f, 16f, 1f, 1f), (frame.Age, frame.Ticks, frame.Fade, frame.BodyFade));
        Assert.Equal(Ticks(50), frame.Mark(3));
        Assert.Equal(float.PositiveInfinity, frame.Mark(5));
        Assert.Equal(float.PositiveInfinity, frame.Mark(-1));
        Assert.InRange(frame.Pitch, 0.96f, 1.04f);
        Assert.Equal(frame.Random(2).NextUInt(), frame.Random(2).NextUInt());
        Assert.NotEqual(frame.Random(2).NextUInt(), frame.Random(3).NextUInt());
        Assert.Equal((DirectorRig.Basis, 0f, 1f, false), (frame.Basis, frame.Night, frame.Flashes, frame.Still));

        Assert.Equal(48, Enumerable.Range(0, 48).Count(frame.Takes));
        Assert.Equal(24, Enumerable.Range(0, 48).Count((Coarser(in frame, LookDetail.Half)).Takes));
        Assert.Equal(10, Enumerable.Range(0, 48).Count((Coarser(in frame, LookDetail.Core)).Takes));
        Assert.Equal(1, frame.Memory.PlaceCount);
    }

    private static LookFrame Coarser(in LookFrame frame, LookDetail detail) =>
        new() { Cast = frame.Cast, Skill = frame.Skill, Memory = frame.Memory, Detail = detail };

    public static IEnumerable<object[]> Broken() =>
        new[] { "age", "huge age", "origin", "huge origin", "marks", "marks out of order", "no marks" }
            .Select(what => new object[] { what });

    [Theory]
    [MemberData(nameof(Broken))]
    public void Nonsense_Draws_Nothing(string what)
    {
        DirectorRig rig = Rig();
        rig.Looks.Light = frame => new LookLight(frame.Body, 4f, Vector3.One);
        int serial = rig.Casts.Add(Leap, age: 0.25f);
        ref RunningCast cast = ref rig.Casts.Of(serial);
        cast = what switch
        {
            "age" => cast with { AgeSeconds = float.NaN },
            "huge age" => cast with { AgeSeconds = 1e30f },
            "origin" => cast with { Origin = new Vector3(float.NaN, 0f, 0f) },
            "huge origin" => cast with { Origin = new Vector3(0f, 1e30f, 0f) },
            "marks" => cast with { Marks = new[] { 0.1f, float.NaN } },
            "marks out of order" => cast with { Marks = new[] { 0.5f, 0.1f } },
            _ => cast with { Marks = ReadOnlyMemory<float>.Empty }
        };

        rig.Draw();
        rig.Draw(float.NaN);
        rig.Draw(1e30f);

        Assert.Equal(0, rig.End);
        Assert.Empty(rig.Stage.Lights);
    }

    [Fact]
    public void Nonsense_Around_A_Cast_Harms_Nothing()
    {
        DirectorRig rig = Rig();
        rig.World.Bodies[1] = new Vector3(float.NaN, 0f, 0f);
        rig.Looks.Light = frame => new LookLight(frame.Body, float.NaN, Vector3.One);
        rig.ViewCentre = new Vector3(float.NaN, 0f, 0f);
        int serial = rig.Casts.Add(Leap, age: 0.25f, direction: new Vector3(float.NaN, 0f, 0f),
            target: new Vector3(1e30f, 0f, 0f));
        rig.Draw();
        rig.Draw(float.PositiveInfinity);
        rig.Director.OnDamage(2, new Vector3(float.NaN, 0f, 0f));

        LookFrame frame = rig.Looks.Frames[serial];
        Assert.Equal((false, Vector3.Zero, (Vector3?)null), (frame.HasBody, frame.Cast.Direction, frame.Cast.Target));
        Assert.Empty(rig.Stage.Lights);
        Assert.All(rig.Quads.Take(rig.End), quad => Assert.True(float.IsFinite(quad.Position.Y)));
        Assert.Empty(rig.Faults);
    }

    [Fact]
    public void Too_Few_Marks_Fire_What_They_Have_And_Draw_Nothing()
    {
        DirectorRig rig = Rig();
        rig.Looks.Marks = 3;
        rig.Casts.Add(Leap, marks: [0.1f, 0.2f]);
        rig.Casts.Add(Leap, marks: [0.1f, 0.2f]);
        rig.Draw();
        rig.Run(0.4f);

        Assert.Equal(0, rig.End);
        Assert.Equal(4, rig.Looks.Fired.Count);
        Assert.Single(rig.Faults);
    }

    [Fact]
    public void An_Unknown_Key_Is_Reported_Once()
    {
        DirectorRig rig = Rig();
        rig.Casts.Add("skill.nothing", marks: [0.1f, 0.2f]);
        rig.Draw();
        rig.Run(0.1f);
        rig.Casts.Add("skill.nothing", marks: [0.1f, 0.2f]);
        rig.Run(0.3f);

        Assert.Equal(0, rig.End);
        Assert.Empty(rig.Looks.Fired);
        Assert.Equal("cast-effects", Assert.Single(rig.Faults).Source);
    }

    [Fact]
    public void A_Look_That_Fails_Takes_Only_Itself_Away()
    {
        DirectorRig rig = Rig();
        int good = rig.Casts.Add(Leap);
        int bad = rig.Casts.Add(Leap);
        rig.Looks.FailingCast = bad;
        rig.Draw();

        // The quad it had added is taken back.
        Assert.Equal(2, rig.End);
        Assert.NotNull(rig.CoreOf(good));
        Assert.Null(rig.CoreOf(bad));

        // A cue that fails as well.
        int cue = rig.Casts.Add(Leap);
        rig.Looks.SecondsOf = (index, frame) =>
            frame.Cast.Serial == cue ? throw new InvalidOperationException("this cue fails") : frame.Mark(index);
        rig.Run(0.3f);
        Assert.Equal(2, rig.Faults.Count);
        Assert.Null(rig.CoreOf(cue));
        Assert.NotNull(rig.CoreOf(good));
        Assert.Contains(rig.Looks.Fired, fired => fired.Serial == good);
    }

    [Fact]
    public void A_Crowd_Of_Casts_Allocates_Nothing_Per_Frame()
    {
        DirectorRig rig = new();
        rig.Looks.Keep = false;
        rig.Looks.AsksHeights = true;
        rig.Stage.Keep = false;
        for (int actor = 1; actor <= 70; actor++)
        {
            rig.World.Bodies[actor] = new Vector3(actor * 0.4f, 0.9f, 0f);
            rig.Casts.Add(Leap, actor, 0.25f, local: actor == 1);
        }

        rig.Casts.Strengthen(1, 1f, 8f, local: true);
        rig.Casts.Strengthen(2, 1f, 8f);

        AllocationAssert.AtMost(0, () =>
        {
            rig.Draw(1f / 64f);
            rig.Director.OnDamage(3, Vector3.One);
        });
        Assert.Empty(rig.Faults);
    }
}

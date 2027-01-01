using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using Dream.Simulation.Content;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects.Support;

// One cast of one skill, shown to a look without a director: the frame it would get at any tick. Ticks are to be
// asked for in rising order where the look remembers something, as the places of a body.
internal sealed class LookBench
{
    private const float FeetBelowBody = 0.5f;
    private const float EyeAboveBody = 0.35f;
    private const float FadeSeconds = 0.2f;

    private readonly ILooks _looks = new LookTable();
    private readonly ProbeBudget _probes = new();
    private CastMemory? _memory;

    public LookBench(string key)
    {
        Key = key;
        Assert.True(ContentCatalog.Shipped.TryGetSkill(key, out SkillDefinition skill));
        Skill = skill;
        Look = SkillLooks.Of(key);
        Marks = skill.Timing.MarkSeconds.ToArray();
    }

    public string Key { get; }
    public SkillLook Look { get; }
    public SkillDefinition Skill { get; set; }
    public float[] Marks { get; set; }
    public FakeWorld World { get; } = new();
    public LookDetail Detail { get; set; }
    public LookRoom Room { get; set; }
    public float Night { get; set; }
    public float Flashes { get; set; } = 1f;
    public bool Local { get; set; } = true;
    public bool HasBody { get; set; } = true;
    public Vector3 Direction { get; set; } = Vector3.UnitX;
    public Vector3? Target { get; set; }

    // Where the feet are at a tick; without one they stay at the origin.
    public Func<float, Vector3>? Path { get; set; }

    public int LastTick => (int)MathF.Round(Marks[^1] * 64f);

    public LookFrame At(float ticks)
    {
        _memory ??= new CastMemory(World, _probes);
        _probes.Left = ProbeBudget.PerFrame;
        float seconds = ticks / 64f;
        Vector3 body = BodyAt(ticks);
        if (seconds >= 0f)
        {
            _memory.Record(body, seconds);
        }

        Vector3 eye = body + new Vector3(0f, EyeAboveBody, 0f);
        return new LookFrame
        {
            Cast = new CastView(
                1, 1, Local, Key, seconds, Marks, Direction, Target, Path?.Invoke(0f) ?? default,
                float.PositiveInfinity, float.PositiveInfinity),
            Skill = Skill,
            Detail = Detail,
            Room = Room,
            Age = seconds,
            BodyAge = seconds,
            Fade = 1f,
            BodyFade = 1f,
            Body = body,
            HasBody = HasBody,
            Eye = eye,
            ReleaseEye = EyeAtMark(ticks, 0, eye),
            LandingEye = EyeAtMark(ticks, ArriveIndex(), eye),
            Night = Night,
            Flashes = Flashes,
            Basis = DirectorRig.Basis,
            Memory = _memory
        };
    }

    // What the look writes at a tick: its core, and then all of it.
    public (FxInstance[] Core, FxInstance[] All) Write(float ticks)
    {
        LookFrame frame = At(ticks);
        FxInstance[] quads = new FxInstance[SkillFxDirector.HeldBudget];
        HeldQuads held = new();
        held.Begin(quads, 0);
        _looks.WriteCore(Look, in frame, held);
        int core = held.Count;
        _looks.WriteExtras(Look, in frame, held);
        return (quads[..core], quads[..held.Count]);
    }

    public bool TryLight(float ticks, out LookLight light)
    {
        LookFrame frame = At(ticks);
        return _looks.TryLight(Look, in frame, out light);
    }

    // Fires every cue of the cast, in the order of their ticks, and returns what the stage got with its tick.
    public FakeStage Play()
    {
        FakeStage stage = new();
        bool[] fired = new bool[_looks.CueCount(Look)];
        Assert.InRange(fired.Length, 0, 64);
        for (int tick = 0; tick <= LastTick; tick++)
        {
            LookFrame frame = At(tick);
            for (int cue = 0; cue < fired.Length; cue++)
            {
                float seconds = _looks.CueSeconds(Look, cue, in frame);
                if (!fired[cue] && seconds >= 0f && seconds <= frame.Age)
                {
                    fired[cue] = true;
                    _looks.Cue(Look, cue, in frame, stage);
                }
            }
        }

        return stage;
    }

    private Vector3 BodyAt(float ticks) => (Path?.Invoke(ticks) ?? default) + new Vector3(0f, FeetBelowBody, 0f);

    private Vector3 EyeAtMark(float ticks, int mark, Vector3 now)
    {
        if ((uint)mark >= (uint)Marks.Length || ticks / 64f < Marks[mark])
        {
            return now;
        }

        return BodyAt(Marks[mark] * 64f) + new Vector3(0f, EyeAboveBody, 0f);
    }

    private int ArriveIndex()
    {
        ReadOnlySpan<Dream.Simulation.SkillContracts.SkillMark> marks = Skill.Timing.Marks.Span;
        for (int i = 0; i < marks.Length; i++)
        {
            if (marks[i].Kind == Dream.Simulation.SkillContracts.SkillMarkKind.Arrive)
            {
                return i;
            }
        }

        return -1;
    }
}

// The rules every look keeps, whatever it shows: it does not cover the fight, it stays within the limits of its
// level and of the room it is given, and no channel is full.
internal static class LookRules
{
    // A ring or an edge at the least room.
    public const int LeastQuads = 8;
    public const float LeastArea = 2f;

    private const float WideMetres = 0.7f;
    private const float ThinMetres = 0.3f;
    private const float CoverUpright = 0.5f;
    private const float CoverFlat = 0.35f;
    private const float FlameCellCover = 0.8f;

    // The trail and bolt cells paint a thin band across a wide quad: the share of it that shows.
    private const float StripeShare = 14f / 64f;

    // The point of a flat quad at these halves along its own axes (fxVertex.glsl).
    public static Vector3 Point(in FxInstance quad, float x, float y)
    {
        (float sin, float cos) = MathF.SinCos(quad.Rotation);
        float localX = x * quad.HalfSize, localY = y * quad.HalfSize;
        return quad.Position + new Vector3((localX * cos) - (localY * sin), 0f, (localX * sin) + (localY * cos));
    }

    // The middle of the bright line of a flat slash cell.
    public static Vector3 Bow(in FxInstance quad) => Point(in quad, 0f, -3.5f / 32f);

    public static float Across(Vector3 from, Vector3 to) => new Vector2(to.X - from.X, to.Z - from.Z).Length;

    public static float Area(IEnumerable<FxInstance> quads) =>
        quads.Sum(quad => 4f * quad.HalfSize * quad.HalfSize * MathF.Max(1f, quad.Stretch));

    // Runs the look over every tick of its cast and past it, at all levels, rooms and nights. star says which upright
    // quads are the star, the one exception; least the limits of the core where there is hardly any room.
    public static void Check(
        Func<LookBench> bench,
        Func<int, FxInstance, bool>? star = null,
        Func<int, (int Quads, float Area)>? least = null)
    {
        foreach (LookDetail detail in Enum.GetValues<LookDetail>())
        {
            foreach (LookRoom room in Enum.GetValues<LookRoom>())
            {
                foreach (float night in new[] { 0f, 0.5f, 1f })
                {
                    LookBench run = bench();
                    (run.Detail, run.Room, run.Night) = (detail, room, night);
                    int gone = run.LastTick + 32;
                    for (int tick = 0; tick <= gone; tick++)
                    {
                        (FxInstance[] core, FxInstance[] all) = run.Write(tick);
                        string at = $"{run.Key} at tick {tick}, {detail}, {room}, night {night}";
                        foreach (FxInstance quad in all)
                        {
                            Held(in quad, night, star?.Invoke(tick, quad) ?? false, at);
                        }

                        if (room == LookRoom.Enough)
                        {
                            int most = detail == LookDetail.Full ? 24 : detail == LookDetail.Half ? 14 : 8;
                            Assert.True(all.Length <= most, $"{at}: {all.Length} quads, at most {most}");
                        }
                        else if (room == LookRoom.Least)
                        {
                            (int quads, float area) = least?.Invoke(tick) ?? (LeastQuads, LeastArea);
                            Assert.True(core.Length <= quads, $"{at}: {core.Length} quads at the least room");
                            Assert.True(Area(core) <= area + 0.001f, $"{at}: {Area(core)} m² at the least room");
                        }

                        if (tick == gone)
                        {
                            Assert.True(all.Length == 0, $"{at}: still drawn");
                        }
                    }
                }
            }
        }

        Particles(bench);
    }

    private static void Held(in FxInstance quad, float night, bool star, string at)
    {
        for (int shift = 0; shift < 32; shift += 8)
        {
            Assert.True(((quad.Color >> shift) & 255u) < 255u, $"{at}: a full channel");
        }

        float cover = (quad.Color >> 24) / 255f;
        if (quad.Stretch < 0f)
        {
            Assert.True(cover <= CoverFlat, $"{at}: a flat quad covers {cover}");
            Assert.True(night < 1f || cover == 0f, $"{at}: a flat quad covers at night");
            return;
        }

        if (star)
        {
            return;
        }

        int cell = (int)quad.Frame;
        bool stripe = cell is (int)FxFrame.Trail or (int)FxFrame.Bolt0 or (int)FxFrame.Bolt0 + 1;
        float longest = 2f * quad.HalfSize * MathF.Max(1f, quad.Stretch);
        float thickness = 2f * quad.HalfSize * (stripe ? StripeShare : 1f);
        Assert.True(longest <= WideMetres || thickness <= ThinMetres, $"{at}: an upright quad of {longest} m");

        // Lumps of earth may hide what is behind them: they are small.
        if (cell >= (int)FxFrame.Ash0 && cell < (int)FxFrame.Ash0 + 4)
        {
            Assert.True(2f * quad.HalfSize <= WideMetres, $"{at}: a lump of {2f * quad.HalfSize} m");
            return;
        }

        bool flame = cell >= (int)FxFrame.Flame0 && cell < (int)FxFrame.Flame0 + 4;
        Assert.True(cover * (flame ? FlameCellCover : 1f) <= CoverUpright, $"{at}: an upright quad covers {cover}");
    }

    private static void Particles(Func<LookBench> bench)
    {
        foreach (LookDetail detail in Enum.GetValues<LookDetail>())
        {
            foreach (float night in new[] { 0f, 1f })
            {
                LookBench run = bench();
                (run.Detail, run.Night) = (detail, night);
                List<FxParticle> particles = run.Play().Particles;
                int most = detail == LookDetail.Full ? 48 : detail == LookDetail.Half ? 24 : 10;
                Assert.True(particles.Count <= most, $"{run.Key} {detail}: {particles.Count} particles, at most {most}");
                foreach (FxParticle particle in particles)
                {
                    Assert.True(MathF.Max(particle.Color.X, MathF.Max(particle.Color.Y, particle.Color.Z)) < 1f);
                    if (particle.Kind == FxParticleKind.Ash)
                    {
                        Assert.InRange(particle.Life, 0.01f, 0.8f);
                        Assert.InRange(MathF.Max(particle.StartHalfSize, particle.EndHalfSize), 0.01f, 0.345f);
                    }
                }
            }
        }
    }
}

using Dream.Simulation.Content;
using Dream.Simulation.Players;
using Dream.Simulation.SkillContracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.NewSkills.Support.Seen;

// What the second client showed of one cast. Pictures are compared with one taken just before, outside the figures.
internal sealed record CastSeen(string Skill, string Toward)
{
    public bool Accepted { get; set; }
    public string Reason { get; set; } = "";

    // An effect at the place where the skill acts, and one on the mirrored side of the caster.
    public bool EffectAtPlace { get; set; }
    public int PixelsAtPlace { get; set; }
    public int NoiseAtPlace { get; set; }
    public int PixelsMirrored { get; set; }

    // Any effect anywhere.
    public bool Effect { get; set; }
    public int Pixels { get; set; }
    public int Noise { get; set; }

    // How well the shown figure looked along the aim at best (cosine).
    public float Facing { get; set; } = -1f;

    public float FromStanding { get; set; }
    public HashSet<string> Clips { get; } = [];

    public override string ToString() => $"{Skill} {Toward}";
}

// A second player casts each of the eight in front of a scene, in one of four directions. Run once per direction for the
// classes that look at the same casts. One scene per direction, so that no single test runs into the runner's hang limit.
internal static class SeenRun
{
    // The name of the shared runs, which serve several ids. A test that reads them puts its own id in front.
    public const string Id = "second-client";

    public const int Width = 640;
    public const int Height = 400;

    // How far around a body's centre the figure itself reaches in the picture.
    private const float Figure = 0.8f;

    public static readonly string[] Skills =
    [
        "skill.whirlwind", "skill.leap-slam", "skill.ground-slam", "skill.dash-strike",
        "skill.multishot", "skill.falling-star", "skill.frost-nova", "skill.war-cry"
    ];

    // The scene's player, and the caster a little deeper in the picture. 1.5 is a body standing on the flat ground.
    public static readonly Vector3 Onlooker = new(48.5f, 1.5f, 45.5f);
    public static readonly Vector3 Caster = new(45.5f, 1.5f, 42.5f);

    private static readonly Dictionary<string, Vector3> Directions = new()
    {
        ["+x"] = Vector3.UnitX,
        ["-x"] = -Vector3.UnitX,
        ["+z"] = Vector3.UnitZ,
        ["-z"] = -Vector3.UnitZ
    };

    private static readonly Dictionary<string, Lazy<IReadOnlyList<CastSeen>>> Shared =
        Directions.Keys.ToDictionary(toward => toward, toward => new Lazy<IReadOnlyList<CastSeen>>(() => Look(toward)));

    public static IReadOnlyList<CastSeen> Casts(string id, string toward)
    {
        try
        {
            return Shared[toward].Value;
        }
        catch (Exception ex)
        {
            Xunit.Assert.Fail($"{id}: the casts could not be watched: {ex.Message}");
            return [];
        }
    }

    // Fails with every cast the server refused.
    public static void AssertAccepted(string id, IReadOnlyList<CastSeen> casts)
    {
        string[] refused = [.. casts.Where(c => !c.Accepted).Select(c => $"{c.Skill} ({c.Reason})")];
        Xunit.Assert.True(refused.Length == 0, $"{id}: the second client had nothing to show, the server refused {string.Join(", ", refused)}");
    }

    private static IReadOnlyList<CastSeen> Look(string toward)
    {
        Vector3 way = Directions[toward];
        List<CastSeen> seen = [.. Skills.Select(skill => new CastSeen(skill, toward)
        {
            Accepted = SeenServer.Refusal(skill, Id) is null,
            Reason = SeenServer.Refusal(skill, Id) ?? ""
        })];
        // A scene takes seconds to build; there is nothing to watch when the server casts none of them.
        if (!seen.Any(c => c.Accepted))
        {
            return seen;
        }

        Stage.Run(Id, stage =>
        {
            stage.ShowHour(12f);
            stage.Place(Onlooker);
            SeenFigure.Douse(stage);
            List<float[]> standing = [];
            for (int i = 0; i < seen.Count; i++)
            {
                if (seen[i].Accepted)
                {
                    Watch(stage, seen[i], way, $"seen-{i}", standing);
                }
            }
        }, Width, Height);
        return seen;
    }

    private static void Watch(Stage stage, CastSeen cast, Vector3 way, string name, List<float[]> standing)
    {
        Xunit.Assert.True(ContentCatalog.Shipped.TryGetSkill(cast.Skill, out SkillDefinition skill), $"the content has no {cast.Skill}");
        SkillTiming timing = skill.Timing;
        stage.Dev("clear 100");
        Fighter caster = stage.Arena.Join(name, Caster);
        SeenFigure.Douse(caster, Id);
        // Whirlwind lets its caster turn, so there the caster looks along the way. The others have to turn the figure
        // by themselves: the caster's commands look the other way.
        caster.Facing = skill.Kind == SkillKind.MeleeSpin ? way : -way;
        stage.StepUntil("the second player's figure", () => SeenFigure.Instance(stage, caster.ActorId) is not null);
        stage.Step(20);
        if (standing.Count == 0)
        {
            for (int i = 0; i < 40; i++)
            {
                stage.Step(4);
                standing.Add(SeenFigure.Pose(SeenFigure.Instance(stage, caster.ActorId)!));
            }
        }

        Shot[] idle = new Shot[6];
        for (int i = 0; i < idle.Length; i++)
        {
            stage.Step(7);
            idle[i] = stage.WorldPicture();
        }

        // All but the last tell which pixels move by themselves; the last shows how many more do so later.
        HashSet<(int X, int Y)> unsteady = SeenMeasures.Unsteady(idle[..^1]);
        Shot before = idle[0];
        int fxBefore = FxNear(stage, Place(skill, way), PlaceRadius(skill));

        bool point = skill.Kind is SkillKind.LeapStrike or SkillKind.FallingStar;
        Answer answer = caster.Cast(cast.Skill, way, point ? Place(skill, way) : null);
        cast.Accepted = answer.Accepted;
        cast.Reason = answer.Raw is null ? "no answer" : answer.Reason;
        if (answer.Accepted)
        {
            Box onlooker = SeenFigure.Around(stage, Onlooker, Figure);
            Box start = SeenFigure.Around(stage, Caster, Figure);
            Vector2 place = stage.ToPixel(Place(skill, way));
            Vector2 mirrored = stage.ToPixel(Place(skill, -way));
            float radius = (stage.ToPixel(Place(skill, way) + new Vector3(PlaceRadius(skill), 0f, 0f)) - place).Length;
            List<(int X, int Y)> noise = [.. SeenMeasures.Differences(before, idle[^1]).Where(p => !unsteady.Contains(p))];
            int frames = timing.EndTick + 24;
            for (int frame = 0; frame < frames; frame++)
            {
                stage.Step();
                if (SeenFigure.Instance(stage, caster.ActorId) is { } figure)
                {
                    cast.FromStanding = MathF.Max(cast.FromStanding, SeenMeasures.FromNearest(SeenFigure.Pose(figure), standing));
                    cast.Clips.Add(figure.CurrentClipName ?? "");
                }

                Vector3 body = SeenFigure.Shown(stage, caster.ActorId) is { } shown ? shown.Position : Caster;
                if (frame <= Math.Max(timing.LockTicks, 12) && SeenFigure.Shown(stage, caster.ActorId) is { } turned)
                {
                    cast.Facing = MathF.Max(cast.Facing, Vector3.Dot(new Vector3(turned.Facing.X, 0f, turned.Facing.Z).Normalized(), way));
                }

                if (frame % 6 != 5)
                {
                    continue;
                }

                Box here = SeenFigure.Around(stage, body, Figure);
                bool Free(int x, int y) => !onlooker.Holds(x, y) && !start.Holds(x, y) && !here.Holds(x, y);
                bool Near(Vector2 centre, int x, int y) => (new Vector2(x, y) - centre).LengthSquared <= radius * radius;
                List<(int X, int Y)> changed = [.. SeenMeasures.Differences(before, stage.WorldPicture()).Where(p => Free(p.X, p.Y) && !unsteady.Contains(p))];
                cast.Noise = Math.Max(cast.Noise, noise.Count(p => Free(p.X, p.Y)));
                cast.Pixels = Math.Max(cast.Pixels, changed.Count);
                cast.NoiseAtPlace = Math.Max(cast.NoiseAtPlace, noise.Count(p => Free(p.X, p.Y) && Near(place, p.X, p.Y)));
                cast.PixelsAtPlace = Math.Max(cast.PixelsAtPlace, changed.Count(p => Near(place, p.X, p.Y)));
                cast.PixelsMirrored = Math.Max(cast.PixelsMirrored, changed.Count(p => Near(mirrored, p.X, p.Y)));
                cast.EffectAtPlace |= FxNear(stage, Place(skill, way), PlaceRadius(skill)) > fxBefore + 2;
            }

            cast.EffectAtPlace |= SeenMeasures.Stands(cast.PixelsAtPlace, cast.NoiseAtPlace);
            cast.Effect = cast.EffectAtPlace || SeenMeasures.Stands(cast.Pixels, cast.Noise);
        }

        // Gone before the next one: a strengthening ends with its player, and what a cast left behind fades.
        caster.Leave();
        stage.Step(48);
    }

    // Where the skill acts, at the height of the ground plus a little: around the caster, at the aimed place, or on the way
    // along the aim. Own reading of where each of the specification's skills is seen.
    private static Vector3 Place(SkillDefinition skill, Vector3 way)
    {
        float ahead = skill.Kind switch
        {
            SkillKind.LeapStrike or SkillKind.FallingStar => 3.5f,
            SkillKind.GroundWave or SkillKind.DashStrike or SkillKind.BoltFan => 3f,
            _ => 0f
        };
        return Caster + (way * ahead) - new Vector3(0f, 0.3f, 0f);
    }

    private static float PlaceRadius(SkillDefinition skill) =>
        skill.Kind is SkillKind.MeleeSpin or SkillKind.RingBurst or SkillKind.Shout ? 3f : 2f;

    private static int FxNear(Stage stage, Vector3 at, float radius) =>
        stage.Effects.Count(fx => new Vector2(fx.Position.X - at.X, fx.Position.Z - at.Z).Length <= radius);
}

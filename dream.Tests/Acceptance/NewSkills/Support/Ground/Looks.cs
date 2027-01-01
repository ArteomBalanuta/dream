using System.Reflection;
using Dream.Multiplayer.Protocol;
using Dream.Rendering.Lighting;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.SkillContracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Ground;

// What one cast, seen by a second client, did to the picture and the lights.
internal sealed class Cast(string skill)
{
    public string Skill { get; } = skill;

    public string Refusal { get; set; } = "";

    public bool Accepted => Refusal.Length == 0;

    public ArtStats Art { get; set; }

    public int NewLights { get; set; }

    // The sum over the frames' strongest new lights, and over the frames' changed pixels: how much is lit and drawn.
    public float Lit { get; set; }

    public long Drawn { get; set; }

    public float Covered { get; set; }

    public int BrighterPlaces { get; set; }

    public int BrightPixels { get; set; }

    public int Hits { get; set; }

    public int BodyPixels { get; set; }

    public float PeakBody { get; set; }

    public float EndBody { get; set; } = 1f;

    public List<Trace> Trace { get; } = [];

    // More pixels near the caster than idle noise makes (under 200 at the base), or a light that was not there.
    public bool Shows => Art.Count > 250 || NewLights > 0;
}

// What the unit's tests look at. Each kind of look is recorded once, in a scene of its own, when a test first asks for it:
// a test is killed after 75 s without a result, so one recording of everything would not last.
internal sealed class Looks
{
    private const int Width = 640;
    private const int Height = 416;
    private const string Kit = "skill-effects";

    // How far a pixel has to leave its idle range to count as changed, on the world's linear colours. Measured at the base:
    // with a 2 s idle range and the flecks taken out, under 40 pixels of the whole picture do so while nothing is cast.
    private const float ChangedBy = 0.06f;

    // Everything a cast is looked at for lies within this many metres of the caster: the star's place and its radius.
    private const float Reach = 8.5f;

    // Flat ground on all sides for 8 m; its surface is at height 1.
    private static readonly Vector3 SceneAt = new(44.5f, 1.5f, 47.5f);
    private static readonly Vector3 CasterAt = new(42.5f, 1.5f, 44.5f);
    private static readonly Vector3 Away = new(8f, 1f, 8f);

    public static readonly string[] Eight =
    [
        "skill.whirlwind", "skill.leap-slam", "skill.ground-slam", "skill.dash-strike",
        "skill.multishot", "skill.falling-star", "skill.frost-nova", "skill.war-cry",
    ];

    public static readonly string[] Old = ["skill.cleave", "skill.bolt", "skill.mend"];

    public static readonly string[] OnTheGround = ["skill.leap-slam", "skill.ground-slam", "skill.falling-star"];

    private static readonly Lazy<Looks> DayShared = new(() => Record(looks => looks.PlayDay));
    private static readonly Lazy<Looks> NightShared = new(() => Record(looks => looks.PlayNight));
    private static readonly Lazy<Looks> ReducedShared = new(() => Record(looks => looks.PlayReduced));
    private static readonly Lazy<Looks> TraceShared = new(() => Record(looks => looks.PlayTraces));

    // The casts of this recording, by skill.
    public Dictionary<string, Cast> Casts { get; } = [];

    // Of the reduced recording: the same casts again, with the reduced settings.
    public Dictionary<string, Cast> Reduced { get; } = [];

    public string LookSettings { get; private set; } = "";

    public float CrowdCovered { get; private set; }

    public int CrowdCasting { get; private set; }

    public long CrowdDrawn { get; private set; }

    private string? _failure;

    // By day with an enemy to hit, the old three too, and then 25 players casting at once.
    public static Looks Day(string id) => Get(id, DayShared);

    // The eight at midnight, with nothing to hit.
    public static Looks Night(string id) => Get(id, NightShared);

    // The eight by day, then again with the reduced settings if the game has them.
    public static Looks Reduce(string id) => Get(id, ReducedShared);

    // The skills that strike the ground, and what lies there for 15 s after.
    public static Looks Traces(string id) => Get(id, TraceShared);

    private static Looks Get(string id, Lazy<Looks> shared)
    {
        Looks looks = shared.Value;
        Assert.True(looks._failure == null, $"{id}: the scene run behind this test failed: {looks._failure}");
        return looks;
    }

    // The casts must have been accepted and have shown something, or there is nothing to judge.
    public static void AssertSeen(string id, IReadOnlyDictionary<string, Cast> casts)
    {
        string[] missing = [.. Eight.Where(skill => !casts[skill].Accepted || !casts[skill].Shows)
            .Select(skill => casts[skill].Accepted ? $"{skill} shows nothing" : $"the server refused {skill}: {casts[skill].Refusal}")];
        Assert.True(missing.Length == 0, $"{id}: looked for the effect of each of the eight in a second client's picture. {string.Join("; ", missing)}");
    }

    private static Looks Record(Func<Looks, Action<Stage>> play)
    {
        Looks looks = new();
        try
        {
            Stage.Run(Kit, play(looks), Width, Height);
        }
        catch (Exception ex)
        {
            looks._failure = ex.ToString();
        }

        return looks;
    }

    private static (Fighter Caster, EnemyActor Enemy) Set(Stage stage, float hour)
    {
        stage.Place(SceneAt);
        stage.Seat.ProtectedThroughTick = ulong.MaxValue;
        Fighter caster = stage.Arena.Join("caster", CasterAt);
        EnemyActor enemy = stage.Arena.Enemy(Away);

        // Whatever else the world spawns waits far out of the picture.
        stage.Arena.BeforeTick = () =>
        {
            foreach (EnemyActor other in stage.World.Enemies.ActiveActors)
            {
                if (other.Combatant.Actor.Id != enemy.Combatant.Actor.Id)
                {
                    other.SetPosition(Away);
                }
            }
        };

        stage.ShowHour(hour);
        return (caster, enemy);
    }

    private void Each(Stage stage, (Fighter Caster, EnemyActor Enemy) set, IEnumerable<string> skills, Pass pass, Dictionary<string, Cast> into)
    {
        foreach (string skill in skills)
        {
            into[skill] = Watch(stage, set.Caster, set.Enemy, skill, pass);
        }
    }

    private void PlayDay(Stage stage)
    {
        (Fighter Caster, EnemyActor Enemy) set = Set(stage, 12f);
        Each(stage, set, Old.Concat(Eight), Pass.Day, Casts);

        // With all eight refused there is no crowd to look at.
        if (Eight.Any(skill => Casts[skill].Accepted))
        {
            set.Caster.Leave();
            Crowd(stage);
        }
    }

    private void PlayNight(Stage stage) => Each(stage, Set(stage, 0f), Eight, Pass.Night, Casts);

    private void PlayTraces(Stage stage) => Each(stage, Set(stage, 12f), OnTheGround, Pass.Trace, Casts);

    private void PlayReduced(Stage stage)
    {
        (Fighter Caster, EnemyActor Enemy) set = Set(stage, 12f);
        Each(stage, set, Eight, Pass.Day, Casts);

        // War Cry's strengthening ends with its caster's connection, so the second round starts without its aura.
        set.Caster.Leave();
        if (ReduceSettings(stage))
        {
            set.Caster = stage.Arena.Join("caster-reduced", CasterAt);
            Each(stage, set, Eight, Pass.Day, Reduced);
        }
    }

    private enum Pass
    {
        Day,
        Night,
        Trace
    }

    private Cast Watch(Stage stage, Fighter caster, EnemyActor enemy, string key, Pass pass)
    {
        Assert.True(ContentCatalog.Shipped.TryGetSkill(key, out SkillDefinition skill), $"{Kit}: the content has no {key}");
        SkillTiming timing = SkillTiming.Of(key);
        Cast cast = new(key);
        Vector3 caste = CasterAt - (0.5f * Vector3.UnitY);
        Vector3 target = caste + (5f * Vector3.UnitX);
        Vector3 foe = key switch
        {
            "skill.leap-slam" => target + (1.5f * Vector3.UnitX),
            "skill.falling-star" => target + Vector3.UnitX,
            "skill.multishot" or "skill.bolt" => caste + (4f * Vector3.UnitX),
            "skill.ground-slam" or "skill.dash-strike" => caste + (3f * Vector3.UnitX),
            "skill.war-cry" or "skill.mend" => Away,
            _ => caste + (2f * Vector3.UnitX)
        };
        if (pass == Pass.Night)
        {
            foe = Away;
        }

        caster.Body.SetWorldPosition(CasterAt);
        caster.Facing = Vector3.UnitX;
        caster.Refresh();
        if (key == "skill.mend")
        {
            caster.Combatant.Health.SetAuthoritativeState(caster.Combatant.Health.MaxHealth / 2, caster.Combatant.Health.MaxHealth);
        }

        stage.Arena.Hold(enemy, Away);
        stage.Step(30);
        Shot empty = stage.WorldPicture();
        stage.Arena.Hold(enemy, foe);
        stage.Step(20);
        Shot still = stage.WorldPicture();
        Envelope before = Idle(stage, Region.Disc(stage, still, caste, Reach));

        Region near = Region.Disc(stage, still, caste, 6f);
        HashSet<(int, int)> figures = [.. Region.Figure(stage, still, caste).Pixels];
        List<(int X, int Y)> body = [];
        if (foe != Away)
        {
            body = [.. Region.Figure(stage, still, foe, 0.6f, 1.3f).Pixels.Where(p => MathF.Abs(Shot.Luma(still[p.X, p.Y]) - Shot.Luma(empty[p.X, p.Y])) > 0.03f)];
        }

        cast.BodyPixels = body.Count;
        Region[] places = [.. new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ }.Select(way => Region.Disc(
            stage, still, (key is "skill.leap-slam" or "skill.falling-star" ? target : caste) + (1.5f * way), 0.4f))];
        List<(int X, int Y)> impact = [];
        if (pass == Pass.Trace)
        {
            // Without the two figures: the enemy leaves before the trace is looked at.
            HashSet<(int, int)> taken = [.. figures, .. Region.Figure(stage, still, foe, 0.6f, 1.3f).Pixels];
            impact = [.. (key == "skill.ground-slam"
                ? Region.Disc(stage, still, caste + (4f * Vector3.UnitX), 1.5f)
                : Region.Disc(stage, still, target, skill.Radius)).Pixels.Where(p => !taken.Contains(p))];
        }

        Vector3[] lit = [.. stage.Lights.Select(Rest)];
        int hitsBefore = stage.Arena.HitsOn(enemy).Count();

        bool aimed = key is "skill.leap-slam" or "skill.falling-star";
        caster.Wire.SendActionAsync(Fighter.Request(Kit, key, Vector3.UnitX, aimed ? target : null)).GetAwaiter().GetResult();
        ulong sequence = caster.Wire.SentActionSequence;
        bool answered = false;
        int hitFrame = -1;
        int frames = impact.Count > 0 ? timing.EndTick + 8 : timing.EndTick + 48;
        for (int frame = 0; frame < Math.Max(frames, 40); frame++)
        {
            stage.Step();
            Thread.Sleep(1);
            if (!answered)
            {
                ServerActionMessage? message = caster.Received<ServerActionMessage>()
                    .LastOrDefault(m => m.Result.ActionSequence == sequence && m.Result.SessionId == caster.Session.Value);
                if (message != null)
                {
                    answered = true;
                    if (!message.Result.Accepted)
                    {
                        cast.Refusal = message.Result.Rejection?.Reason ?? "no reason";
                        return cast;
                    }
                }
            }

            if (hitFrame < 0 && stage.Arena.HitsOn(enemy).Count() > hitsBefore)
            {
                hitFrame = frame;
            }

            bool flashTime = body.Count > 0 && hitFrame >= 0 && frame <= hitFrame + 24;
            if (frame % 4 != 0 && !flashTime)
            {
                continue;
            }

            Shot shot = stage.WorldPicture();
            if (flashTime)
            {
                cast.PeakBody = MathF.Max(cast.PeakBody, Brightness(shot, before, body));
            }

            if (frame % 4 == 0)
            {
                Look(cast, stage, shot, before, near, figures, places, lit);
            }
        }

        cast.Refusal = answered ? "" : "no answer";
        cast.Hits = stage.Arena.HitsOn(enemy).Count() - hitsBefore;
        if (body.Count > 0)
        {
            cast.EndBody = Brightness(stage.WorldPicture(), before, body);
        }

        if (impact.Count > 0 && cast.Accepted)
        {
            int struck = key switch
            {
                "skill.leap-slam" => timing.TickOf(SkillMarkKind.Arrive),
                "skill.falling-star" => timing.TickOf(SkillMarkKind.Impact),
                _ => timing.TickOf(SkillMarkKind.WaveEnd)
            };
            caster.Body.SetWorldPosition(CasterAt);
            stage.Arena.Hold(enemy, Away);
            stage.Step(40);
            int at = frames + 40;
            cast.Trace.Add(Lying(stage.WorldPicture(), before, impact));
            foreach (int seconds in new[] { 5, 10, 15 })
            {
                int due = struck + (seconds * 64);
                stage.Step(Math.Max(1, due - at));
                at = Math.Max(due, at + 1);
                cast.Trace.Add(Lying(stage.WorldPicture(), before, impact));
            }
        }

        return cast;
    }

    private static Envelope Idle(Stage stage, Region box)
    {
        Shot first = stage.WorldPicture();
        Envelope envelope = new(first.Width, first.Height, box);
        envelope.Add(first);
        for (int i = 0; i < 32; i++)
        {
            stage.Step(4);
            envelope.Add(stage.WorldPicture());
        }

        return envelope;
    }

    private static Vector3 Rest(PointLight light) => light.Position - light.Wander;

    private static void Look(Cast cast, Stage stage, Shot shot, Envelope before, Region near,
        HashSet<(int, int)> figures, Region[] places, Vector3[] lit)
    {
        int count = 0;
        int garish = 0;
        int bright = 0;
        float sum = 0f;
        float squares = 0f;
        bool[] changed = before.Changed(shot, ChangedBy);
        // Only within 6 m of the caster: swaying grass elsewhere is no effect.
        foreach ((int x, int y) in near.Pixels)
        {
            if (!changed[(y * shot.Width) + x] || figures.Contains((x, y)))
            {
                continue;
            }

            Vector3 rgb = Vector3.Clamp(shot[x, y], Vector3.Zero, Vector3.One);
            float luma = Shot.Luma(rgb);
            count++;
            sum += luma;
            squares += luma * luma;
            garish += Measures.Garish(rgb) ? 1 : 0;
            bright += luma > 0.45f ? 1 : 0;
        }

        cast.Drawn += count;
        cast.BrightPixels = Math.Max(cast.BrightPixels, bright);
        if (count > cast.Art.Count)
        {
            float mean = sum / count;
            cast.Art = new ArtStats(count, MathF.Sqrt(MathF.Max(0f, (squares / count) - (mean * mean))), garish / (float)count);
        }

        cast.Covered = MathF.Max(cast.Covered, Covered(shot, before, near));
        PointLight[] added = [.. stage.Lights.Where(light => light.CarrierActorId == 0 && lit.All(at => (at - Rest(light)).Length > 0.5f))];
        cast.NewLights = Math.Max(cast.NewLights, added.Length);
        cast.Lit += added.Length == 0 ? 0f : added.Max(light => Shot.Luma(light.Color) * light.Radius);
        cast.BrighterPlaces = Math.Max(cast.BrighterPlaces, places.Count(place => place.Pixels.Count > 0
            && place.Pixels.Average(p => Shot.Luma(shot[p.X, p.Y]) - before.HighLuma(p.X, p.Y)) > 0.02f));
    }

    // The share of a region that is painted over: far from anything seen there before.
    private static float Covered(Shot shot, Envelope before, Region region)
    {
        bool[] painted = before.Changed(shot, 0.25f);
        return region.Pixels.Count(p => painted[(p.Y * shot.Width) + p.X]) / (float)Math.Max(1, region.Pixels.Count);
    }

    private static float Brightness(Shot shot, Envelope before, List<(int X, int Y)> body) =>
        Measures.Median([.. body.Select(p => (Shot.Luma(shot[p.X, p.Y]) + 0.02f) / (before.MiddleLuma(p.X, p.Y) + 0.02f))]);

    private static Trace Lying(Shot shot, Envelope before, List<(int X, int Y)> place)
    {
        int changed = 0;
        float strength = 0f;
        bool[] solid = before.Changed(shot, ChangedBy);
        foreach ((int x, int y) in place)
        {
            if (solid[(y * shot.Width) + x])
            {
                changed++;
                strength += before.Outside(shot, x, y);
            }
        }

        return new Trace(changed / (float)place.Count, strength / place.Count);
    }

    // Sets the game's reduced settings, if it has them. They are world-look's: whatever of them is named for shake or
    // flashes goes to nothing, and whatever is named for reducing goes on.
    private bool ReduceSettings(Stage stage)
    {
        Type? type = Late.Find("LookSettings");
        if (type == null)
        {
            LookSettings = "the game has no LookSettings";
            return false;
        }

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        object settings = stage.Settings;
        MemberInfo? holder = settings.GetType().GetMembers(Any).FirstOrDefault(member =>
            (member as PropertyInfo)?.PropertyType == type || (member as FieldInfo)?.FieldType == type);
        object? look = holder == null ? null : stage.Late.Get(settings, holder.Name);
        if (holder == null || look == null)
        {
            LookSettings = "the game's settings hold no LookSettings";
            return false;
        }

        int set = 0;
        foreach (PropertyInfo property in type.GetProperties(Any).Where(p => p.SetMethod != null))
        {
            bool off = property.Name.Contains("shake", StringComparison.OrdinalIgnoreCase)
                || property.Name.Contains("flash", StringComparison.OrdinalIgnoreCase);
            bool on = property.Name.Contains("reduc", StringComparison.OrdinalIgnoreCase);
            if (!off && !on)
            {
                continue;
            }

            Type value = property.PropertyType;
            property.SetValue(look, value == typeof(bool) ? on : Convert.ChangeType(on ? 1 : 0, value));
            set++;
        }

        if (set == 0)
        {
            LookSettings = "LookSettings names nothing for shake, flashes or reducing";
            return false;
        }

        stage.Late.Set(settings, holder.Name, look);
        stage.Step(5);
        return true;
    }

    // 25 players in a square, each casting one of the eight at the same moment.
    private void Crowd(Stage stage)
    {
        Vector3 centre = new(44.5f, 1f, 43.5f);
        List<Fighter> crowd = [.. Enumerable.Range(0, 25).Select(i => stage.Arena.Join(
            $"crowd-{i}", centre + new Vector3(((i % 5) - 2) * 2f, 0.5f, ((i / 5) - 2) * 1.5f)))];
        stage.Step(40);
        Region near = Region.Disc(stage, stage.WorldPicture(), centre, 6f);
        Envelope before = Idle(stage, near);
        List<(Fighter Fighter, ulong Sequence)> sent = [];
        for (int i = 0; i < crowd.Count; i++)
        {
            string key = Eight[i % Eight.Length];
            Vector3 ground = crowd[i].Position - (0.5f * Vector3.UnitY);
            bool aimed = key is "skill.leap-slam" or "skill.falling-star";
            crowd[i].Facing = Vector3.UnitX;
            crowd[i].Wire.SendActionAsync(Fighter.Request(Kit, key, Vector3.UnitX, aimed ? ground + (3f * Vector3.UnitX) : null))
                .GetAwaiter().GetResult();
            sent.Add((crowd[i], crowd[i].Wire.SentActionSequence));
        }

        for (int frame = 0; frame < 96; frame++)
        {
            stage.Step();
            Thread.Sleep(1);
            if (frame % 4 == 0)
            {
                Shot shot = stage.WorldPicture();
                CrowdCovered = MathF.Max(CrowdCovered, Covered(shot, before, near));
                bool[] changed = before.Changed(shot, ChangedBy);
                CrowdDrawn += near.Pixels.Count(p => changed[(p.Y * shot.Width) + p.X]);
            }
        }

        CrowdCasting = sent.Count(s => s.Fighter.Received<ServerActionMessage>()
            .Any(m => m.Result.ActionSequence == s.Sequence && m.Result.SessionId == s.Fighter.Session.Value && m.Result.Accepted));
    }
}

using System.Text.Json;
using Dream.Client.Audio;
using Dream.Client.World;
using Dream.Rendering.Actors;
using Dream.Rendering.Core;
using Dream.Rendering.Effects;
using Dream.Rendering.LookContracts;
using Dream.Rendering.Models;
using Dream.Simulation.Combat;
using Dream.Simulation.Enemies;
using Dream.Tests.Integration;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.WorldLook.Hits;

// What one struck enemy did. Flash and shift are against the same enemy at the same point of its idle loop.
internal sealed record Reaction(int BodyPixels, float Rise, float Shift, float LaterRise, float LaterShift, int Particles,
    float RestRise, float RestShift, Mark Mark, bool HitSound);

// What is drawn after 3 s and was not there before: pixels around the enemy (and how many change without a hit), the
// new billboards, and the mean colour of the changed pixels of the ground beside the body.
internal sealed record Mark(int Pixels, int Noise, IReadOnlyList<string> Billboards, Vector3? Colour)
{
    public bool Seen => Billboards.Count > 0 || Pixels >= Noise + Measures.MarkPixels;
}

// The sounds one kind of enemy made when it was hurt and when it died, as the contents of the files that ship.
internal sealed record Voice(string Kind, IReadOnlyList<string> Hurt, IReadOnlyList<string> Death, IReadOnlyList<string> Heard);

// One stage for all the tests of this folder. Three wolves and a skeleton are held still on open ground at noon. One
// wolf and the skeleton are hit, one wolf is killed, one is hit with flashes at 0, and then one enemy of every kind is
// hit and killed for its voice. Nothing is changed in the server's fight: only the client is told of it.
internal sealed class HitRun
{
    private const double Frame = 1d / 60d;

    private static readonly Lazy<(HitRun? Run, string? Error)> Shared = new(() =>
    {
        try
        {
            HitRun run = new();
            Stage.Run("U6", run.Play);
            return (run, null);
        }
        catch (Exception e)
        {
            return (null, e.Message);
        }
    });

    private Stage _stage = null!;
    private Shot _empty = null!;

    public Reaction Hit { get; private set; } = null!;

    public Reaction Bone { get; private set; } = null!;

    public Reaction Kill { get; private set; } = null!;

    public Reaction NoFlash { get; private set; } = null!;

    public List<Voice> Voices { get; } = [];

    public static HitRun For(string id)
    {
        Xunit.Assert.True(Shared.Value.Run != null, $"{id}: the stage with the struck enemies failed: {Shared.Value.Error}");
        return Shared.Value.Run!;
    }

    private void Play(Stage stage)
    {
        _stage = stage;
        stage.BeforeTick = () => stage.Late.Set(stage.Scene, "_clientPresentationTimeSeconds", 100d);
        stage.ShowHour(12f);
        stage.Dev("tp 12 28");
        stage.StepUntil("the player at the open place", () => Vector2.Distance(stage.Player.Xz, new Vector2(12, 28)) < 2f);
        stage.Dev("clear 80");
        stage.Step(120);
        _empty = stage.WorldPicture();

        // Metres from the player: far enough apart that no light or spark of one reaches another.
        // The wolf and the skeleton whose marks are compared both stand on the dirt path, which runs along x.
        List<EnemyActor> actors = Place(("Wolf", new Vector2(-4.5f, 0)), ("RisenSkeleton", new Vector2(4.5f, 0)),
            ("Wolf", new Vector2(0, -4.5f)), ("Wolf", new Vector2(0, 4.5f)));
        Hit = Strike(actors[0], kill: false);
        Bone = Strike(actors[1], kill: false);
        Kill = Strike(actors[2], kill: true);
        LookSettings.Publish(LookSettings.Create(1f, 0f, 0f, LookPass.None, false));
        NoFlash = Strike(actors[3], kill: false);
        LookSettings.Reset();

        ListenToEveryKind();
    }

    private List<EnemyActor> Place(params (string Key, Vector2 Offset)[] wanted)
    {
        List<int> ids = [];
        EnemyRegistry server = _stage.Late.Get<EnemyRegistry>(_stage.World, "_enemies");
        foreach ((string key, Vector2 offset) in wanted)
        {
            _stage.Dev($"spawn {key} 1 4");
            EnemyActor enemy = server.ActiveActors[^1];
            Vector3 at = new(_stage.Player.X + offset.X, enemy.Position.Y, _stage.Player.Z + offset.Y);
            enemy.SetPosition(at);
            // No aggro and this spot as its home: it stands and idles.
            _stage.Late.Set(enemy, "<HomePosition>k__BackingField", at);
            _stage.Late.Set(enemy, "<AggroRange>k__BackingField", 0f);
            ids.Add(enemy.Combatant.Actor.Id);
        }

        EnemyRegistry client = _stage.Late.Get<ClientWorldSession>(_stage.Scene, "_runtime").Enemies;
        List<EnemyActor> found = [];
        for (int frame = 0; frame < 1500; frame++)
        {
            _stage.Step(1, Frame);
            found = [.. ids.Select(id => client.ActiveActors.FirstOrDefault(e => e.Combatant.Actor.Id == id)).OfType<EnemyActor>()];
            if (found.Count == ids.Count && ModelAssets.PendingCount == 0
                && found.All(e => ModelAssets.TryGet(EnemyVisualCatalog.Resolve(e.VisualKey).ModelPath, out _)))
            {
                _stage.Step(10, Frame);
                return found;
            }

            Thread.Sleep(1);
        }

        Xunit.Assert.Fail($"U6: {found.Count} of {ids.Count} spawned enemies reached the client");
        return found;
    }

    private Reaction Strike(EnemyActor enemy, bool kill)
    {
        EnemyVisual visual = EnemyVisualCatalog.Resolve(enemy.VisualKey);
        Xunit.Assert.True(ModelAssets.TryGet(visual.ModelPath, out AnimatedModel? model)
            && model.Skeleton.TryGetClip(visual.Clips.Idle, out _, out _), "U6: an enemy has no idle loop");
        model!.Skeleton.TryGetClip(visual.Clips.Idle, out _, out float loop);

        // Two loops of rest: a picture at the start, one a second in, and one a loop later, all without a hit.
        Shot earlier = _stage.WorldPicture();
        Advance(1d);
        Shot oneSecondIn = _stage.WorldPicture();
        Advance(loop - 1d);
        Shot before = _stage.WorldPicture();
        HashSet<string> billboardsBefore = [.. Near(enemy, 1.5f).Select(Name)];
        int particlesBefore = Near(enemy, 3f).Count();

        Vector2 centre = _stage.ToPixel(enemy.Position + new Vector3(0, 0.5f, 0));
        List<Vector2i> around = Measures.Box(before, centre, 50, 40);
        List<Vector2i> body = Measures.Changed(_empty, before, Measures.Box(before, centre, 26, 26));
        Xunit.Assert.True(body.Count >= 60, $"U6: only {body.Count} pixels of the enemy are seen at {centre}");

        _stage.Sounds.Clear();
        _stage.Events.Publish(new DamageAppliedEvent(enemy.Combatant.Actor, 5, FloatingCombatTextKind.Regular));
        if (kill)
        {
            _stage.Events.Publish(new ActorDiedEvent(enemy.Combatant.Actor));
        }

        _stage.Step(1, Frame);
        Shot first = _stage.WorldPicture();
        int particles = Near(enemy, 3f).Count() - particlesBefore;
        _stage.Step(5, Frame);
        Shot later = _stage.WorldPicture();
        // Whichever sound a slice gives the hit; an idle enemy makes none by itself.
        bool sound = _stage.Sounds.Count > 0;
        particles = Math.Max(particles, Near(enemy, 3f).Count() - particlesBefore);

        Advance(1d - (6 * Frame));
        Shot rested = _stage.WorldPicture();
        double wait = Math.Ceiling(Measures.MarkSeconds / loop) * loop;
        Advance(wait - 1d);
        Shot after = _stage.WorldPicture();

        List<Vector2i> changed = Measures.Changed(before, after, around);
        HashSet<Vector2i> onBody = [.. body];
        List<Vector2i> ground = [.. changed.Where(p => !onBody.Contains(p))];
        Vector3? colour = ground.Count >= Measures.MarkPixels
            ? ground.Aggregate(Vector3.Zero, (sum, p) => sum + after[p.X, p.Y]) / ground.Count
            : null;
        Mark mark = new(changed.Count, Measures.Changed(earlier, before, around).Count,
            [.. Near(enemy, 1.5f).Select(Name).Where(n => !billboardsBefore.Contains(n)).Distinct().Order()], colour);

        return new Reaction(body.Count,
            Measures.MedianRise(before, first, body), Measures.Shift(before, first, body),
            Measures.MedianRise(before, later, body), Measures.Shift(before, later, body),
            particles,
            Measures.MedianRise(oneSecondIn, rested, body), Measures.Shift(oneSecondIn, rested, body),
            mark, sound);
    }

    // Steps no longer than the effects take at once.
    private void Advance(double seconds)
    {
        int frames = (int)Math.Ceiling(seconds / 0.1);
        _stage.Step(frames, seconds / frames);
    }

    // The billboards near an enemy, without the dust that drifts everywhere.
    private IEnumerable<FxInstance> Near(EnemyActor enemy, float metres) =>
        _stage.Effects.Where(i => i.Frame is < (int)FxFrame.Dust0 or >= (int)FxFrame.Ash0
            && Vector2.Distance(i.Position.Xz, enemy.Position.Xz) < metres);

    // A billboard by its cell and hue; how far it has faded does not count.
    private static string Name(FxInstance i)
    {
        float r = i.Color & 0xFF;
        float g = (i.Color >> 8) & 0xFF;
        float b = (i.Color >> 16) & 0xFF;
        float sum = MathF.Max(r + g + b, 1f);
        return $"cell {(int)i.Frame} hue {r / sum:F1}/{g / sum:F1}/{b / sum:F1}";
    }

    private void ListenToEveryKind()
    {
        string content = Path.Combine(RepoRoot.Find(), "dream", "config", "content", "enemies.json");
        using JsonDocument json = JsonDocument.Parse(File.ReadAllText(content));
        string[] kinds = [.. json.RootElement.GetProperty("enemies").EnumerateArray().Select(e => e.GetProperty("key").GetString()!)];
        foreach (string kind in kinds)
        {
            _stage.Dev("clear 80");
            EnemyActor enemy = Place((kind, new Vector2(-4.5f, 0)))[0];
            _stage.Step(60);
            List<string> heard = [];
            List<string> hurt = Listen(enemy, heard, new DamageAppliedEvent(enemy.Combatant.Actor, 5, FloatingCombatTextKind.Regular));
            List<string> death = Listen(enemy, heard, new ActorDiedEvent(enemy.Combatant.Actor));
            Voices.Add(new Voice(kind, hurt, death, heard));
        }
    }

    private List<string> Listen<TEvent>(EnemyActor enemy, List<string> heard, TEvent happening)
    {
        _stage.Sounds.Clear();
        _stage.Events.Publish(happening);
        _stage.Step(30);
        SoundId[] ids = [.. _stage.Sounds
            .Where(s => s.At is not { } at || Vector2.Distance(at.Xz, enemy.Position.Xz) < 1.5f)
            .Select(s => s.Id).Distinct()];
        heard.AddRange(ids.Select(id => id.ToString()));
        return [.. ids.SelectMany(Shipped)];
    }

    // The files of a sound that ship and are not silent, by their contents.
    private static IEnumerable<string> Shipped(SoundId id)
    {
        string folder = Path.Combine(RepoRoot.Find(), "dream", "audio", "sfx");
        string stem = SoundIds.FileStem(id);
        return Directory.EnumerateFiles(folder, stem + "*.wav")
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f), $@"^{stem}(_\d+)?\.wav$"))
            .Where(f => WavClip.Load(f).Samples.Any(s => MathF.Abs(s) > 0.02f))
            .Select(f => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f))));
    }
}

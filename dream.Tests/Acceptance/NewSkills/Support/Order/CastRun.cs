using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Dream.Rendering.Models;
using Dream.Simulation.Content;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Dream.Tests.Acceptance.NewSkills.Support.Order;

// How far the figure's pose moved in one frame, and whether another clip was put in on it: that is a cut, not a movement.
internal readonly record struct Motion(ulong Tick, float Distance, bool Cut);

// The scene's own player casts one skill by its key.
internal sealed record OwnCast(SkillDefinition Row, ulong Start, float Idle, List<Motion> Frames);

// A second client casts one skill in front of the scene: the most that was seen at rest and during the cast.
internal sealed record SeenCast(SkillDefinition Row, bool Accepted, int Instances, int Lights, float Changed, int RestInstances, int RestLights, float RestChanged);

// The casts on a stage: one run of own casts for R119 and R129, made by whichever asks first, and one of a second client's
// casts for R122. Each stays well inside the gate's limit of 75 s for one test. What fails is kept as text, so that each
// test reports it under its own id.
internal sealed partial class CastRun
{
    private static readonly Lazy<CastRun> OwnRun = new(() => Make(beside: false));

    private static readonly Lazy<CastRun> Beside = new(() => Make(beside: true));

    private static readonly Vector3 Other = EightSkills.Caster + new Vector3(3f, 0f, 0f);

    private readonly List<OwnCast> _own = [];
    private readonly List<SeenCast> _seen = [];
    private readonly StringBuilder _log = new();

    private string _failure = "";

    public IReadOnlyList<OwnCast> Own => _own;

    public IReadOnlyList<SeenCast> Seen => _seen;

    // Lines the game wrote during the casts that speak of a failure.
    public List<string> Failures => [.. _log.ToString().Split('\n').Where(line => Failure().IsMatch(line)).Select(line => line.Trim())];

    public static CastRun ByKey(string id) => Checked(id, OwnRun.Value);

    public static CastRun BySecondClient(string id) => Checked(id, Beside.Value);

    private static CastRun Checked(string id, CastRun run)
    {
        Xunit.Assert.True(run._failure.Length == 0, $"{id}: the casts could not be watched: {run._failure}");
        return run;
    }

    [GeneratedRegex("fail|exception|error", RegexOptions.IgnoreCase)]
    private static partial Regex Failure();

    private static CastRun Make(bool beside)
    {
        CastRun run = new();
        try
        {
            Stage.Run("stage", stage => run.Watch(stage, beside), width: 640, height: 400);
        }
        catch (Exception ex)
        {
            run._failure = ex.Message;
        }

        return run;
    }

    private void Watch(Stage stage, bool beside)
    {
        TextWriter outBefore = Console.Out;
        TextWriter errorBefore = Console.Error;
        try
        {
            using StringWriter log = new(_log);
            TextWriter shared = TextWriter.Synchronized(log);
            Console.SetOut(shared);
            Console.SetError(shared);
            stage.ShowHour(12f);
            if (beside)
            {
                Fighter other = stage.Arena.Join("second", Other);
                stage.Place(EightSkills.Caster);
                foreach (string key in EightSkills.Keys)
                {
                    _seen.Add(CastBeside(stage, other, EightSkills.Row("stage", key)));
                }
            }
            else
            {
                foreach (string key in EightSkills.Keys)
                {
                    _own.Add(CastByKey(stage, EightSkills.Row("stage", key)));
                }
            }

            OpenTK.Graphics.OpenGL4.ErrorCode error = GL.GetError();
            if (error != OpenTK.Graphics.OpenGL4.ErrorCode.NoError)
            {
                _log.AppendLine($"GL error {error}");
            }
        }
        finally
        {
            Console.SetOut(outBefore);
            Console.SetError(errorBefore);
        }
    }

    private static OwnCast CastByKey(Stage stage, SkillDefinition row)
    {
        stage.Place(EightSkills.Caster);
        stage.Refresh();
        stage.Bind(0, row.Key);
        Vector2 pointer = stage.ToPixel(EightSkills.Target(row) ?? new Vector3(EightSkills.Caster.X, 1f, EightSkills.Caster.Z + 4f));
        stage.Point(pointer.X, pointer.Y);
        stage.Step(10);

        Pose pose = new(stage);
        float idle = 0f;
        for (int i = 0; i < 24; i++)
        {
            stage.Step();
            Motion motion = pose.Sample(stage.Arena.Tick);
            idle = motion.Cut || i == 0 ? idle : Math.Max(idle, motion.Distance);
        }

        ulong start = 0;
        List<Motion> frames = [];
        for (int i = 0; i < row.Timing.EndTick + 10; i++)
        {
            stage.Keys = i < 2 ? Dream.Tests.Support.TestKeyboard.Down(Keys.D1) : Dream.Tests.Support.TestKeyboard.Down();
            stage.Step();

            // The request and its answer cross loopback in their own time.
            if (start == 0)
            {
                Thread.Sleep(1);
            }

            if (start == 0 && !(bool)stage.Late.Call(stage.Seat.Cooldowns, "IsReady", row.Key, stage.Arena.Tick)!)
            {
                start = stage.Arena.Tick;
            }

            frames.Add(pose.Sample(stage.Arena.Tick));
            if (start == 0 && i == 32)
            {
                // Half a second without a cooldown: refused or never asked.
                break;
            }
        }

        return new OwnCast(row, start, idle, frames);
    }

    private static SeenCast CastBeside(Stage stage, Fighter other, SkillDefinition row)
    {
        other.Place(Other);
        other.Refresh();
        stage.Step(20);
        List<Vector3> places = [other.Position];
        Shot rest = stage.WorldPicture();
        int restInstances = 0;
        int restLights = 0;
        float restChanged = 0f;

        // Rest is watched as long as the cast will be, so that what moves in the scene by itself has the same chance in both.
        int frames = row.Timing.EndTick + 10;
        for (int i = 0; i < frames; i++)
        {
            stage.Step();
            restInstances = Math.Max(restInstances, Near(stage));
            restLights = Math.Max(restLights, stage.Lights.Length);
            if (i % 8 == 4)
            {
                restChanged = Math.Max(restChanged, Changed(stage, rest, stage.WorldPicture(), places));
            }
        }

        // The picture just before the cast: what drifted during the rest is not the cast's.
        rest = stage.WorldPicture();
        Vector3? target = EightSkills.Target(row) is Vector3 place ? place + (Other - EightSkills.Caster) : null;
        other.Wire.SendActionAsync(Fighter.Request("stage", row.Key, Vector3.UnitZ, target)).GetAwaiter().GetResult();
        bool accepted = false;
        int instances = 0;
        int lights = 0;
        float changed = 0f;
        for (int i = 0; i < frames; i++)
        {
            stage.Step();
            if (!accepted)
            {
                Thread.Sleep(1);
            }

            accepted |= !other.IsReady(row.Key);
            places.Add(other.Position);
            if (!accepted && i == 32)
            {
                // Half a second without a cooldown: refused.
                break;
            }

            instances = Math.Max(instances, Near(stage));
            lights = Math.Max(lights, stage.Lights.Length);
            if (i % 8 == 4)
            {
                changed = Math.Max(changed, Changed(stage, rest, stage.WorldPicture(), places));
            }
        }

        return new SeenCast(row, accepted, instances, lights, changed, restInstances, restLights, restChanged);
    }

    // Particles, halos and marks within the area the casts can reach.
    private static int Near(Stage stage) =>
        stage.Effects.Count(effect => Vector3.Distance(new Vector3(effect.Position.X, effect.Position.Y, effect.Position.Z), Other) < 8f);

    // The share of the picture that differs from rest, leaving out both figures wherever they have been: what a figure does
    // is not an effect. Compared are the mean colours of blocks of 8 pixels: the shimmer of single pixels (swaying plants,
    // a flickering flame) averages out, what an effect covers does not.
    private static float Changed(Stage stage, Shot rest, Shot now, List<Vector3> places)
    {
        const int Block = 8;
        List<(Vector2 At, float Radius)> figures = [.. places.Append(stage.Body.Position).Distinct().Select(at =>
        {
            Vector2 centre = stage.ToPixel(at);

            // A figure with its arm and weapon stretched out stays inside 1.8 m (own reading).
            float radius = Math.Max(
                (stage.ToPixel(at + new Vector3(0f, 1.8f, 0f)) - centre).Length,
                (stage.ToPixel(at + new Vector3(1.8f, 0f, 0f)) - centre).Length);
            return (centre, radius);
        })];
        int changed = 0;
        for (int y = 0; y + Block <= now.Height; y += Block)
        {
            for (int x = 0; x + Block <= now.Width; x += Block)
            {
                // 0.08 of full scale in one channel is a difference one can see (own reading).
                Vector3 d = now.Mean(x, y, Block, Block) - rest.Mean(x, y, Block, Block);
                if (Math.Max(Math.Abs(d.X), Math.Max(Math.Abs(d.Y), Math.Abs(d.Z))) > 0.08f
                    && !figures.Exists(f => (new Vector2(x + (Block / 2), y + (Block / 2)) - f.At).LengthSquared < f.Radius * f.Radius))
                {
                    changed++;
                }
            }
        }

        return changed / (float)(now.Width / Block * (now.Height / Block));
    }

    // The pose of the scene's own figure: every animated model its renderer holds (all of the scene's when it holds none),
    // sampled at three points of every node so that turns count as much as moves.
    private sealed class Pose
    {
        private readonly List<AnimatedModelInstance> _figures;
        private System.Numerics.Vector3[] _points = [];
        private string?[] _clips = [];

        public Pose(Stage stage)
        {
            _figures = Find(stage.Render.LocalPlayers);
            if (_figures.Count == 0)
            {
                _figures = Find(stage.Scene);
            }

            Xunit.Assert.True(_figures.Count > 0, "no animated figure was found in the scene");
        }

        public Motion Sample(ulong tick)
        {
            System.Numerics.Vector3[] points = [.. _figures.SelectMany(figure => Enumerable.Range(0, figure.Pose.NodeCount).SelectMany(node =>
            {
                System.Numerics.Matrix4x4 world = figure.Pose.GetNodeWorldMatrix(node);
                return (System.Numerics.Vector3[])
                [
                    world.Translation,
                    System.Numerics.Vector3.Transform(new System.Numerics.Vector3(0f, -0.5f, 0f), world),
                    System.Numerics.Vector3.Transform(new System.Numerics.Vector3(0.5f, 0f, 0f), world)
                ];
            }))];
            string?[] clips = [.. _figures.Select(figure => figure.CurrentClipName)];
            float distance = _points.Length == points.Length
                ? points.Zip(_points, System.Numerics.Vector3.Distance).DefaultIfEmpty(0f).Max()
                : 0f;
            bool cut = !clips.SequenceEqual(_clips);
            (_points, _clips) = (points, clips);
            return new Motion(tick, distance, cut);
        }

        // Walks the fields of the game's own objects.
        private static List<AnimatedModelInstance> Find(object root)
        {
            List<AnimatedModelInstance> found = [];
            HashSet<object> seen = new(ReferenceEqualityComparer.Instance);
            Stack<object> open = new([root]);
            while (open.TryPop(out object? next))
            {
                if (!seen.Add(next))
                {
                    continue;
                }

                if (next is AnimatedModelInstance instance)
                {
                    found.Add(instance);
                    continue;
                }

                if (next is System.Collections.IEnumerable items and not string)
                {
                    foreach (object? item in items)
                    {
                        if (item != null && !item.GetType().IsPrimitive && item.GetType().Namespace != "OpenTK.Mathematics")
                        {
                            open.Push(item);
                        }
                    }
                }

                // Back references lead to every other model of the scene.
                if (next != root && next is Dream.Rendering.Core.Render or Dream.Client.Scenes.PlayScene)
                {
                    continue;
                }

                Type type = next.GetType();
                if (type.Namespace?.StartsWith("Dream", StringComparison.Ordinal) != true)
                {
                    continue;
                }

                for (Type? t = type; t != null; t = t.BaseType)
                {
                    foreach (FieldInfo field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (!field.FieldType.IsPrimitive && !field.FieldType.IsPointer && field.GetValue(next) is { } value && value is not string)
                        {
                            open.Push(value);
                        }
                    }
                }
            }

            return found;
        }
    }
}

using System.Diagnostics;
using System.Reflection;
using System.Text.Json.Nodes;
using Dream.Assets;
using Dream.Rendering.Contracts;
using Dream.Rendering.Equipment;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Stances;

/// <summary>
/// A temporary copy of <c>animations</c> (without its library) that takes made-up rows and clips, and a motion system
/// that reads it. No contract says how the system is given a folder, so this file looks for a constructor with a
/// string: it gets the folder, as <see cref="MotionStage"/> gives it the shipped one. Without one, the test is red.
/// </summary>
internal sealed class StageFolder : IDisposable
{
    private const string TypeName = "Dream.Rendering.Animation.ActorMotionSystem";

    public StageFolder()
    {
        string shipped = Path.GetDirectoryName(AssetPaths.Animation("actions.json"))!;
        Root = Directory.CreateTempSubdirectory("dream-stances-").FullName;
        foreach (string file in Directory.EnumerateFiles(shipped, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(shipped, file);
            if (relative.StartsWith("library" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
            string copy = Path.Combine(Root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
    }

    public string Root { get; }

    public void Dispose() => Directory.Delete(Root, recursive: true);

    /// <summary>Changes the copy's action table.</summary>
    public void EditTable(Action<JsonNode> edit)
    {
        string path = Path.Combine(Root, "actions.json");
        JsonNode table = JsonNode.Parse(File.ReadAllText(path))!;
        edit(table);
        File.WriteAllText(path, table.ToJsonString());
    }

    /// <summary>Puts a clip where the human clips lie.</summary>
    public void Add(MadeClip clip)
    {
        string folder = Directory.CreateDirectory(Path.Combine(Root, "clips", "human")).FullName;
        File.WriteAllBytes(Path.Combine(folder, $"{clip.Name}.glb"), clip.Glb());
    }

    /// <summary>A new motion system on this folder, its clips loaded.</summary>
    public Scene Open()
    {
        Type? type = typeof(ActorPose).Assembly.GetType(TypeName);
        Assert.True(type is not null, $"there is no type {TypeName}");
        List<string> log = [];
        ConstructorInfo? constructor = type!.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(c => c.GetParameters().Any(p => p.ParameterType == typeof(string)))
            .OrderBy(c => c.GetParameters().Length)
            .FirstOrDefault(c => c.GetParameters().All(p => p.HasDefaultValue || Argument(p, log) is not null));
        Assert.True(constructor is not null, $"{TypeName} has no constructor that takes an animation folder; it has: "
            + string.Join("; ", type.GetConstructors().Select(c => c.ToString())));
        object system = constructor!.Invoke([.. constructor.GetParameters().Select(p => Argument(p, log))]);

        ConstructorInfo wrap = typeof(MotionStage).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, [typeof(object)])!;
        Scene scene = new((MotionStage)wrap.Invoke([system]), (IActorPoseSource)system, log);
        scene.Advance(new Walker());
        return scene;
    }

    private object? Argument(ParameterInfo parameter, List<string> log) =>
        parameter.ParameterType == typeof(string) ? Root
        : parameter.ParameterType == typeof(IEquipmentCatalog) ? EquipmentCatalog.Load(Path.Combine(Root, "equipment"), log.Add)
        : parameter.ParameterType == typeof(Action<string>) ? (Action<string>)log.Add
        : parameter.HasDefaultValue ? parameter.DefaultValue
        : null;

    /// <summary>A motion system on the folder and what it has logged.</summary>
    public sealed record Scene(MotionStage Stage, IActorPoseSource Poses, List<string> Log)
    {
        /// <summary>One frame of the walker; red when it has no pose.</summary>
        public Figure Step(Walker walker)
        {
            Advance(walker);
            return Stage.Read(walker.Facts.Actor);
        }

        /// <summary>Moves the walker a frame and draws it, then waits for any clip this started to load.</summary>
        public void Advance(Walker walker)
        {
            walker.Facts = walker.Facts with { Position = walker.Facts.Position + (walker.Facts.Velocity * MotionStage.Frame) };
            Stage.Advance([walker.Inputs()], MotionStage.Frame);
            Stopwatch waited = Stopwatch.StartNew();
            while (Poses.PendingClips > 0)
            {
                Assert.True(waited.Elapsed < TimeSpan.FromSeconds(30), $"{Poses.PendingClips} clips are still loading after 30 s");
                Thread.Sleep(5);
            }

            walker.Facts = walker.Facts with { SkillAgeSeconds = walker.Facts.SkillAgeSeconds + MotionStage.Frame };
        }

        public List<Figure> Run(Walker walker, int frames) => [.. Enumerable.Range(0, frames).Select(_ => Step(walker))];
    }
}

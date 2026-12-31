using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dream.Assets;
using Dream.Rendering.Contracts;
using Dream.Rendering.Equipment;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.GaitForm;

/// <summary>
/// The running motion system. No contract hands one out, so this file alone looks it up by name. When it cannot be
/// made, the test is red and says what was looked for.
/// </summary>
internal sealed class MotionStage
{
    public const float Frame = 1f / 60f;

    private const string TypeName = "Dream.Rendering.Animation.ActorMotionSystem";
    private static readonly TimeSpan ClipWait = TimeSpan.FromSeconds(30);

    private delegate void AdvanceCall(ReadOnlySpan<ActorMotionInputs> actors, float seconds);

    private readonly AdvanceCall _advance;
    private readonly IActorPoseSource _poses;

    private MotionStage(object system)
    {
        MethodInfo? advance = system.GetType().GetMethod("Advance", [typeof(ReadOnlySpan<ActorMotionInputs>), typeof(float)]);
        Assert.True(advance is not null, $"{TypeName} has no Advance(ReadOnlySpan<ActorMotionInputs>, float)");
        Assert.True(system is IActorPoseSource, $"{TypeName} is no IActorPoseSource");
        _advance = advance!.CreateDelegate<AdvanceCall>(system);
        _poses = (IActorPoseSource)system;
    }

    /// <summary>A new motion system with its clips loaded.</summary>
    public static MotionStage Open()
    {
        Type? type = typeof(ActorPose).Assembly.GetType(TypeName);
        Assert.True(type is not null, $"there is no type {TypeName}");
        ConstructorInfo? constructor = type!.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .OrderBy(c => c.GetParameters().Length)
            .FirstOrDefault(c => c.GetParameters().All(p => TryFill(p, out _)));
        Assert.True(constructor is not null, $"{TypeName} has no constructor a test can fill; it has: "
            + string.Join("; ", type.GetConstructors().Select(c => c.ToString())));
        object?[] arguments = [.. constructor!.GetParameters().Select(p => TryFill(p, out object? value) ? value : null)];
        MotionStage stage = new(constructor.Invoke(arguments));

        // Loading may start with the first actor that needs a clip.
        Stopwatch waited = Stopwatch.StartNew();
        do
        {
            stage.Advance([new Walker().Inputs()], Frame);
            if (stage._poses.PendingClips == 0) return stage;
            Thread.Sleep(5);
        }
        while (waited.Elapsed < ClipWait);
        Assert.Fail($"{stage._poses.PendingClips} clips are still loading after {ClipWait.TotalSeconds:0} s");
        return stage;
    }

    /// <summary>One drawn frame. Allocates nothing itself.</summary>
    public void Advance(ReadOnlySpan<ActorMotionInputs> actors, float seconds) => _advance(actors, seconds);

    /// <summary>One drawn frame with this actor alone, and what is drawn of it.</summary>
    public Figure Draw(in ActorMotionInputs actor, float seconds)
    {
        Advance(new ReadOnlySpan<ActorMotionInputs>(in actor), seconds);
        return Read(actor.Actor);
    }

    /// <summary>A copy of the pose of the last frame; red when there is none.</summary>
    public Figure Read(ActorKey actor)
    {
        Assert.True(_poses.TryGet(actor, out ActorPose? pose), $"no pose was solved for {actor}");
        return new Figure(pose!.Joints.ToArray(), pose.Sockets.ToArray(), pose.ModelMatrix, pose.Report, pose.MainHandInLeft, pose.HitFlash);
    }

    private static bool TryFill(ParameterInfo parameter, out object? value)
    {
        value = parameter.HasDefaultValue ? parameter.DefaultValue
            : parameter.ParameterType == typeof(IEquipmentCatalog) ? EquipmentCatalog.Shipped
            : parameter.ParameterType == typeof(Action<string>) ? (Action<string>)(_ => { })
            : parameter.ParameterType == typeof(string) ? Path.GetDirectoryName(AssetPaths.Animation("actions.json"))
            : null;
        return parameter.HasDefaultValue || value is not null;
    }
}

/// <summary>
/// Until the new figure is the default, the game reads DREAM_NEW_FIGURE once per process. An acceptance run asks for the
/// new one before anything can read it; a value set outside stays, and so does the default in every gate.
/// </summary>
internal static class NewFigure
{
    [ModuleInitializer]
    internal static void Ask()
    {
        if (Environment.GetEnvironmentVariable("DREAM_ACCEPTANCE") == "1"
            && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DREAM_NEW_FIGURE")))
        {
            Environment.SetEnvironmentVariable("DREAM_NEW_FIGURE", "1");
        }
    }
}

/// <summary>One figure as drawn in one frame. Lengths are world units unless a name says model units.</summary>
internal sealed record Figure(
    Matrix4[] Joints, Matrix4[] Sockets, Matrix4 Model, ActorAnimationReport Report, bool MainHandInLeft, float HitFlash)
{
    /// <summary>World units in one model unit.</summary>
    public const float Scale = HumanFigure.TargetWorldHeight / HumanFigure.RestHeight;

    /// <summary>One pixel at the game's size, .025 model units. An error below it is not visible.</summary>
    public const float Pixel = .025f * Scale;

    /// <summary>Two pixels: a movement from here on is visible.</summary>
    public const float Visible = 2f * Pixel;

    /// <summary>The rest pose, standing on y = 0 at the origin and facing +Z. For self-tests.</summary>
    public static Figure Rest() => new(
        [.. HumanJoints.RestPositions.Select(Matrix4.CreateTranslation)],
        [.. HumanJoints.Sockets.Select(s => s.Local * Matrix4.CreateTranslation(HumanJoints.RestPositions[s.Joint]))],
        Matrix4.CreateScale(Scale), default, false, 0f);

    public Vector3 At(string joint) => (Joints[Index(joint)] * Model).Row3.Xyz;

    /// <summary>Where a point is now that lies at <paramref name="rest"/> (model units) in the rest pose and rides the joint.</summary>
    public Vector3 Carried(string joint, Vector3 rest)
    {
        int index = Index(joint);
        return Vector3.TransformPosition(rest - HumanJoints.RestPositions[index], Joints[index] * Model);
    }

    /// <summary>The socket's frame in the world, scaled by the model matrix.</summary>
    public Matrix4 Socket(string socket) => Sockets[HumanJoints.SocketIndexOf(socket)] * Model;

    /// <summary>The joint's rotation against its parent.</summary>
    public Quaternion Turn(int joint)
    {
        int parent = HumanJoints.Parents[joint];
        Quaternion own = Joints[joint].ExtractRotation();
        // Row vectors: child = local * parent, and a quaternion product applies its right side first.
        return parent < 0 ? own : (Joints[parent].ExtractRotation().Inverted() * own).Normalized();
    }

    /// <summary>The angle in degrees between the turns of one joint in two frames.</summary>
    public static float Degrees(Figure before, Figure after, int joint)
    {
        Quaternion step = before.Turn(joint).Inverted() * after.Turn(joint);
        return MathHelper.RadiansToDegrees(2f * MathF.Atan2(step.Xyz.Length, MathF.Abs(step.W)));
    }

    public static int Index(string joint)
    {
        int index = HumanJoints.IndexOf(joint);
        Assert.True(index >= 0, $"the rig has no joint {joint}");
        return index;
    }
}

/// <summary>An actor on flat ground at y = 0, moved by the test as the simulation would move it.</summary>
internal sealed class Walker
{
    public const float BodyCentre = .5f;

    public ActorMotionInputs Facts = new(new ActorKey(ActorKind.LocalPlayer, 0), "acceptance", new Vector3(0f, BodyCentre, 0f),
        Vector3.UnitZ, Vector3.Zero, MoveIntent: false, Grounded: true, IsAlive: true, Discontinuity: false);

    public ActorMotionInputs Inputs() => Facts;

    /// <summary>Sets a steady movement. Degrees are from the facing, positive to the figure's left; speed 0 stands.</summary>
    public void Move(float speed, float degrees = 0f)
    {
        Vector3 forward = Facts.Facing.Normalized();
        Vector3 left = Vector3.Cross(Vector3.UnitY, forward);
        (float sin, float cos) = MathF.SinCos(MathHelper.DegreesToRadians(degrees));
        Facts = Facts with { Velocity = ((forward * cos) + (left * sin)) * speed, MoveIntent = speed > 0f };
    }

    /// <summary>Moves by the velocity and draws the frame. An age of a cast grows with it.</summary>
    public Figure Step(MotionStage stage, float seconds = MotionStage.Frame)
    {
        Facts = Facts with { Position = Facts.Position + (Facts.Velocity * seconds) };
        Figure drawn = stage.Draw(in Facts, seconds);
        Facts = Facts with { SkillAgeSeconds = Facts.SkillAgeSeconds + seconds, Discontinuity = false };
        return drawn;
    }

    public List<Figure> Run(MotionStage stage, float duration, float seconds = MotionStage.Frame)
    {
        List<Figure> frames = [];
        for (int i = 0; i < (int)MathF.Round(duration / seconds); i++) frames.Add(Step(stage, seconds));
        return frames;
    }
}

/// <summary>What the feet do on flat ground at y = 0.</summary>
internal static class Feet
{
    // Points of the boot's sole in the rest pose, read from contracts/body_form.json: its sole is at y = 0 from
    // z = -.10 to .19. The right foot mirrors x.
    private static readonly (string Joint, Vector3 At)[] LeftSole =
    [
        (HumanJoints.FootL, new(.155f, 0f, -.08f)), (HumanJoints.ToeL, new(.12f, 0f, .13f)),
        (HumanJoints.ToeL, new(.215f, 0f, .13f)), (HumanJoints.ToeL, new(.17f, 0f, .18f)),
    ];

    private static readonly (string Joint, Vector3 At)[] RightSole =
    [
        (HumanJoints.FootR, new(-.155f, 0f, -.08f)), (HumanJoints.ToeR, new(-.12f, 0f, .13f)),
        (HumanJoints.ToeR, new(-.215f, 0f, .13f)), (HumanJoints.ToeR, new(-.17f, 0f, .18f)),
    ];

    // Height above the lowest point of a run at which a foot still comes down or already leaves.
    private const float Settled = .2f * Figure.Pixel;

    /// <summary>
    /// One time a foot stands: the frame in which it comes within a pixel of the ground, the first and last frame it is
    /// down, the way it slid between these two, and the way the body went meanwhile.
    /// </summary>
    public readonly record struct Stance(bool Left, int Lands, int First, int Last, float Slid, float Travelled)
    {
        public float Share => Slid / Travelled;
    }

    /// <summary>Heel, inner ball, outer ball and tip in the world.</summary>
    public static Vector3[] Sole(Figure figure, bool left) =>
        [.. (left ? LeftSole : RightSole).Select(p => figure.Carried(p.Joint, p.At))];

    public static float Lowest(Figure figure, bool left) => Sole(figure, left).Min(p => p.Y);

    /// <summary>
    /// The stances that begin and end inside the frames. A foot stands while its lowest point is within a pixel of the
    /// ground, in a run of frames in one of which it moves at less than a fifth of the body's speed: a swinging foot
    /// that skims the ground never does. The frames in which it still comes down or already leaves do not count, at most
    /// a quarter of the run at each end; all between them does, so a foot that drags is not excused.
    /// </summary>
    public static List<Stance> Stances(IReadOnlyList<Figure> frames, bool left)
    {
        List<Stance> found = [];
        int first = -1;
        for (int i = 0; i < frames.Count; i++)
        {
            bool low = Lowest(frames[i], left) <= Figure.Pixel;
            if (low && first < 0) first = i;
            if (low || first < 0) continue;
            if (first > 0) AddIfPlanted(frames, left, first, i - 1, found);
            first = -1;
        }

        return found;
    }

    /// <summary>The way the point of the sole that carries the foot moves over the ground between two frames.</summary>
    public static float Slide(Figure before, Figure after, bool left)
    {
        Vector3[] a = Sole(before, left), b = Sole(after, left);
        float least = float.PositiveInfinity;
        for (int i = 0; i < a.Length; i++)
        {
            // The foot rolls and pivots about one point: the one on the ground in both frames that moves least.
            if (a[i].Y <= Figure.Pixel && b[i].Y <= Figure.Pixel) least = MathF.Min(least, (b[i] - a[i]).Xz.Length);
        }

        return float.IsFinite(least) ? least : a.Zip(b, (p, q) => (q - p).Xz.Length).Min();
    }

    private static void AddIfPlanted(IReadOnlyList<Figure> frames, bool left, int first, int last, List<Stance> found)
    {
        int lands = first, most = (last - first) / 4;
        float down = Enumerable.Range(first, last - first + 1).Min(i => Lowest(frames[i], left)) + Settled;
        for (int n = 0; n < most && Lowest(frames[first], left) > down; n++) first++;
        for (int n = 0; n < most && Lowest(frames[last], left) > down; n++) last--;

        float slid = 0f, travelled = 0f;
        bool planted = false;
        for (int i = first + 1; i <= last; i++)
        {
            float slide = Slide(frames[i - 1], frames[i], left);
            float ground = (frames[i].Model.Row3.Xyz - frames[i - 1].Model.Row3.Xyz).Xz.Length;
            slid += slide;
            travelled += ground;
            planted |= slide < .2f * ground;
        }

        if (planted) found.Add(new Stance(left, lands, first, last, slid, travelled));
    }
}

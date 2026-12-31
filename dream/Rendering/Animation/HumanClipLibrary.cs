using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

/// <summary>Degrees a joint of the left side may turn: swing about X (flex) and Z (side) after a twist about Y.</summary>
internal readonly record struct JointRange(
    float FlexMin, float FlexMax, float SideMin, float SideMax, float TwistMin, float TwistMax);

// The human clips of one folder. It loads nothing yet.
internal sealed class HumanClipLibrary
{
    internal const int Version = 0;
    internal const string ExtrasKey = "";
    internal const int MaxKeys = 0;
    internal const double MaxSeconds = 0;
    internal const int MaxBytes = 0;
    internal const double RootSide = 0;
    internal const double RootUp = 0;
    internal const double RootMin = 0;
    internal const double RootTurnPerKey = 0;
    internal const double SpineTwist = 0;
    internal const double SpineBend = 0;

    internal static IReadOnlyList<string> Kinds { get; } = [];

    internal static IReadOnlyList<string> Layers { get; } = [];

    internal static IReadOnlyList<string> Fields { get; } = [];

    internal static IReadOnlyList<string> NeverKeyed { get; } = [];

    internal static IReadOnlyDictionary<string, JointRange> JointRanges { get; } = new Dictionary<string, JointRange>();

    private static readonly Lazy<HumanClipLibrary> s_shipped = new(() => new HumanClipLibrary(string.Empty, _ => { }));

    internal HumanClipLibrary(string folder, Action<string> log)
    {
    }

    internal static HumanClipLibrary Shipped => s_shipped.Value;

    public int Pending => 0;

    public int Find(string name) => -1;

    public string NameOf(int clip) => throw new NotImplementedException();

    public float Length(int clip) => throw new NotImplementedException();

    public float Speed(int clip) => throw new NotImplementedException();

    public bool Loops(int clip) => throw new NotImplementedException();

    public bool InContact(int clip, int foot, float phase) => throw new NotImplementedException();

    public void Sample(int clip, float seconds, Span<Quaternion> turns, out Vector3 pelvis) =>
        throw new NotImplementedException();
}

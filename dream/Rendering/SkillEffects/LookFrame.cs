using Dream.Rendering.Effects;
using Dream.Simulation.Content;
using Dream.Simulation.Runtime;
using OpenTK.Mathematics;

namespace Dream.Rendering.SkillEffects;

internal enum LookDetail : byte { Full, Half, Core }

// How much room the look has among the held quads.
internal enum LookRoom : byte { Enough, Little, Least }

internal readonly record struct LookLight(Vector3 Place, float Radius, Vector3 Colour);

// One cast as a look sees it in one frame.
internal readonly struct LookFrame
{
    private const float TicksPerSecond = SimulationClock.AuthoritativeTicksPerSecond;

    public CastView Cast { get; init; }
    public SkillDefinition Skill { get; init; }
    public LookDetail Detail { get; init; }
    public LookRoom Room { get; init; }
    public float Age { get; init; }              // seconds; stands still from an early end on
    public float Ticks => Age * TicksPerSecond;  // for SkillShapes
    public float BodyAge { get; init; }          // goes on to BodyStopsAtSeconds
    public float Fade { get; init; }             // 1, and after an early end down to 0 in 0.2 s
    public float BodyFade { get; init; }         // the same from BodyStopsAtSeconds on
    public Vector3 Body { get; init; }           // capsule centre now, or the last one known
    public bool HasBody { get; init; }           // false: only pictures with a place of their own
    public Vector3 Eye { get; init; }
    public Vector3 ReleaseEye { get; init; }     // at the first mark; before it, Eye
    public Vector3 LandingEye { get; init; }     // at the Arrive mark; before it, or without one, Eye
    public bool HoldsBow { get; init; }          // as the cast was first seen
    public float Night { get; init; }
    public float Flashes { get; init; }
    public bool Still { get; init; }
    public FxViewBasis Basis { get; init; }
    public CastMemory Memory { get; init; }
    // 1 +- 4 %, from the serial.
    public float Pitch => new FxRandom(Seed(-1)).Range(0.96f, 1.04f);

    // Seconds; +infinity when the cast has no such mark.
    public float Mark(int index) =>
        (uint)index < (uint)Cast.Marks.Length ? Cast.Marks.Span[index] : float.PositiveInfinity;

    // Jitter that is the same in every frame and on every run.
    public FxRandom Random(int cue) => new(Seed(cue));

    // A look numbers its particles 0..47; a coarser level takes fewer of them.
    public bool Takes(int particle) => Detail switch
    {
        LookDetail.Full => true,
        LookDetail.Half => particle % 2 == 0,
        _ => particle % 5 == 0
    };

    private uint Seed(int cue) =>
        unchecked(((uint)Cast.Serial * 0x9E3779B1u) ^ ((uint)(cue + 2) * 0x85EBCA6Bu));
}

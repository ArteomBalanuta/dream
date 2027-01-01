using Dream.Rendering.Core;
using Dream.Rendering.Effects;
using Dream.Rendering.SkillContracts;
using Dream.Rendering.SkillEffects;
using Dream.Simulation.Content;
using OpenTK.Mathematics;

namespace Dream.Tests.Rendering.SkillEffects.Support;

// A director over fakes, moved on frame by frame.
internal sealed class DirectorRig : IRenderFaultSink
{
    public static readonly FxViewBasis Basis = new(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);

    public DirectorRig(ILooks? looks = null)
    {
        Director = new SkillFxDirector(Stage, World, looks ?? Looks, ContentCatalog.Shipped, this);
    }

    public FakeStage Stage { get; } = new();
    public FakeWorld World { get; } = new();
    public HandCasts Casts { get; } = new();
    public TestLooks Looks { get; } = new();
    public SkillFxDirector Director { get; }
    public FxInstance[] Quads { get; } = new FxInstance[SkillFxDirector.HeldBudget];
    public int End { get; private set; }
    public List<(string Source, Exception Fault)> Faults { get; } = [];
    public Vector3 ViewCentre { get; set; }
    public AimPreview Aim { get; set; }
    public bool Still { get; set; }
    public double Clock { get; set; } = 1d;

    public void Report(string source, Exception exception) => Faults.Add((source, exception));

    // Moves the casts on, then draws.
    public void Step(float seconds = 1f / 64f)
    {
        Looks.Step++;
        Casts.Advance(seconds);
        Draw(seconds);
    }

    public void Draw(float seconds = 0f)
    {
        SkillFxFrame frame = new(seconds, ViewCentre, Basis, 0f, 1f, Still, Clock);
        Director.Advance(Casts, in frame);
        End = Director.WriteHeld(Quads, 0, Aim);
    }

    public void Run(float seconds, float step = 1f / 64f)
    {
        for (float at = 0f; at < seconds - (step / 2f); at += step)
        {
            Step(step);
        }
    }

    // The core quad of a cast in what was last written.
    public FxInstance? CoreOf(int serial)
    {
        for (int i = 0; i < End; i++)
        {
            if (Quads[i].Position.X == serial && Quads[i].HalfSize == TestLooks.CoreHalf)
            {
                return Quads[i];
            }
        }

        return null;
    }

    public static byte Red(in FxInstance quad) => (byte)quad.Color;
}

using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using OpenTK.Mathematics;

namespace Dream.Tests.Rendering.SkillEffects.Support;

// A look written for the director's tests: cue n at mark n, one core quad and one extra quad a cast. The core
// quad stands at (serial, age, actor), so that a test reads whose it is from what was written.
internal sealed class TestLooks : ILooks
{
    public const float CoreHalf = 0.1f, ExtraHalf = 0.2f;

    public bool Keep { get; set; } = true;
    public int Marks { get; set; } = 2;
    public int Cues { get; set; } = 8;
    public Func<int, LookFrame, float>? SecondsOf { get; set; }
    public Func<LookFrame, LookLight?>? Light { get; set; }
    public int FailingCast { get; set; }

    // A ring height is asked for with each core.
    public bool AsksHeights { get; set; }
    public int Step { get; set; }
    public List<(int Serial, int Cue, int Step, LookFrame Frame)> Fired { get; } = [];
    public Dictionary<int, LookFrame> Frames { get; } = [];

    public int MarksNeeded(SkillLook look) => Marks;

    public int CueCount(SkillLook look) => Cues;

    public float CueSeconds(SkillLook look, int cue, in LookFrame frame) =>
        SecondsOf?.Invoke(cue, frame) ?? frame.Mark(cue);

    public void Cue(SkillLook look, int cue, in LookFrame frame, ISkillFxStage stage)
    {
        if (Keep)
        {
            Fired.Add((frame.Cast.Serial, cue, Step, frame));
        }

        stage.Sound(SkillSound.LeapSlamCast, frame.Body, 1f, frame.Pitch);
        stage.Emit(default);
        stage.Kick(Vector3.UnitY, 0.5f, 0.2f);
    }

    public void WriteCore(SkillLook look, in LookFrame frame, HeldQuads into)
    {
        into.TryAdd(Quad(in frame, CoreHalf));
        if (Keep)
        {
            Frames[frame.Cast.Serial] = frame;
        }

        if (AsksHeights)
        {
            frame.Memory.TryRingHeight(frame.Body, 2f, out _);
        }

        if (frame.Cast.Serial == FailingCast)
        {
            throw new InvalidOperationException("this look fails");
        }
    }

    public void WriteExtras(SkillLook look, in LookFrame frame, HeldQuads into) => into.TryAdd(Quad(in frame, ExtraHalf));

    public bool TryLight(SkillLook look, in LookFrame frame, out LookLight light)
    {
        LookLight? held = Light?.Invoke(frame);
        light = held ?? default;
        return held.HasValue;
    }

    private static FxInstance Quad(in LookFrame frame, float half) => new()
    {
        Position = new Vector3(frame.Cast.Serial, frame.Age, frame.Cast.CasterActorId),
        HalfSize = half,
        Color = FxInstance.PackColor(1f, 1f, 1f, 1f)
    };
}

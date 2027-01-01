using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;

namespace Dream.Tests.Rendering.SkillEffects.Support;

// The eight looks, noting what the core of each cast was given and what of it was written.
internal sealed class RoomRecorder : ILooks
{
    private readonly ILooks _looks = new LookTable();
    private readonly FxInstance[] _scratch = new FxInstance[SkillFxDirector.HeldBudget];
    private readonly HeldQuads _alone = new();

    // Written: in the frame. Wanted: by the same form with all the room there is.
    public readonly record struct Core(LookRoom Room, LookDetail Detail, int Written, int Wanted, float Age)
    {
        public bool Complete => Written == Wanted;
    }

    // By serial, the last one asked for: that is the one that stays in the frame.
    public Dictionary<int, Core> Cores { get; } = [];

    public int MarksNeeded(SkillLook look) => _looks.MarksNeeded(look);

    public int CueCount(SkillLook look) => _looks.CueCount(look);

    public float CueSeconds(SkillLook look, int cue, in LookFrame frame) => _looks.CueSeconds(look, cue, in frame);

    public void Cue(SkillLook look, int cue, in LookFrame frame, ISkillFxStage stage) =>
        _looks.Cue(look, cue, in frame, stage);

    public void WriteCore(SkillLook look, in LookFrame frame, HeldQuads into)
    {
        _alone.Begin(_scratch, 0);
        _alone.Strength = into.Strength;
        int before = into.Count;
        _looks.WriteCore(look, in frame, into);
        int written = into.Count - before;
        _looks.WriteCore(look, in frame, _alone);
        Cores[frame.Cast.Serial] = new Core(frame.Room, frame.Detail, written, _alone.Count, frame.Age);
    }

    public void WriteExtras(SkillLook look, in LookFrame frame, HeldQuads into) =>
        _looks.WriteExtras(look, in frame, into);

    public bool TryLight(SkillLook look, in LookFrame frame, out LookLight light) =>
        _looks.TryLight(look, in frame, out light);
}

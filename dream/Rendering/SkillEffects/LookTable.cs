using Dream.Rendering.SkillEffects.Looks;

namespace Dream.Rendering.SkillEffects;

// Hands each question to the class of its look.
internal sealed class LookTable : ILooks
{
    public int MarksNeeded(SkillLook look) => look switch
    {
        SkillLook.Whirlwind => WhirlwindLook.MarksNeeded(),
        SkillLook.LeapSlam => LeapSlamLook.MarksNeeded(),
        SkillLook.GroundSlam => GroundSlamLook.MarksNeeded(),
        SkillLook.DashStrike => DashStrikeLook.MarksNeeded(),
        SkillLook.Multishot => MultishotLook.MarksNeeded(),
        SkillLook.FallingStar => FallingStarLook.MarksNeeded(),
        SkillLook.FrostNova => FrostNovaLook.MarksNeeded(),
        SkillLook.WarCry => WarCryLook.MarksNeeded(),
        _ => 0
    };

    public int CueCount(SkillLook look) => look switch
    {
        SkillLook.Whirlwind => WhirlwindLook.CueCount(),
        SkillLook.LeapSlam => LeapSlamLook.CueCount(),
        SkillLook.GroundSlam => GroundSlamLook.CueCount(),
        SkillLook.DashStrike => DashStrikeLook.CueCount(),
        SkillLook.Multishot => MultishotLook.CueCount(),
        SkillLook.FallingStar => FallingStarLook.CueCount(),
        SkillLook.FrostNova => FrostNovaLook.CueCount(),
        SkillLook.WarCry => WarCryLook.CueCount(),
        _ => 0
    };

    public float CueSeconds(SkillLook look, int cue, in LookFrame frame) => look switch
    {
        SkillLook.Whirlwind => WhirlwindLook.CueSeconds(cue, in frame),
        SkillLook.LeapSlam => LeapSlamLook.CueSeconds(cue, in frame),
        SkillLook.GroundSlam => GroundSlamLook.CueSeconds(cue, in frame),
        SkillLook.DashStrike => DashStrikeLook.CueSeconds(cue, in frame),
        SkillLook.Multishot => MultishotLook.CueSeconds(cue, in frame),
        SkillLook.FallingStar => FallingStarLook.CueSeconds(cue, in frame),
        SkillLook.FrostNova => FrostNovaLook.CueSeconds(cue, in frame),
        SkillLook.WarCry => WarCryLook.CueSeconds(cue, in frame),
        _ => float.PositiveInfinity
    };

    public void Cue(SkillLook look, int cue, in LookFrame frame, ISkillFxStage stage)
    {
        switch (look)
        {
            case SkillLook.Whirlwind:
                WhirlwindLook.Cue(cue, in frame, stage);
                break;
            case SkillLook.LeapSlam:
                LeapSlamLook.Cue(cue, in frame, stage);
                break;
            case SkillLook.GroundSlam:
                GroundSlamLook.Cue(cue, in frame, stage);
                break;
            case SkillLook.DashStrike:
                DashStrikeLook.Cue(cue, in frame, stage);
                break;
            case SkillLook.Multishot:
                MultishotLook.Cue(cue, in frame, stage);
                break;
            case SkillLook.FallingStar:
                FallingStarLook.Cue(cue, in frame, stage);
                break;
            case SkillLook.FrostNova:
                FrostNovaLook.Cue(cue, in frame, stage);
                break;
            case SkillLook.WarCry:
                WarCryLook.Cue(cue, in frame, stage);
                break;
        }
    }

    public void WriteCore(SkillLook look, in LookFrame frame, HeldQuads into)
    {
        switch (look)
        {
            case SkillLook.Whirlwind:
                WhirlwindLook.WriteCore(in frame, into);
                break;
            case SkillLook.LeapSlam:
                LeapSlamLook.WriteCore(in frame, into);
                break;
            case SkillLook.GroundSlam:
                GroundSlamLook.WriteCore(in frame, into);
                break;
            case SkillLook.DashStrike:
                DashStrikeLook.WriteCore(in frame, into);
                break;
            case SkillLook.Multishot:
                MultishotLook.WriteCore(in frame, into);
                break;
            case SkillLook.FallingStar:
                FallingStarLook.WriteCore(in frame, into);
                break;
            case SkillLook.FrostNova:
                FrostNovaLook.WriteCore(in frame, into);
                break;
            case SkillLook.WarCry:
                WarCryLook.WriteCore(in frame, into);
                break;
        }
    }

    public void WriteExtras(SkillLook look, in LookFrame frame, HeldQuads into)
    {
        switch (look)
        {
            case SkillLook.Whirlwind:
                WhirlwindLook.WriteExtras(in frame, into);
                break;
            case SkillLook.LeapSlam:
                LeapSlamLook.WriteExtras(in frame, into);
                break;
            case SkillLook.GroundSlam:
                GroundSlamLook.WriteExtras(in frame, into);
                break;
            case SkillLook.DashStrike:
                DashStrikeLook.WriteExtras(in frame, into);
                break;
            case SkillLook.Multishot:
                MultishotLook.WriteExtras(in frame, into);
                break;
            case SkillLook.FallingStar:
                FallingStarLook.WriteExtras(in frame, into);
                break;
            case SkillLook.FrostNova:
                FrostNovaLook.WriteExtras(in frame, into);
                break;
            case SkillLook.WarCry:
                WarCryLook.WriteExtras(in frame, into);
                break;
        }
    }

    public bool TryLight(SkillLook look, in LookFrame frame, out LookLight light)
    {
        switch (look)
        {
            case SkillLook.Whirlwind:
                return WhirlwindLook.TryLight(in frame, out light);
            case SkillLook.LeapSlam:
                return LeapSlamLook.TryLight(in frame, out light);
            case SkillLook.GroundSlam:
                return GroundSlamLook.TryLight(in frame, out light);
            case SkillLook.DashStrike:
                return DashStrikeLook.TryLight(in frame, out light);
            case SkillLook.Multishot:
                return MultishotLook.TryLight(in frame, out light);
            case SkillLook.FallingStar:
                return FallingStarLook.TryLight(in frame, out light);
            case SkillLook.FrostNova:
                return FrostNovaLook.TryLight(in frame, out light);
            case SkillLook.WarCry:
                return WarCryLook.TryLight(in frame, out light);
            default:
                light = default;
                return false;
        }
    }
}

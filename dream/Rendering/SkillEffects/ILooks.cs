namespace Dream.Rendering.SkillEffects;

// The eight looks as the director asks them.
internal interface ILooks
{
    int MarksNeeded(SkillLook look);

    // At most 64.
    int CueCount(SkillLook look);

    // From the marks; +infinity: not known yet, or never.
    float CueSeconds(SkillLook look, int cue, in LookFrame frame);

    // Particles, sound, kick.
    void Cue(SkillLook look, int cue, in LookFrame frame, ISkillFxStage stage);

    void WriteCore(SkillLook look, in LookFrame frame, HeldQuads into);

    void WriteExtras(SkillLook look, in LookFrame frame, HeldQuads into);

    bool TryLight(SkillLook look, in LookFrame frame, out LookLight light);
}

namespace Dream.Rendering.SkillEffects;

public enum SkillLook : byte
{
    None,
    Whirlwind,
    LeapSlam,
    GroundSlam,
    DashStrike,
    Multishot,
    FallingStar,
    FrostNova,
    WarCry
}

public static class SkillLooks
{
    // An unknown key has no look and shows nothing.
    public static SkillLook Of(string skillKey) => skillKey switch
    {
        "skill.whirlwind" => SkillLook.Whirlwind,
        "skill.leap-slam" => SkillLook.LeapSlam,
        "skill.ground-slam" => SkillLook.GroundSlam,
        "skill.dash-strike" => SkillLook.DashStrike,
        "skill.multishot" => SkillLook.Multishot,
        "skill.falling-star" => SkillLook.FallingStar,
        "skill.frost-nova" => SkillLook.FrostNova,
        "skill.war-cry" => SkillLook.WarCry,
        _ => SkillLook.None
    };
}

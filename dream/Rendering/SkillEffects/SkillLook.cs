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
    public static SkillLook Of(string skillKey) => throw new NotImplementedException();
}

using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillContracts;

public enum AimVerdict : byte { Possible, Shortened, Blocked }

// What the ground shows while the local player aims. default is None: nothing is shown.
public readonly record struct AimPreview(
    bool Visible,
    string? SkillKey,
    Vector3 Place,        // on the ground: where the leap comes down, or the star falls
    float RadiusMetres,   // of the strike there, from SkillShapes
    AimVerdict Verdict,
    string? Reason)       // in words, only with Blocked
{
    public static AimPreview None => default;
}

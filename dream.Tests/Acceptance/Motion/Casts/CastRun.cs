using Dream.Assets;
using Dream.Rendering.Equipment;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.Motion.Casts;

/// <summary>
/// A cast of the local player, standing, beside the same figure with the same items that does not cast. What differs
/// between the two is the cast's doing, so an idle that breathes cannot pass for one.
/// </summary>
internal static class CastRun
{
    public readonly record struct Frame(Figure Cast, Figure Without);

    /// <summary>
    /// Stands for a second, then casts. The frames are those drawn from the cast on; the first shows it at
    /// <paramref name="firstAge"/> seconds.
    /// </summary>
    public static List<Frame> Of(
        string? mainHand, string? offHand, string skill, float aimDegrees, float seconds,
        float frame = MotionStage.Frame, float firstAge = MotionStage.Frame)
    {
        (MotionStage stage, Walker walker) = Standing(mainHand, offHand);
        (MotionStage otherStage, Walker other) = Standing(mainHand, offHand);
        walker.Facts = walker.Facts with
        {
            SkillSerial = 1, SkillKey = skill, SkillAgeSeconds = firstAge, SkillDirection = CastMeasures.Aim(aimDegrees),
        };

        List<Frame> frames = [];
        for (int i = 0; i < (int)MathF.Round(seconds / frame); i++)
        {
            frames.Add(new Frame(walker.Step(stage, frame), other.Step(otherStage, frame)));
        }

        return frames;
    }

    /// <summary>
    /// The head of the staff in the item's frame: as far along it as the catalogue says, else half of a staff's
    /// 1.8 m. Null for anything that is not a staff.
    /// </summary>
    public static Vector3? StaffHead(string? mainHand)
    {
        if (mainHand is not ("held.weapon.staff" or "held.weapon.bone-staff")) return null;
        bool known = EquipmentCatalog.Shipped.TryGet(mainHand, out var item) && item.Max.Y > 0f;
        return Vector3.UnitY * (known ? item!.Max.Y : .9f * CastMeasures.UnitsPerMetre);
    }

    /// <summary>The clip names a drawn frame reports, for messages.</summary>
    public static string Clips(Figure figure) => $"clips '{figure.Report.Clip}' and '{figure.Report.UpperClip}'";

    private static (MotionStage Stage, Walker Walker) Standing(string? mainHand, string? offHand)
    {
        MotionStage stage = MotionStage.Open();
        Walker walker = new();
        walker.Facts = walker.Facts with { MainHand = mainHand, OffHand = offHand };
        walker.Run(stage, 1f);
        return (stage, walker);
    }
}

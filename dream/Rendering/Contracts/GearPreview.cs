using Dream.Rendering.Actors;
using Dream.Simulation.Inventory;

namespace Dream.Rendering.Contracts;

public enum PreviewAction : byte { None, Stand, Walk, Run, Sprint, Attack, RunAttack, Skill }

public readonly record struct PreviewMoment(PreviewAction Action, float Seconds, string? SkillKey = null);   // the key only with Skill

// Lets a capture show gear and moments on the local player without a second figure. It changes only what
// is drawn: no inventory, stats, network message or sound. Only capture steps write it. Main thread only;
// reading allocates nothing. Nothing survives the scene.
public sealed class GearPreview
{
    private const float MaxSeconds = 10f;

    private PlayerEquipmentVisuals _gear;

    public bool HasGear { get; private set; }                      // false: draw what is really equipped

    public PlayerEquipmentVisuals Gear => _gear;

    public HeldLightKind HeldLight { get; private set; }           // the light of the drawn item, from the shipped content

    public PreviewMoment Moment { get; private set; }              // Action None: the actor moves as usual

    public uint MomentSerial { get; private set; }                 // grows with every ShowMoment and ClearMoment

    public void ShowGear(in PlayerEquipmentVisuals gear, HeldLightKind light)
    {
        _gear = gear;
        HeldLight = light;
        HasGear = true;
    }

    public void ClearGear()
    {
        _gear = default;
        HeldLight = HeldLightKind.None;
        HasGear = false;
    }

    // 0..10 s, else ArgumentOutOfRangeException and nothing changes.
    public void ShowMoment(PreviewAction action, float seconds, string? skillKey = null)
    {
        // Written so that NaN, which compares false with everything, is refused too.
        if (!(seconds >= 0f && seconds <= MaxSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "A preview moment is 0 to 10 seconds.");
        }

        Moment = new PreviewMoment(action, seconds, action == PreviewAction.Skill ? skillKey : null);
        MomentSerial++;
    }

    public void ClearMoment()
    {
        Moment = default;
        MomentSerial++;
    }
}

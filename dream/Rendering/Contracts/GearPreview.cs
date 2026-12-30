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
    public bool HasGear => throw new NotImplementedException();                      // false: draw what is really equipped

    public PlayerEquipmentVisuals Gear => throw new NotImplementedException();

    public HeldLightKind HeldLight => throw new NotImplementedException();           // the light of the drawn item, from the shipped content

    public PreviewMoment Moment => throw new NotImplementedException();              // Action None: the actor moves as usual

    public uint MomentSerial => throw new NotImplementedException();                 // grows with every ShowMoment and ClearMoment

    public void ShowGear(in PlayerEquipmentVisuals gear, HeldLightKind light) => throw new NotImplementedException();

    public void ClearGear() => throw new NotImplementedException();

    // 0..10 s, else ArgumentOutOfRangeException and nothing changes.
    public void ShowMoment(PreviewAction action, float seconds, string? skillKey = null) => throw new NotImplementedException();

    public void ClearMoment() => throw new NotImplementedException();
}

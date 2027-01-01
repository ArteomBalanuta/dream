using Dream.Simulation.Inventory;
using OpenTK.Mathematics;

namespace Dream.Rendering.LookContracts;

// Published once each in SceneEventHub, on the render thread, inside UpdateFeelFrame.
public static class FeelMoments
{
    // The local player reached a level. Level is the new one, also when several were gained at once.
    public readonly record struct LevelReached(int Level, Vector3 Feet);

    // An item left the ground because somebody took it. ByLocalPlayer is a guess from distance: no words may rest on it.
    public readonly record struct LootPickedUp(long ItemInstanceId, ItemRarity Rarity, Vector3 Position, bool ByLocalPlayer);

    // A new item lies on the ground.
    public readonly record struct LootDropped(long ItemInstanceId, ItemRarity Rarity, Vector3 Position);
}

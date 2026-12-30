using System.Collections.Concurrent;
using OpenTK.Mathematics;
using Dream.Assets;
using Dream.Rendering.Actors;
using Dream.Rendering.Outfit;

namespace Dream.Rendering.Contracts;

// Old or new human figure. Read once from DREAM_NEW_FIGURE: "1" new, "0" old; anything else gives the default.
public static class FigureSwitch
{
    private static readonly ConcurrentDictionary<string, bool> ShippedVillagers = new(StringComparer.Ordinal);
    private static readonly Func<string, bool> OnDisk = static model => File.Exists(AssetPaths.Animation(model));

    public static bool DefaultIsNew => FigureDefault.IsNew;

    public static bool UseNew { get; } = Parse(Environment.GetEnvironmentVariable("DREAM_NEW_FIGURE"), DefaultIsNew);

    // UseNew, and the new model of this villager ships (HumanFigure.VillagerModelPath). Each file is
    // looked for once per process; then no allocation.
    public static bool UseNewVillager(string? visualKey) =>
        UseNew && ShippedVillagers.GetOrAdd(
            HumanFigure.VillagerModelPath(visualKey), static (_, key) => HasVillager(key, OnDisk), visualKey);

    internal static bool Parse(string? value, bool defaultIsNew) => value switch
    {
        "1" => true,
        "0" => false,
        _ => defaultIsNew,
    };

    // fileExists is asked with the model's path below the animations folder.
    internal static bool HasVillager(string? visualKey, Func<string, bool> fileExists) =>
        fileExists(HumanFigure.VillagerModelPath(visualKey));
}

public interface IActorDrawFacts
{
    // Where the flame of a lit held item is, in the space that ActorPose.ModelMatrix (or the old model matrix)
    // maps to the world. False: nothing lit in either hand, or the actor has no pose. The off hand wins when
    // both are lit, as in EquipmentSlots.ResolveHeldLight.
    bool TryGetFlamePoint(ActorKey actor, string? identity, in PlayerEquipmentVisuals shown, out Vector3 point);

    // The corners of the boxes of body and gear as drawn last, in that same model space; appends to corners.
    // False, and nothing appended: the actor was not drawn in the last frame.
    bool TryAppendBounds(ActorKey actor, List<Vector3> corners, out Matrix4 modelMatrix);

    // What motion reported for the pose that was drawn last.
    bool TryGetAnimation(ActorKey actor, out ActorAnimationReport report);
}

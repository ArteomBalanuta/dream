using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Equipment;

// What today's part models say about an item: where it reaches, where it burns and which set it is of.
internal static class PartEquipment
{
    internal static readonly (string Id, string Title, string[] Items)[] Sets =
    [
        ("leather", "Leather",
        [
            "worn.head.leather-cap", "worn.body.leather-vest", "worn.hands.leather-gloves",
            "worn.legs.leather-leggings", "worn.feet.leather-boots", "worn.back.travel-cloak",
        ]),
        ("iron", "Iron and chain",
        [
            "worn.head.iron-helm", "worn.body.chain-hauberk", "worn.hands.iron-gauntlets", "worn.legs.chain-chausses",
            "worn.legs.plated-leggings", "worn.feet.iron-boots", "worn.back.hooded-cloak",
        ]),
        ("plate", "Plate",
        [
            "worn.head.greathelm", "worn.body.plate-cuirass", "worn.hands.plate-gauntlets", "worn.legs.plate-greaves",
            "worn.feet.plate-sabatons", "worn.back.grave-mantle",
        ]),
        ("sorcerer", "Sorcerer",
        [
            "worn.head.sorcerer-crown", "worn.body.sorcerer-regalia", "worn.hands.sorcerer-gauntlets",
            "worn.legs.sorcerer-greaves", "worn.feet.sorcerer-sabatons", "worn.back.sorcerer-mantle",
        ]),
    ];

    internal static IEnumerable<string> Ids => ArmourMeshCatalog.KnownVisualIds.Concat(WeaponMeshCatalog.KnownVisualIds);

    internal static bool IsKnown(string id) => ArmourMeshCatalog.IsKnown(id) || WeaponMeshCatalog.IsKnown(id);

    internal static string? SetOf(string id) => Array.Find(Sets, set => set.Items.Contains(id)).Id;

    // A held item in its own frame at the size it is drawn; a worn one in the space of the rig at rest, both sides of
    // a pair included. An id that is not worn has the bounds of the held model it is drawn as.
    internal static (Vector3 Min, Vector3 Max) Bounds(string id)
    {
        List<Vector3> corners = [];
        float scale = 1f;
        if (ArmourMeshCatalog.Resolve(id) is { } worn)
        {
            Mount(worn, corners);
        }
        else
        {
            foreach (WeaponPart part in WeaponMeshCatalog.Resolve(id).Parts)
            {
                WornArmourRenderer.AppendBoxCorners(part.ToMatrix(), corners);
            }

            scale = HeldItemScale.Resolve(id);
        }

        Vector3 min = corners[0];
        Vector3 max = corners[0];
        foreach (Vector3 corner in corners)
        {
            min = Vector3.ComponentMin(min, corner);
            max = Vector3.ComponentMax(max, corner);
        }

        return (min * scale, max * scale);
    }

    internal static Vector3? Flame(string id) =>
        WeaponMeshCatalog.TryGetFlamePoint(id, out Vector3 point) ? point * HeldItemScale.Resolve(id) : null;

    // Moves a model that was made to be gripped down until it hangs from the origin: by the ring of its bail, or
    // by its top when it has none.
    internal static Vector3 HangingOffset(string id)
    {
        float? ring = null;
        foreach (WeaponPart part in WeaponMeshCatalog.Resolve(id).Parts)
        {
            if (part.Shape == EquipmentShape.Ring && !(part.Center.Y <= ring))
            {
                ring = part.Center.Y;
            }
        }

        return new Vector3(0f, -(ring * HeldItemScale.Resolve(id) ?? Bounds(id).Max.Y), 0f);
    }

    // As the old figure places it, with the old body part's frame laid into the rig by the sockets old-*.
    private static void Mount(ArmourModel model, List<Vector3> corners)
    {
        switch (model.Mount)
        {
            case ArmourMount.Head:
                Append(model, Matrix4.Identity, HumanJoints.OldHead, corners);
                break;
            case ArmourMount.Arms:
                Pair(model, WornArmourRenderer.ArmOffsetX, HumanJoints.OldArmL, HumanJoints.OldArmR, corners);
                break;
            case ArmourMount.Legs:
                Pair(model, 0f, HumanJoints.OldLegL, HumanJoints.OldLegR, corners);
                break;
            case ArmourMount.Feet:
                Pair(model, 0f, HumanJoints.OldFootL, HumanJoints.OldFootR, corners);
                break;
            default:
                Append(model, Matrix4.Identity, HumanJoints.OldTorso, corners);
                break;
        }
    }

    private static void Pair(ArmourModel model, float offsetX, string left, string right, List<Vector3> corners)
    {
        Append(model, WornArmourRenderer.CreateSideAttach(+1f, offsetX), left, corners);
        Append(model, WornArmourRenderer.CreateSideAttach(-1f, offsetX), right, corners);
    }

    private static void Append(ArmourModel model, Matrix4 attach, string socketName, List<Vector3> corners)
    {
        HumanSocket socket = HumanJoints.Sockets[HumanJoints.SocketIndexOf(socketName)];
        Matrix4 rest = socket.Local * Matrix4.CreateTranslation(HumanJoints.RestPositions[socket.Joint]);
        WornArmourRenderer.AppendModelCorners(model, attach * rest, corners);
    }
}

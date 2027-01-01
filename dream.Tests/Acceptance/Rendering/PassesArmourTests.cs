using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

/// <summary>Worn armour on the new figure (spec 2.3), one item in each of the seven worn slots.</summary>
[Collection(Dream.Tests.RenderThreadAffinityCollection.Name)]
public sealed class PassesArmourTests
{
    // Chosen: a block of 3 x 3 pixels, the smallest thing a player sees.
    private const int MinPixels = 9;

    // Chosen: on each side of a paired slot, a speck of 2 x 2 pixels.
    private const int MinPixelsPerSide = 4;

    // Chosen: four fifths of what an item adds lies where its slot is; the rest is room for a rim or a hem.
    private const float ShareInSlot = .8f;

    private const string Cuirass = "worn.body.plate-cuirass";

    private sealed record Slot(
        string Name, string Id, Func<string, PlayerEquipmentVisuals> Wear, float Yaw, float RadiusPixels,
        (Vector3 A, Vector3 B)[] Where, Vector3[] Sides);

    // Where each slot is, as lines between rest positions of HumanJoints in rig units. The radius is chosen:
    // the half thickness of the limb or trunk there plus the piece on it, at 40 px per rig unit.
    private static readonly Slot[] Slots =
    [
        new("head", "worn.head.iron-helm", id => new(Head: id), PassesStage.FacingCamera, 18f,
            [(new(0f, 2.2f, 0f), new(0f, 2.68f, 0f))], []),
        new("body", Cuirass, id => new(Body: id), PassesStage.FacingCamera, 18f,
            [(new(0f, 1.3f, 0f), new(0f, 2.1f, 0f)), (new(-.3f, 2f, 0f), new(.3f, 2f, 0f)),
             (new(.3f, 2f, 0f), new(.45f, .99f, 0f)), (new(-.3f, 2f, 0f), new(-.45f, .99f, 0f))], []),
        new("hands", "worn.hands.plate-gauntlets", id => new(Hands: id), PassesStage.FacingCamera, 14f,
            [(new(.36f, 1.57f, 0f), new(.45f, .9f, .05f)), (new(-.36f, 1.57f, 0f), new(-.45f, .9f, .05f))],
            [new(.43f, 1.005f, .05f), new(-.43f, 1.005f, .05f)]),
        new("legs", "worn.legs.plate-greaves", id => new(Legs: id), PassesStage.FacingCamera, 16f,
            [(new(0f, 1.3f, 0f), new(.155f, .165f, 0f)), (new(0f, 1.3f, 0f), new(-.155f, .165f, 0f))],
            [new(.142f, .735f, .012f), new(-.142f, .735f, .012f)]),
        new("feet", "worn.feet.iron-boots", id => new(Feet: id), PassesStage.FacingCamera, 14f,
            [(new(.142f, .735f, 0f), new(.172f, .05f, .13f)), (new(-.142f, .735f, 0f), new(-.172f, .05f, .13f))],
            [new(.165f, .1f, .05f), new(-.165f, .1f, .05f)]),
        // Seen from behind, where a cloak is.
        new("back", "worn.back.travel-cloak", id => new(Back: id), PassesStage.FacingAway, 22f,
            [(new(0f, 2.05f, -.2f), new(0f, .84f, -.29f)), (new(.24f, 2f, -.2f), new(.33f, .84f, -.25f)),
             (new(-.24f, 2f, -.2f), new(-.33f, .84f, -.25f))], []),
        // The companion floats by its socket.
        new("companion", "worn.companion.ember-wisp", id => new(Companion: id), PassesStage.FacingCamera, 24f,
            [(new(.42f, 2.245f, -.1f), new(.42f, 2.245f, -.1f))], []),
    ];

    [AcceptanceFact("R070")]
    public void WornArmour_IsDrawnWhereItsSlotIs()
    {
        Assert.Equal(7, Slots.Length);
        PassesStage.RequireItems("R070", [.. Slots.Select(slot => slot.Id)]);
        PassesStage.RequireModels("R070", Cuirass);

        PassesStage.Run(stage =>
        {
            List<string> failures = [];
            // The cuirass is the one worn model there is by now; then every slot as its stand-in.
            Check(stage, Slots.Single(slot => slot.Id == Cuirass), "model", failures);
            stage.AsStandIns([.. Slots.Select(slot => slot.Id)]);
            foreach (Slot slot in Slots)
            {
                Check(stage, slot, "stand-in", failures);
            }

            Assert.True(failures.Count == 0, string.Join("\n", failures));
        });
    }

    private static void Check(PassesStage stage, Slot slot, string form, List<string> failures)
    {
        stage.Pose(slot.Yaw);
        PassesMask added = stage.Draw(slot.Wear(slot.Id)).Added(stage.Draw());
        string item = $"R070: {slot.Id} ({form}, {slot.Name} slot)";
        if (added.Count < MinPixels)
        {
            failures.Add($"{item} adds {added.Count} pixels, at least {MinPixels} expected");
            return;
        }

        (Vector2, Vector2)[] where = [.. slot.Where.Select(line => (stage.ToPixels(line.A), stage.ToPixels(line.B)))];
        float share = added.ShareNear(where, slot.RadiusPixels);
        if (share < ShareInSlot)
        {
            failures.Add($"{item}: {share:P0} of its pixels lie within {slot.RadiusPixels} px of the slot, at least {ShareInSlot:P0} expected");
        }

        foreach (Vector3 side in slot.Sides)
        {
            int near = added.CountNear(stage.ToPixels(side), slot.RadiusPixels);
            if (near < MinPixelsPerSide)
            {
                failures.Add($"{item}: {near} pixels on the side at x {side.X}, at least {MinPixelsPerSide} expected");
            }
        }
    }
}

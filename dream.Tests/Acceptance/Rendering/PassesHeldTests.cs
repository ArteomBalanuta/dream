using Dream.Rendering.Actors;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

/// <summary>Held weapons and shields on the new figure (spec 2.3).</summary>
[Collection(Dream.Tests.RenderThreadAffinityCollection.Name)]
public sealed class PassesHeldTests
{
    // The plan: a held item is drawn within 6 px of the socket of its hand.
    private const float HandReachPixels = 6f;

    // Chosen: a block of 3 x 3 pixels, the smallest thing a player sees.
    private const int MinPixels = 9;

    private const string Sword = "held.weapon.sword";
    private const string Axe = "held.weapon.axe";
    private const string Kite = "held.shield.kite";

    // Chosen: 60 px at the game's size, further than the reach above, so an item left behind is noticed.
    private static readonly Vector3 Raise = new(1.2f, .9f, 0f);

    [AcceptanceFact("R066")]
    public void HeldWeapons_AreDrawnInTheHand_AndGoWithIt()
    {
        PassesStage.RequireItems("R066", Sword, Axe);
        PassesStage.RequireModels("R066", Sword);

        PassesStage.Run(stage =>
        {
            stage.AsStandIns(Axe);
            List<string> failures = [];
            // The main hand is the right one: its socket is grip-r.
            Check(stage, "R066", new PlayerEquipmentVisuals(MainHand: Sword), "grip-r", "hand-r", -1f, failures);
            Check(stage, "R066", new PlayerEquipmentVisuals(MainHand: Axe), "grip-r", "hand-r", -1f, failures);
            Assert.True(failures.Count == 0, string.Join("\n", failures));
        });
    }

    [AcceptanceFact("R067")]
    public void HeldShields_AreDrawnOnTheHand_AndGoWithIt()
    {
        PassesStage.RequireItems("R067", Kite);

        PassesStage.Run(stage =>
        {
            stage.AsStandIns(Kite);
            List<string> failures = [];
            Check(stage, "R067", new PlayerEquipmentVisuals(OffHand: Kite), "shield-l", "hand-l", 1f, failures);
            Assert.True(failures.Count == 0, string.Join("\n", failures));
        });
    }

    private static void Check(
        PassesStage stage, string requirement, PlayerEquipmentVisuals shown, string socket, string hand, float outward, List<string> failures)
    {
        string item = shown.MainHand ?? shown.OffHand!;
        foreach (Vector3 by in new[] { Vector3.Zero, new Vector3(outward * Raise.X, Raise.Y, Raise.Z) })
        {
            stage.Pose(PassesStage.FacingCamera, hand, by);
            PassesMask added = stage.Draw(shown).Added(stage.Draw());
            string where = by == Vector3.Zero ? "at rest" : "with the hand raised";
            float distance = added.DistanceTo(stage.ToPixels(stage.Socket(socket).ExtractTranslation()));
            if (added.Count < MinPixels)
            {
                failures.Add($"{requirement}: {item} {where} adds {added.Count} pixels, at least {MinPixels} expected");
            }
            else if (distance > HandReachPixels)
            {
                failures.Add($"{requirement}: {item} {where} is drawn {distance:F1} px from {socket}, at most {HandReachPixels} px allowed");
            }
        }
    }
}

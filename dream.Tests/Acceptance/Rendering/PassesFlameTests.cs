using Dream.Rendering.Actors;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

/// <summary>
/// The flame point of a held torch and lantern on the new figure (spec 2.3). The point is given in the space the
/// pose's model matrix maps to the world (IActorDrawFacts.TryGetFlamePoint).
/// </summary>
[Collection(Dream.Tests.RenderThreadAffinityCollection.Name)]
public sealed class PassesFlameTests
{
    // The plan: the point lies on the drawn item within 2 px.
    private const float OnItemPixels = 2f;

    // The plan's 2 px in rig units, 40 px each at 1440 x 1024 and 18 m.
    private const float FollowTolerance = .05f;

    private const string Torch = "held.tool.torch";
    private const string Lantern = "held.tool.lantern";
    private const string Sword = "held.weapon.sword";
    private const string Kite = "held.shield.kite";

    // Half a unit up and forward: 20 px and more, far beyond the tolerance.
    private static readonly Vector3 Raise = new(0f, .5f, .3f);

    [AcceptanceFact("R068")]
    public void TorchFlamePoint_SitsOnTheTorch_InEitherHand() => Check("R068", Torch, Lantern);

    [AcceptanceFact("R069")]
    public void LanternFlamePoint_SitsOnTheLantern_InEitherHand() => Check("R069", Lantern, Torch);

    private static void Check(string requirement, string light, string otherLight)
    {
        PassesStage.RequireItems(requirement, light, otherLight, Sword, Kite);

        PassesStage.Run(stage =>
        {
            stage.Draw();
            Vector3 offHand = CheckHand(stage, requirement, light, new PlayerEquipmentVisuals(OffHand: light), "grip-l", "hand-l");
            CheckHand(stage, requirement, light, new PlayerEquipmentVisuals(MainHand: light), "grip-r", "hand-r");

            stage.Pose(PassesStage.FacingCamera);
            PlayerEquipmentVisuals both = new(MainHand: otherLight, OffHand: light);
            Vector3 won = Point(stage, requirement, both);
            Assert.True(
                (won - offHand).Length <= FollowTolerance,
                $"{requirement}: with {otherLight} in the main hand and {light} in the off hand the point is {won}, expected the off hand's {offHand}");

            foreach (PlayerEquipmentVisuals unlit in new[] { default, new PlayerEquipmentVisuals(MainHand: Sword, OffHand: Kite) })
            {
                stage.Draw(unlit);
                Assert.False(
                    stage.TryGetFlamePoint(unlit, out Vector3 point),
                    $"{requirement}: nothing lit is held ({unlit.MainHand}, {unlit.OffHand}), yet a flame point {point} is given");
            }
        });
    }

    // Returns the point at rest.
    private static Vector3 CheckHand(
        PassesStage stage, string requirement, string light, PlayerEquipmentVisuals shown, string socket, string hand)
    {
        stage.Pose(PassesStage.FacingCamera);
        Matrix4 restSocket = stage.Socket(socket);
        Vector3 rest = Point(stage, requirement, shown);
        CheckOnItem(stage, requirement, light, shown, rest, $"{socket} at rest");

        stage.Pose(PassesStage.FacingCamera, hand, Raise);
        Vector3 raised = Point(stage, requirement, shown);
        Vector3 expected = rest + (stage.Socket(socket).ExtractTranslation() - restSocket.ExtractTranslation());
        Assert.True(
            (raised - expected).Length <= FollowTolerance,
            $"{requirement}: {light} on {socket}: the hand moved, the point is {raised}, expected {expected} within {FollowTolerance}");
        CheckOnItem(stage, requirement, light, shown, raised, $"{socket} raised");
        return rest;
    }

    private static void CheckOnItem(
        PassesStage stage, string requirement, string light, PlayerEquipmentVisuals shown, Vector3 point, string where)
    {
        PassesMask item = stage.Draw(shown).Added(stage.Draw());
        float distance = item.DistanceTo(stage.ToPixels(point));
        Assert.True(
            distance <= OnItemPixels,
            $"{requirement}: the flame point of {light} ({where}) is {distance:F1} px from the drawn item, at most {OnItemPixels} px allowed");
    }

    private static Vector3 Point(PassesStage stage, string requirement, PlayerEquipmentVisuals shown)
    {
        stage.Draw(shown);
        Assert.True(
            stage.TryGetFlamePoint(shown, out Vector3 point),
            $"{requirement}: no flame point for main hand {shown.MainHand ?? "nothing"}, off hand {shown.OffHand ?? "nothing"}");
        return point;
    }
}

using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

/// <summary>The shadow of the new figure (spec 2.3) and of what it wears and holds (spec 7.3).</summary>
[Collection(Dream.Tests.RenderThreadAffinityCollection.Name)]
public sealed class PassesShadowTests
{
    // Chosen: 4 px of a player's screen, .025 rig units each: an item that adds less casts nothing to see.
    private const float GrownRigUnits = .05f;

    // Chosen: 6 px at the game's size, the reach within which a held item is at its hand.
    private const float ReachRigUnits = .15f;

    // Chosen: a figure 1.2 units high casts at least a twentieth of a square unit, a quarter of its front.
    private const float MinFigureArea = .05f;

    private const string Cuirass = "worn.body.plate-cuirass";
    private const string Leggings = "worn.legs.leather-leggings";
    private const string Sword = "held.weapon.sword";
    private const string Kite = "held.shield.kite";

    // 48 px up and out, so that what moved lands clear of the body's own shadow.
    private static readonly Vector3 Raise = new(1.2f, .4f, 0f);

    [AcceptanceFact("R073")]
    public void NewFigure_WritesItsShapeIntoTheSunMap_UntilTheCastersAreCleared() =>
        PassesStage.Run(stage =>
        {
            stage.Draw();
            PassesShadow shadow = stage.SunShadow(PassesStage.Noon);

            float texel = shadow.TexelWorld(PassesStage.Focus);
            int written = shadow.Mask.Count;
            Assert.True(
                written * texel * texel >= MinFigureArea,
                $"R073: the sun map holds {written} texels ({written * texel * texel:F3} square units), at least {MinFigureArea} expected");
            List<string> failures = [];
            foreach (string joint in new[] { "head", "spine2", "pelvis", "hand-l", "hand-r", "foot-l", "foot-r" })
            {
                Vector3 world = stage.ToWorld(HumanJoints.RestPositions[HumanJoints.IndexOf(joint)]);
                if (shadow.CountNear(world, ReachRigUnits * PassesStage.Scale) == 0)
                {
                    failures.Add($"R073: no shadow where {joint} falls");
                }
            }

            Assert.True(failures.Count == 0, string.Join("\n", failures));
            Assert.True(
                shadow.CountNear(stage.ToWorld(new Vector3(3f, 1.3f, 0f)), ReachRigUnits * PassesStage.Scale) == 0,
                "R073: the sun map is written 3 rig units beside the figure, so it does not hold the figure's shape");

            stage.ClearCasters();
            int left = stage.SunShadow(PassesStage.Noon).Mask.Count;
            Assert.True(left == 0, $"R073: {left} texels are written after ClearCasters, expected none");
        });

    [AcceptanceFact("R189")]
    public void Equipment_CastsSunShadowsAsTheBodyDoes() =>
        Check("R189", stage => stage.SunShadow(PassesStage.Noon));

    [AcceptanceFact("R190")]
    public void Equipment_CastsMoonShadowsAsTheBodyDoes() =>
        Check("R190", stage => stage.SunShadow(PassesStage.Midnight));

    [AcceptanceFact("R191")]
    public void Equipment_CastsFireShadowsAsTheBodyDoes() =>
        Check("R191", stage => stage.FireShadow(excludeOwner: 0), stage =>
        {
            stage.Draw();
            int own = stage.FireShadow(excludeOwner: PassesStage.OwnerId).Mask.Count;
            Assert.True(own == 0, $"R191: the owner's own light shades {own} texels of the body, expected none");
        });

    private static void Check(string requirement, Func<PassesStage, PassesShadow> cast, Action<PassesStage>? more = null)
    {
        PassesStage.RequireItems(requirement, Cuirass, Leggings, Sword, Kite);
        PassesStage.RequireModels(requirement, Cuirass, Sword);

        PassesStage.Run(stage =>
        {
            stage.AsStandIns(Leggings, Kite);
            List<string> failures = [];
            PassesShadow bare = Shadow(stage, default, cast);
            Assert.True(bare.Mask.Count > 0, $"{requirement}: the bare body casts no shadow");

            foreach (PlayerEquipmentVisuals one in new PlayerEquipmentVisuals[]
                     { new(Body: Cuirass), new(Legs: Leggings), new(MainHand: Sword), new(OffHand: Kite) })
            {
                string id = one.Body ?? one.Legs ?? one.MainHand ?? one.OffHand!;
                PassesShadow dressed = Shadow(stage, one, cast);
                float side = GrownRigUnits * PassesStage.Scale / dressed.TexelWorld(PassesStage.Focus);
                int needed = Math.Max(1, (int)(side * side));
                int grown = dressed.Mask.Without(bare.Mask).Count;
                if (grown < needed)
                {
                    failures.Add($"{requirement}: {id} enlarges the shadow of the bare body by {grown} texels, at least {needed} expected");
                }
            }

            Assert.True(failures.Count == 0, string.Join("\n", failures));

            CheckFollows(stage, requirement, cast, new(MainHand: Sword), "grip-r", "hand-r", -1f);
            CheckFollows(stage, requirement, cast, new(OffHand: Kite), "shield-l", "hand-l", 1f);
            stage.Pose(PassesStage.FacingCamera);
            more?.Invoke(stage);
        });
    }

    // One pose moves the hand with its item: the shadow and the drawn figure both have to go there.
    private static void CheckFollows(
        PassesStage stage, string requirement, Func<PassesStage, PassesShadow> cast,
        PlayerEquipmentVisuals held, string socket, string hand, float outward)
    {
        string id = held.MainHand ?? held.OffHand!;
        // Turned to face the fire, so that the hand moves across it.
        stage.Pose(0f);
        PassesShadow before = Shadow(stage, held, cast);
        PassesPicture seenBefore = stage.Draw(held);

        stage.Pose(0f, hand, new Vector3(outward * Raise.X, Raise.Y, Raise.Z));
        PassesShadow after = Shadow(stage, held, cast);
        PassesPicture seenAfter = stage.Draw(held);

        Vector3 there = stage.ToWorld(stage.Socket(socket).ExtractTranslation());
        float reach = ReachRigUnits * PassesStage.Scale;
        Assert.True(
            before.CountNear(there, reach) == 0 && after.CountNear(there, reach) > 0,
            $"{requirement}: the shadow of {id} does not follow its hand ({before.CountNear(there, reach)} texels at the raised place before the move, {after.CountNear(there, reach)} after)");
        float distance = seenAfter.Added(seenBefore).DistanceTo(stage.ToPixels(stage.Socket(socket).ExtractTranslation()));
        Assert.True(
            distance <= ReachRigUnits * 40f,
            $"{requirement}: the drawn {id} is {distance:F1} px from the raised hand, so shadow and figure do not move together");
    }

    private static PassesShadow Shadow(PassesStage stage, PlayerEquipmentVisuals worn, Func<PassesStage, PassesShadow> cast)
    {
        stage.Draw(worn);
        return cast(stage);
    }
}

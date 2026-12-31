using Dream.Client.Presentation;
using Dream.Rendering.Actors;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

/// <summary>The see-through silhouette of the new figure behind walls (spec 2.3).</summary>
[Collection(Dream.Tests.RenderThreadAffinityCollection.Name)]
public sealed class PassesSilhouetteTests
{
    // Chosen: a player reads an outline when at least half of the body is in it.
    private const float MinBodyShare = .5f;

    // Chosen: a block of 3 x 3 pixels, the smallest thing a player sees.
    private const int MinGearPixels = 9;

    // Chosen: the wall stands 3 units in front of the figure, clear of everything it holds.
    private const float WallBeforeFigure = 3f;

    private const string Sword = "held.weapon.sword";
    private const string Kite = "held.shield.kite";
    private const string Wisp = "worn.companion.ember-wisp";

    [AcceptanceFact("R071")]
    public void Silhouette_ShowsBodyAndGearThroughAWall_AndLeavesTheWallsDepth()
    {
        PassesStage.RequireItems("R071", Sword, Kite, Wisp);

        PassesStage.Run(stage =>
        {
            stage.AsStandIns(Kite, Wisp);
            Vector3 wallPoint = PassesStage.Focus + (Vector3.Normalize(IsometricView.FocusToCamera) * WallBeforeFigure);
            float wall = PassesProjection.ToDepth(wallPoint, stage.View * stage.Projection);

            PassesPicture open = stage.Draw();
            PassesPicture nothing = EmptyWall(wall);

            PassesPicture hidden = stage.Draw(default, silhouette: false, wall);
            Assert.True(
                hidden.Recoloured(nothing).Count == 0,
                $"R071: without the silhouette {hidden.Recoloured(nothing).Count} pixels show through the wall, expected none");

            PassesPicture bare = stage.Draw(default, silhouette: true, wall);
            PassesMask body = open.Covered();
            PassesMask bodyMark = bare.Recoloured(nothing);
            float share = body.Count == 0 ? 0f : (float)bodyMark.And(body).Count / body.Count;
            Assert.True(share >= MinBodyShare, $"R071: {share:P0} of the body shows behind the wall, at least {MinBodyShare:P0} expected");
            CheckDepth(bare, wall, "the bare body");

            List<string> failures = [];
            foreach (PlayerEquipmentVisuals gear in new PlayerEquipmentVisuals[]
                     { new(MainHand: Sword), new(OffHand: Kite), new(Companion: Wisp) })
            {
                string id = gear.MainHand ?? gear.OffHand ?? gear.Companion!;
                PassesPicture marked = stage.Draw(gear, silhouette: true, wall);
                CheckDepth(marked, wall, id);
                // Pixels the item covers outside the body in the open, and marked behind the wall.
                int beyond = marked.Recoloured(nothing).Without(bodyMark).Without(body).Count;
                if (beyond < MinGearPixels)
                {
                    failures.Add($"R071: {id} adds {beyond} pixels to the silhouette beyond the body, at least {MinGearPixels} expected");
                }
            }

            Assert.True(failures.Count == 0, string.Join("\n", failures));
        });
    }

    // What the stage clears to, with nothing drawn on it.
    private static PassesPicture EmptyWall(float depth)
    {
        float[] colour = new float[PassesStage.Width * PassesStage.Height * 4];
        Array.Fill(colour, PassesStage.WallGrey);
        float[] depths = new float[PassesStage.Width * PassesStage.Height];
        Array.Fill(depths, depth);
        return new PassesPicture(PassesStage.Width, PassesStage.Height, colour, depths);
    }

    private static void CheckDepth(PassesPicture picture, float wall, string what)
    {
        int changed = picture.Depth.Count(depth => MathF.Abs(depth - wall) > PassesPicture.DepthStep);
        Assert.True(changed == 0, $"R071: the silhouette of {what} changed the wall's depth at {changed} pixels");
    }
}

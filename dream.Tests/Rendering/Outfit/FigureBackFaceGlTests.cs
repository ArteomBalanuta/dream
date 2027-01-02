using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Lighting;
using Dream.Rendering.Models;
using Dream.Rendering.Outfit;
using Dream.Tests.Support;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

// Stand-ins are drawn from both sides, and a back face carries the normal of its front. Seen from behind it must not
// light up at the edge as if it were seen edge on.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class FigureBackFaceGlTests
{
    // An open sheet that faces +Z, seen level at this angle to its normal, and from the same angle behind it. Without
    // sun and moon only the edge terms depend on the side: the highlights are gone, and a level eye mirrors the same
    // height of the sky from both.
    private static readonly Vector3 InFront = new(.6f, 0f, .8f);
    private static readonly Vector3 Behind = new(.6f, 0f, -.8f);

    [GlTheory]
    [InlineData((byte)255)] // metal
    [InlineData((byte)0)]
    public void ABackFace_GetsNoMoreEdgeLightThanItsFront(byte metal) => ActorGlRig.Run(rig =>
    {
        using FrameLightingBuffer buffer = new();
        FrameLighting lighting = FrameLighting.ReferenceNoon;
        lighting.SunDirection.W = 0f;
        lighting.MoonDirection.W = 0f;
        buffer.Upload(in lighting, Vector3.Zero, Matrix4.Identity);
        buffer.BindWorld();
        using ActorMesh sheet = Sheet(metal);

        // Mirrored on the screen, the same sheet shows its back.
        (int R, int G, int B) front = Draw(rig, sheet, Matrix4.Identity, InFront);
        (int R, int G, int B) back = Draw(rig, sheet, Matrix4.CreateScale(-1f, 1f, 1f), Behind);

        Assert.True(front.R + front.G + front.B > 20, $"the front is not drawn: {front}");
        Assert.True(
            back.R <= front.R + 1 && back.G <= front.G + 1 && back.B <= front.B + 1,
            $"the back {back} is brighter than the front {front}");
        Assert.Equal(ErrorCode.NoError, GL.GetError());
    });

    private static (int R, int G, int B) Draw(ActorGlRig rig, ActorMesh sheet, Matrix4 projection, Vector3 toEye)
    {
        rig.Clear(1f);
        GL.DepthFunc(DepthFunction.Less);
        using ActorPass pass = new();
        pass.Begin(rig.Shader, Matrix4.Identity, projection, toEye * 1000f, [Matrix4.Identity], silhouette: false);
        sheet.Draw(Matrix4.Identity, BodyRegions.None, EquipmentTint.Neutral, Vector3.Zero, Vector3.Zero, Vector3.UnitZ);
        pass.End();
        return rig.Pixel(32);
    }

    // As a stand-in: nothing is culled.
    private static ActorMesh Sheet(byte metal)
    {
        AnimatedModelData.Vertex[] vertices =
        [
            .. new[] { new Vector2(-1f, -1f), new Vector2(1f, -1f), new Vector2(1f, 1f), new Vector2(-1f, 1f) }
                .Select(corner => new AnimatedModelData.Vertex
                {
                    Position = new Vector3(corner.X, corner.Y, 0f),
                    Normal = Vector3.UnitZ,
                    Weights = new Vector4(1f, 0f, 0f, 0f),
                }),
        ];
        return new ActorMesh(
            vertices, [0, 1, 2, 0, 2, 3], [], ActorGlRig.Solid(96, 96, 96), ActorGlRig.Solid(255, 90, metal), glow: null,
            skinned: false, cullBack: false);
    }
}

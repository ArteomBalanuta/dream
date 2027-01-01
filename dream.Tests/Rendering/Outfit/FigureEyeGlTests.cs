using System.Diagnostics;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Equipment;
using Dream.Rendering.Outfit;
using Dream.Tests.Support;
using Dream.Tests.Support.Figure;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

// The shipped body, cuirass and sword at rest, drawn through FigureRenderer with the shipped actor shader
// under the noon of ActorGlRig, which has no clouds, fog, mist or shadows: of the place on the map only the
// eye can change a pixel.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class FigureEyeGlTests
{
    private const int Size = 256;
    private static readonly Vector3 EyeOffset = new(2f, 2.4f, 2f);
    private static readonly Vector3 Target = new(0f, .6f, 0f);
    private static readonly Matrix4 Projection = Matrix4.CreateOrthographic(1.6f, 1.6f, .1f, 10f);

    // Each more than 30 units away. At other places a few pixels on the edges of triangles flip.
    private static readonly Vector3[] FarPlaces = [new(32f, 0f, -48f), new(-32f, 0f, 32f), new(-24f, 2f, 40f)];

    [GlFact]
    public void A_Figure_Looks_The_Same_Wherever_It_Stands() => Run(stage =>
    {
        byte[] home = stage.Picture(Vector3.Zero, EyeOffset);
        List<string> faults = [];
        foreach (Vector3 place in FarPlaces)
        {
            byte[] there = stage.Picture(place, place + EyeOffset);
            int[] differences = [.. home.Select((value, i) => Math.Abs(value - there[i])).Where(d => d > 2)];
            if (differences.Length > 0)
            {
                faults.Add($"{place}: {differences.Length} channels differ by more than 2, by {differences.Max()} at most");
            }
        }

        Assert.True(faults.Count == 0, string.Join("; ", faults));
    });

    // The view stays, so only the shading can tell the two pictures apart.
    [GlFact]
    public void The_Steel_Follows_The_Eye_Alone() => Run(stage =>
    {
        byte[] front = stage.Picture(Vector3.Zero, EyeOffset);
        byte[] side = stage.Picture(Vector3.Zero, new Vector3(-EyeOffset.X, EyeOffset.Y, EyeOffset.Z));
        bool[] steel = stage.Steel();

        int pixels = steel.Count(isSteel => isSteel);
        int changed = Enumerable.Range(0, steel.Length)
            .Count(i => steel[i] && Enumerable.Range(0, 3).Any(c => Math.Abs(front[(i * 4) + c] - side[(i * 4) + c]) > 2));

        Assert.True(pixels > 500, $"{pixels} steel pixels");
        Assert.True(changed > pixels / 2, $"{changed} of {pixels} steel pixels differ");
    });

    private static void Run(Action<Stage> test) => ActorGlRig.Run(rig =>
    {
        int colour = GL.GenTexture(), depth = GL.GenRenderbuffer(), target = GL.GenFramebuffer();
        GL.BindTexture(TextureTarget.Texture2D, colour);
        GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba8, Size, Size, 0, PixelFormat.Rgba, PixelType.UnsignedByte, IntPtr.Zero);
        GL.BindTexture(TextureTarget.Texture2D, 0);
        GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, depth);
        GL.RenderbufferStorage(RenderbufferTarget.Renderbuffer, RenderbufferStorage.DepthComponent32f, Size, Size);
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, target);
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, colour, 0);
        GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, depth);
        GL.Viewport(0, 0, Size, Size);

        StandInActorPoses poses = new();
        using (FigureRenderer renderer = new(EquipmentCatalog.Shipped, poses, Assert.Fail))
        using (Shader mask = FigureEyeSteelMask.Load())
        {
            test(new Stage(rig, renderer, poses, mask));
        }

        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        GL.DeleteFramebuffer(target);
        GL.DeleteRenderbuffer(depth);
        GL.DeleteTexture(colour);
    });

    private sealed class Stage(ActorGlRig rig, FigureRenderer renderer, StandInActorPoses poses, Shader mask)
    {
        private const int Draws = 3;

        private static readonly FigureRequest Request = FigureStage.Request(
            FigureStage.Actor, new PlayerEquipmentVisuals(MainHand: FigureStage.Sword, Body: FigureStage.Cuirass), owner: -1);

        // The figure at a place, looked at from there, and shaded from the eye.
        public byte[] Picture(Vector3 place, Vector3 eye) => Draw(rig.Shader, place, eye);

        // The steel of the figure at the origin.
        public bool[] Steel()
        {
            byte[] drawn = Draw(mask, Vector3.Zero, EyeOffset);
            return [.. Enumerable.Range(0, Size * Size).Select(i => drawn[i * 4] > 250)];
        }

        private byte[] Draw(Shader shader, Vector3 place, Vector3 eye)
        {
            Matrix4 view = Matrix4.LookAt(place + EyeOffset, place + Target, Vector3.UnitY);
            poses.Advance(FigureStage.Actor);
            FigureStage.Pose(poses.Solved(FigureStage.Actor), Vector3.Zero, Matrix4.CreateScale(.45f) * Matrix4.CreateTranslation(place));
            Stopwatch clock = Stopwatch.StartNew();
            while (true)
            {
                renderer.BeginFrame();
                rig.Clear(1f);
                GL.Enable(EnableCap.DepthTest);
                GL.DepthFunc(DepthFunction.Less);
                Assert.True(renderer.Draw(shader, in view, in Projection, eye, in Request));
                if (renderer.LastDrawCalls == Draws && ModelAssets.PendingCount == 0)
                {
                    break;
                }

                Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"{renderer.LastDrawCalls} draws, not {Draws}");
                ModelAssets.PumpUploads(4);
                Thread.Sleep(1);
            }

            byte[] pixels = new byte[Size * Size * 4];
            GL.ReadPixels(0, 0, Size, Size, PixelFormat.Rgba, PixelType.UnsignedByte, pixels);
            return pixels;
        }
    }
}

using Dream.Assets;
using Dream.Rendering.Actors;
using Dream.Rendering.Core;
using Dream.Rendering.Drops;
using Dream.Rendering.Models;
using Dream.Tests.Rendering.Outfit;
using Dream.Tests.Support;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Core;

// Shipped drops, drawn as the ground drop renderer draws them: the actor program, culling off. A marked drop is an
// actor asset and is shaded by its surface map in its own colours; an unmarked one is not touched by that.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class MarkedDropGlTests
{
    private const int Size = 128;

    private static readonly Vector3 Eye = new(.6f, 1.2f, .9f);
    private static readonly Matrix4 View = Matrix4.LookAt(Eye, Vector3.Zero, Vector3.UnitY);
    private static readonly Matrix4 Projection = Matrix4.CreateOrthographic(1.1f, 1.1f, .1f, 10f);

    [GlTheory]
    [InlineData("held.weapon.sword.drop.glb")]
    [InlineData("worn.body.plate-cuirass.drop.glb")]
    public void AMarkedDrop_ReadsItsSurfaceMap(string file) => Run(rig =>
    {
        string path = AssetPaths.Animation(Path.Combine("equipment", file));
        AnimatedModelData shipped = AnimatedModelData.Load(path), blanked = AnimatedModelData.Load(path);
        Assert.All(shipped.Materials, material => Assert.True(material.SurfaceTexture is not null, $"{file} has no surface map"));
        // Fully rough and without metal or trim, everywhere: whatever the shipped map says otherwise shows as a change.
        foreach (AnimatedModelMaterialData material in blanked.Materials)
        {
            material.SurfaceTexture = ActorGlRig.Solid(255, 255, 0);
        }

        using AnimatedModel drop = new(shipped);
        using AnimatedModel other = new(blanked);

        byte[] picture = Draw(rig, drop);
        byte[] without = Draw(rig, other);

        int drawn = Drawn(picture);
        Assert.True(drawn > 200, $"{file} covers {drawn} pixels");
        int changed = Differing(picture, without);
        Assert.True(changed > drawn / 10, $"{file} does not read its surface map: {changed} of {drawn} pixels differ");

        // The tint a dressed figure leaves in the shared program does not reach the drop.
        rig.Shader.Use();
        rig.Shader.SetVector3("uItemTintPrimary", new Vector3(.2f, 2.5f, .2f));
        rig.Shader.SetVector3("uItemTintAccent", new Vector3(.2f, 2.5f, .2f));
        Assert.Equal(0, Differing(picture, Draw(rig, drop)));
        Assert.Equal(Vector3.One, rig.Uniform("uItemTintPrimary"));
        Assert.Equal(Vector3.One, rig.Uniform("uItemTintAccent"));
        Assert.Equal(ErrorCode.NoError, GL.GetError());
    });

    [GlFact]
    public void AnUnmarkedDrop_KeepsItsPixels() => Run(rig =>
    {
        AnimatedModel[] unmarked = [.. GroundDropCatalog.FileStems.Select((_, i) => new AnimatedModel(GroundDropCatalog.ModelPath((GroundDropModel)i)))];
        try
        {
            // Before any marked asset exists in this context.
            byte[][] alone = [.. unmarked.Select(model => Draw(rig, model))];
            using AnimatedModel marked = new(AssetPaths.Animation(Path.Combine("equipment", "held.weapon.sword.drop.glb")));

            for (int i = 0; i < unmarked.Length; i++)
            {
                string stem = GroundDropCatalog.FileStems[i];
                Assert.True(Drawn(alone[i]) > 20, $"{stem} shows nowhere");
                Draw(rig, marked);
                int changed = Differing(alone[i], Draw(rig, unmarked[i]));
                Assert.True(changed == 0, $"{stem}: {changed} pixels differ after a marked drop");
            }

            Assert.Equal(ErrorCode.NoError, GL.GetError());
        }
        finally
        {
            foreach (AnimatedModel model in unmarked)
            {
                model.Dispose();
            }
        }
    });

    private static byte[] Draw(ActorGlRig rig, AnimatedModel model)
    {
        rig.Clear(1f);
        GL.DepthFunc(DepthFunction.Less);
        NpcModelRenderer.ZeroTint(rig.Shader);
        model.BeginRender(rig.Shader, View, Projection, enableCulling: false);
        try
        {
            model.RenderPrepared(rig.Shader, Matrix4.Identity);
        }
        finally
        {
            model.EndRender();
        }

        byte[] pixels = new byte[Size * Size * 4];
        GL.ReadPixels(0, 0, Size, Size, PixelFormat.Rgba, PixelType.UnsignedByte, pixels);
        return pixels;
    }

    private static int Drawn(byte[] picture) =>
        Enumerable.Range(0, Size * Size).Count(i => picture[i * 4] != 0 || picture[(i * 4) + 1] != 0 || picture[(i * 4) + 2] != 0);

    private static int Differing(byte[] a, byte[] b) => Enumerable.Range(0, Size * Size)
        .Count(i => a[i * 4] != b[i * 4] || a[(i * 4) + 1] != b[(i * 4) + 1] || a[(i * 4) + 2] != b[(i * 4) + 2]);

    private static void Run(Action<ActorGlRig> test) => ActorGlRig.Run(rig =>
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

        try
        {
            test(rig);
        }
        finally
        {
            ModelAssets.DisposeAll();
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
            GL.DeleteFramebuffer(target);
            GL.DeleteRenderbuffer(depth);
            GL.DeleteTexture(colour);
        }
    });
}

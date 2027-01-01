using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Lighting;
using Dream.Rendering.Mist;
using Dream.Rendering.Models;
using Dream.Rendering.Outfit;
using Dream.Rendering.Shadows;
using Dream.Tests.Integration;
using Dream.Tests.Support;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

// ActorPass and ActorMesh on made-up meshes, drawn with the shipped actor shader into the hidden 64 x 64
// window. View and projection are the identity, so positions are clip coordinates.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class ActorMeshGlTests
{
    private static readonly string[] Columns = ["chest", "belly", "hips", "neck", "face", "scalp"];
    private static readonly Matrix4[] OneJoint = [Matrix4.Identity];

    [GlFact]
    public void A_Mesh_Is_Drawn_Where_It_Is() => ActorGlRig.Run(rig =>
    {
        using ActorMesh mesh = ActorGlRig.Mesh([(-1f, 0f)], []);

        rig.Draw(mesh);

        Assert.True(rig.Drawn(16));
        Assert.False(rig.Drawn(48));
        Assert.Equal(new Vector3(-1f, -1f, 0f), mesh.Min);
        Assert.Equal(new Vector3(0f, 1f, 0f), mesh.Max);
        Assert.Equal(ErrorCode.NoError, GL.GetError());
    });

    [GlFact]
    public void A_Skinned_Mesh_Follows_The_Palette() => ActorGlRig.Run(rig =>
    {
        using ActorMesh mesh = ActorGlRig.Mesh([(-1f, 0f)], [], skinned: true);

        rig.Draw(mesh, palette: [Matrix4.CreateTranslation(1f, 0f, 0f)]);

        Assert.False(rig.Drawn(16));
        Assert.True(rig.Drawn(48));
    });

    [GlFact]
    public void A_Hidden_Region_Leaves_A_Hole() => ActorGlRig.Run(rig =>
    {
        using ActorMesh mesh = ActorGlRig.Mesh([(-1f, 0f), (0f, 1f)], ["chest", "belly"]);

        rig.Draw(mesh, BodyRegions.Chest);
        Assert.False(rig.Drawn(16));
        Assert.True(rig.Drawn(48));

        rig.Draw(mesh, BodyRegions.Belly | BodyRegions.HandL);
        Assert.True(rig.Drawn(16));
        Assert.False(rig.Drawn(48));

        rig.Draw(mesh);
        Assert.True(rig.Drawn(16));
        Assert.True(rig.Drawn(48));

        rig.Draw(mesh, BodyRegions.Chest | BodyRegions.Belly);
        Assert.False(rig.Drawn(16));
        Assert.False(rig.Drawn(48));
        Assert.Equal(ErrorCode.NoError, GL.GetError());
    });

    // Six regions give 64 outfits, twice the 32 index buffers a mesh keeps.
    [GlFact]
    public void Every_Mask_Stays_Right_When_Old_Index_Buffers_Are_Given_Up() => ActorGlRig.Run(rig =>
    {
        (float, float)[] spans = [.. Enumerable.Range(0, 6).Select(i => (-1f + i / 3f, -1f + (i + 1) / 3f))];
        int others = ActorGlRig.LiveBuffers();
        using ActorMesh mesh = ActorGlRig.Mesh(spans, Columns);

        int buffers = 0;
        for (int round = 0; round < 3; round++)
        {
            for (int combination = 0; combination < 64; combination++)
            {
                BodyRegions hidden = BodyRegions.None;
                for (int column = 0; column < 6; column++)
                {
                    Assert.True(HumanJoints.TryParseRegion(Columns[column], out BodyRegions region));
                    hidden |= (combination & (1 << column)) != 0 ? region : BodyRegions.None;
                }

                rig.Draw(mesh, hidden);

                for (int column = 0; column < 6; column++)
                {
                    bool expected = (combination & (1 << column)) == 0;
                    int x = (int)((column + 0.5f) * 64f / 6f);
                    Assert.True(rig.Drawn(x) == expected, $"mask {combination}, column {column}, round {round}");
                }
            }

            int live = ActorGlRig.LiveBuffers();
            Assert.True(round == 0 || live == buffers, $"index buffers grow: {buffers} then {live}");
            buffers = live;
        }

        Assert.True(buffers - others <= 34, $"{buffers - others} buffers for one mesh");
        Assert.Equal(ErrorCode.NoError, GL.GetError());
    });

    [GlFact]
    public void The_Depth_Pass_Writes_Depth_And_Skips_Hidden_Regions() => ActorGlRig.Run(rig =>
    {
        using ActorMesh mesh = ActorGlRig.Mesh([(-1f, 0f), (0f, 1f)], ["chest", "belly"]);
        rig.Clear(1f);

        using ActorPass pass = new();
        pass.BeginDepth(rig.DepthShader, OneJoint);
        mesh.DrawDepth(Matrix4.Identity, BodyRegions.Belly);
        pass.End();

        Assert.True(rig.DepthAt(16) < 0.9f);
        Assert.Equal(1f, rig.DepthAt(48));
        Assert.Equal(ErrorCode.NoError, GL.GetError());
    });

    [GlFact]
    public void The_Silhouette_Shows_Only_What_The_World_Hides() => ActorGlRig.Run(rig =>
    {
        using ActorMesh mesh = ActorGlRig.Mesh([(-1f, 0f)], []);

        rig.Draw(mesh, silhouette: true, depth: 1f);
        Assert.False(rig.Drawn(16));

        rig.Draw(mesh, silhouette: true, depth: 0f);
        Assert.True(rig.Drawn(16));
        Assert.Equal(0f, rig.DepthAt(16));
        Assert.True(rig.Pixel(16).B > rig.Pixel(16).R, "the silhouette is not tinted blue");
    });

    [GlTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_Visible_Pass_Restores_What_It_Found(bool silhouette) => ActorGlRig.Run(rig =>
    {
        using ActorMesh mesh = ActorGlRig.Mesh([(-1f, 0f)], [], glow: true, cullBack: !silhouette);
        GlState before = GlState.Disturb(rig);

        using ActorPass pass = new();
        pass.Begin(rig.Shader, Matrix4.Identity, Matrix4.Identity, Vector3.UnitZ, OneJoint, silhouette);
        mesh.Draw(Matrix4.Identity, BodyRegions.None, EquipmentTint.Neutral, new Vector3(0.9f), new Vector3(0.5f), Vector3.UnitZ);
        pass.End();

        Assert.Equal(before, GlState.Read());
        Assert.Equal(Vector3.Zero, rig.Uniform("uActorTintOffset"));
        Assert.Equal(Vector3.Zero, rig.Uniform("uActorRim"));
        Assert.Equal(ErrorCode.NoError, GL.GetError());
    });

    [GlTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_Visible_Pass_Writes_The_Eye(bool silhouette) => ActorGlRig.Run(rig =>
    {
        Vector3 eye = new(1f, 2f, 3f);
        using ActorPass pass = new();

        pass.Begin(rig.Shader, Matrix4.Identity, Matrix4.Identity, eye, OneJoint, silhouette);
        Vector3 written = rig.Uniform("uEquipEye");
        pass.End();

        Assert.Equal(eye, written);
        Assert.Equal(ErrorCode.NoError, GL.GetError());
    });

    [GlFact]
    public void The_Depth_Pass_Restores_What_It_Found() => ActorGlRig.Run(rig =>
    {
        using ActorMesh mesh = ActorGlRig.Mesh([(-1f, 0f)], []);
        GlState before = GlState.Disturb(rig);

        using ActorPass pass = new();
        pass.BeginDepth(rig.DepthShader, OneJoint);
        mesh.DrawDepth(Matrix4.Identity, BodyRegions.None);
        pass.End();

        Assert.Equal(before, GlState.Read());
    });

    // The glow goes through the program's cached setter, so the next draw without one is dark again.
    [GlFact]
    public void A_Glow_Does_Not_Stay_For_The_Next_Mesh() => ActorGlRig.Run(rig =>
    {
        using ActorMesh glowing = ActorGlRig.Mesh([(-1f, 0f)], [], glow: true);
        using ActorMesh plain = ActorGlRig.Mesh([(-1f, 0f)], []);

        rig.Draw(plain);
        int dark = rig.Pixel(16).R;
        rig.Draw(glowing);
        int lit = rig.Pixel(16).R;
        rig.Draw(plain);

        Assert.True(lit > dark + 40, $"glow {lit}, without {dark}");
        Assert.Equal(dark, rig.Pixel(16).R);
    });

    // The glow is uploaded after the other two textures, so its refusal is the failure that leaves most behind.
    [GlFact]
    public void A_Failed_Upload_Leaves_No_Object_Behind() => ActorGlRig.Run(rig =>
    {
        (int Buffers, int Arrays, int Textures) before = ActorGlRig.LiveObjects();

        Assert.ThrowsAny<ArgumentException>(() => ActorGlRig.Mesh([(-1f, 0f)], [], brokenGlow: true));
        Assert.ThrowsAny<ArgumentException>(() => ActorGlRig.Mesh([(-1f, 0f)], ["chest"], regionOverrun: true));

        Assert.Equal(before, ActorGlRig.LiveObjects());
    });

    [GlFact]
    public void Dispose_Frees_Everything_Once() => ActorGlRig.Run(rig =>
    {
        (int Buffers, int Arrays, int Textures) before = ActorGlRig.LiveObjects();
        ActorMesh mesh = ActorGlRig.Mesh([(-1f, 0f), (0f, 1f)], ["chest", "belly"], glow: true);
        rig.Draw(mesh, BodyRegions.Chest);
        Assert.NotEqual(before, ActorGlRig.LiveObjects());

        mesh.Dispose();
        mesh.Dispose();

        Assert.Equal(before, ActorGlRig.LiveObjects());
        rig.Draw(mesh);
        Assert.False(rig.Drawn(48));
        Assert.Equal(ErrorCode.NoError, GL.GetError());
    });

    private readonly record struct GlState(
        bool DepthTest, bool Cull, int CullMode, int DepthFunc, bool DepthMask,
        int Program, int VertexArray, int ActiveTexture, int Unit0, int Unit3, int Unit4)
    {
        public static GlState Disturb(ActorGlRig rig)
        {
            GL.Disable(EnableCap.DepthTest);
            GL.Enable(EnableCap.CullFace);
            GL.CullFace(TriangleFace.Front);
            GL.DepthFunc(DepthFunction.Lequal);
            GL.DepthMask(false);
            foreach (int unit in new[] { 0, 3, 4 })
            {
                GL.ActiveTexture(TextureUnit.Texture0 + unit);
                GL.BindTexture(TextureTarget.Texture2D, rig.SpareTexture);
            }

            GL.ActiveTexture(TextureUnit.Texture2);
            GL.UseProgram(rig.DepthShader.Handle);
            GL.BindVertexArray(rig.SpareVertexArray);
            return Read();
        }

        public static GlState Read()
        {
            int active = GL.GetInteger(GetPName.ActiveTexture);
            int[] bound = new int[3];
            int[] units = [0, 3, 4];
            for (int i = 0; i < units.Length; i++)
            {
                GL.ActiveTexture(TextureUnit.Texture0 + units[i]);
                bound[i] = GL.GetInteger(GetPName.TextureBinding2D);
            }

            GL.ActiveTexture((TextureUnit)active);
            return new GlState(
                GL.IsEnabled(EnableCap.DepthTest), GL.IsEnabled(EnableCap.CullFace), GL.GetInteger(GetPName.CullFaceMode),
                GL.GetInteger(GetPName.DepthFunc), GL.GetBoolean(GetPName.DepthWritemask),
                GL.GetInteger(GetPName.CurrentProgram), GL.GetInteger(GetPName.VertexArrayBinding), active,
                bound[0], bound[1], bound[2]);
        }
    }
}

public sealed class GlTheoryAttribute : TheoryAttribute
{
    public GlTheoryAttribute()
    {
        if (GlFactAttribute.IsDisabled)
        {
            Skip = $"GL test; {GlFactAttribute.EnvironmentVariable}=0 skips tests that need a hidden OpenGL context.";
        }
    }
}

// The shipped actor and shadow programs with the lighting blocks of a noon frame.
internal sealed class ActorGlRig
{
    private const int ProbedNames = 512;

    private ActorGlRig(Shader shader, Shader depth)
    {
        Shader = shader;
        DepthShader = depth;
    }

    public Shader Shader { get; }

    public Shader DepthShader { get; }

    public int SpareTexture { get; private set; }

    public int SpareVertexArray { get; private set; }

    public static void Run(Action<ActorGlRig> test)
    {
        string shaders = Path.Combine(RepoRoot.Find(), "dream", "shaders");
        HiddenGlContext.Run(() =>
        {
            using Shader shader = new(Path.Combine(shaders, "cubeVertex.glsl"), Path.Combine(shaders, "enemyFragment.glsl"));
            using Shader depth = new(Path.Combine(shaders, "cubeVertex.glsl"), Path.Combine(shaders, "depthFragment.glsl"));
            using FrameLightingBuffer lighting = new();
            using LightListBuffer lights = new();
            using BoundaryMistBuffer mist = new();
            using FireShadowListBuffer fires = new();
            lighting.Upload(FrameLighting.ReferenceNoon, Vector3.Zero, Matrix4.Identity);
            lighting.BindWorld();
            // No lights, mist or fire shadows. A new buffer holds whatever the driver left in that memory.
            LightList noLights = default;
            lights.Upload(in noLights, Matrix4.Identity);
            mist.Upload(default, Vector3.Zero);
            FireShadowList noFires = default;
            fires.Upload(in noFires);
            shader.Use();
            shader.SetInt(ShadowSettings.SunMapUniform, ShadowSettings.SunTextureUnit);
            shader.SetInt(ShadowSettings.AtlasUniform, ShadowSettings.AtlasTextureUnit);
            // The pass of a shadow view leaves view and projection to its caller.
            depth.Use();
            depth.SetMatrix4("view", Matrix4.Identity);
            depth.SetMatrix4("projection", Matrix4.Identity);

            ActorGlRig rig = new(shader, depth)
            {
                SpareTexture = TextureDecoder.UploadTexture2D(Solid(255, 0, 0), generateMipmaps: false),
                SpareVertexArray = GL.GenVertexArray(),
            };
            GL.Viewport(0, 0, 64, 64);
            test(rig);
            GL.DeleteTexture(rig.SpareTexture);
            GL.DeleteVertexArray(rig.SpareVertexArray);
        });
    }

    // One full-height quad per span, facing the camera; with names, one region for each quad.
    public static ActorMesh Mesh(
        (float Left, float Right)[] spans, string[] names, bool skinned = false, bool glow = false, bool cullBack = true,
        bool brokenGlow = false, bool regionOverrun = false)
    {
        List<AnimatedModelData.Vertex> vertices = [];
        List<int> indices = [];
        foreach ((float left, float right) in spans)
        {
            int first = vertices.Count;
            foreach ((float x, float y) in new[] { (left, -1f), (right, -1f), (right, 1f), (left, 1f) })
            {
                vertices.Add(new AnimatedModelData.Vertex
                {
                    Position = new Vector3(x, y, 0f),
                    Normal = Vector3.UnitZ,
                    Weights = new Vector4(1f, 0f, 0f, 0f),
                });
            }

            indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }

        (string, int, int)[] regions = [.. names.Select((name, i) => (name, i * 6, regionOverrun ? 600 : 6))];
        DecodedTexture? glowMap = brokenGlow ? new DecodedTexture(4, 4, new byte[3]) : glow ? Solid(255, 255, 255) : null;
        return new ActorMesh([.. vertices], [.. indices], regions, Solid(96, 96, 96), Solid(255, 200, 0), glowMap, skinned, cullBack);
    }

    public static DecodedTexture Solid(byte r, byte g, byte b)
    {
        byte[] pixels = new byte[4 * 4 * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (r, g, b, 255);
        }

        return new DecodedTexture(4, 4, pixels);
    }

    public static (int Buffers, int Arrays, int Textures) LiveObjects()
    {
        int buffers = 0, arrays = 0, textures = 0;
        for (int name = 1; name <= ProbedNames; name++)
        {
            buffers += GL.IsBuffer(name) ? 1 : 0;
            arrays += GL.IsVertexArray(name) ? 1 : 0;
            textures += GL.IsTexture(name) ? 1 : 0;
        }

        return (buffers, arrays, textures);
    }

    public static int LiveBuffers() => LiveObjects().Buffers;

    public void Clear(float depth)
    {
        GL.DepthMask(true);
        GL.ClearDepth(depth);
        GL.ClearColor(0f, 0f, 0f, 1f);
        GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
    }

    public void Draw(ActorMesh mesh, BodyRegions hidden = BodyRegions.None, Matrix4[]? palette = null, bool silhouette = false, float depth = 1f)
    {
        Clear(depth);
        GL.DepthFunc(DepthFunction.Less);
        using ActorPass pass = new();
        pass.Begin(Shader, Matrix4.Identity, Matrix4.Identity, Vector3.UnitZ, palette ?? [Matrix4.Identity], silhouette);
        mesh.Draw(Matrix4.Identity, hidden, EquipmentTint.Neutral, Vector3.Zero, Vector3.Zero, Vector3.UnitZ);
        pass.End();
    }

    public (int R, int G, int B) Pixel(int x)
    {
        byte[] pixel = new byte[4];
        GL.ReadPixels(x, 32, 1, 1, PixelFormat.Rgba, PixelType.UnsignedByte, pixel);
        return (pixel[0], pixel[1], pixel[2]);
    }

    public bool Drawn(int x) => Pixel(x) != (0, 0, 0);

    public float DepthAt(int x)
    {
        float depth = 0f;
        GL.ReadPixels(x, 32, 1, 1, PixelFormat.DepthComponent, PixelType.Float, ref depth);
        return depth;
    }

    public Vector3 Uniform(string name)
    {
        float[] values = new float[4];
        GL.GetUniform(Shader.Handle, GL.GetUniformLocation(Shader.Handle, name), values);
        return new Vector3(values[0], values[1], values[2]);
    }
}

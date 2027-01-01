using System.Text.Json;
using Dream.Rendering.Core;
using Dream.Rendering.Lighting;
using Dream.Rendering.Mist;
using Dream.Rendering.Shadows;
using Dream.Tests.Integration;
using Dream.Tests.Support;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Core;

// The points of tools/ui-assets/contracts/actor_look_samples.json, shaded by Python's actor_look.shade, drawn with the
// shipped actor program and then the shipped resolve pass, which together are what the screen shows.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class ActorLookSampleGlTests
{
    private const int Tolerance = 2;

    // Half the width in world units of the triangle drawn around a point; the one pixel's centre is the point.
    private const float Reach = 0.002f;

    [GlFact]
    public void The_Shipped_Program_Draws_Every_Sample_As_Python_Shades_It()
    {
        string root = RepoRoot.Find();
        string shaders = Path.Combine(root, "dream", "shaders");
        using JsonDocument table = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(root, "tools", "ui-assets", "contracts", "actor_look_samples.json")));
        JsonElement lights = table.RootElement.GetProperty("lights");
        JsonElement samples = table.RootElement.GetProperty("samples");
        Assert.Equal(160, samples.GetArrayLength());

        HiddenGlContext.Run(() =>
        {
            using ActorShaderStage stage = new(1);
            using Shader actor = new(Path.Combine(shaders, "cubeVertex.glsl"), Path.Combine(shaders, "enemyFragment.glsl"));
            using Shader resolve = new(Path.Combine(shaders, "postVertex.glsl"), Path.Combine(shaders, "postResolveFragment.glsl"));
            List<string> failures = new();
            int number = 0;
            foreach (JsonElement sample in samples.EnumerateArray())
            {
                byte[] drawn = Draw(stage, actor, resolve, sample, lights.GetProperty(sample.GetProperty("light").GetString()!));
                float[] expected = Floats(sample.GetProperty("screen"));
                for (int channel = 0; channel < 3; channel++)
                {
                    int wanted = (int)MathF.Round(expected[channel] * 255f);
                    if (Math.Abs(drawn[channel] - wanted) > Tolerance)
                    {
                        failures.Add($"sample {number} ({sample.GetProperty("kind")}, {sample.GetProperty("light")}), "
                            + $"channel {channel}: drawn {drawn[channel]}, Python says {wanted}");
                        break;
                    }
                }

                number++;
            }

            Assert.Equal(ErrorCode.NoError, GL.GetError());
            Assert.True(failures.Count == 0,
                $"{failures.Count} of {number} samples differ:{Environment.NewLine}{string.Join(Environment.NewLine, failures.Take(20))}");
        });
    }

    private static byte[] Draw(ActorShaderStage stage, Shader actor, Shader resolve, JsonElement sample, JsonElement light)
    {
        Vector3 position = Vector(sample.GetProperty("position"));
        Vector3 eye = position + Vector(sample.GetProperty("view"));
        float[] rim = Floats(sample.GetProperty("rim"));
        float flash = sample.GetProperty("flash").GetSingle();

        stage.Light(light);
        stage.UseActorProgram(actor);
        actor.SetMatrix4("view", Matrix4.Identity);
        actor.SetMatrix4("projection", Matrix4.CreateTranslation(-position) * Matrix4.CreateScale(1f / Reach, 1f / Reach, 0f));
        actor.SetModelMatrix(Matrix4.Identity);
        actor.SetVector4("material.baseColorFactor", new Vector4(Vector(sample.GetProperty("albedo")), 1f));
        actor.SetVector3("uActorTintOffset", flash * new Vector3(0.9f, -0.55f, -0.55f));
        actor.SetVector4("uActorRim", new Vector4(rim[0], rim[1], rim[2], 0f));
        actor.SetVector3("uActorRimEye", eye);
        actor.SetEquipmentEye(eye);
        actor.SetVector4("uActorMaterial", new Vector4(1f, 0f, 0f, 0f));
        actor.SetVector3("uItemTintPrimary", Vector(sample.GetProperty("primary")));
        actor.SetVector3("uItemTintAccent", Vector(sample.GetProperty("accent")));
        stage.SurfaceMap(sample.GetProperty("occlusion").GetSingle(), sample.GetProperty("roughness").GetSingle(),
            sample.GetProperty("metal").GetSingle(), sample.GetProperty("trim").GetSingle());

        Vector3 normal = Vector(sample.GetProperty("normal"));
        stage.DrawPoint(position, normal, Reach);
        return stage.Resolve(resolve);
    }

    internal static float[] Floats(JsonElement array) => array.EnumerateArray().Select(x => x.GetSingle()).ToArray();

    internal static Vector3 Vector(JsonElement array)
    {
        float[] v = Floats(array);
        return new Vector3(v[0], v[1], v[2]);
    }
}

// What an actor program needs to draw outside the game: the frame's uniform blocks, a float target of size x size,
// the surface map on unit 4 and one triangle. Create, use and dispose it on the GL thread.
internal sealed class ActorShaderStage : IDisposable
{
    private readonly FrameLightingBuffer _lighting = new();
    private readonly LightListBuffer _lights = new();
    private readonly BoundaryMistBuffer _mist = new();
    private readonly FireShadowListBuffer _fires = new();
    private readonly int _size;
    private readonly int _framebuffer = GL.GenFramebuffer();
    private readonly int _screenFramebuffer = GL.GenFramebuffer();
    private readonly int _scene;
    private readonly int _screen;
    private readonly int _depth = GL.GenRenderbuffer();
    private readonly int _surface;
    private readonly int _black;
    private readonly int _vertexArray = GL.GenVertexArray();
    private readonly int _emptyVertexArray = GL.GenVertexArray();
    private readonly int _vertexBuffer = GL.GenBuffer();

    public ActorShaderStage(int size)
    {
        _size = size;
        _scene = Texture(PixelInternalFormat.Rgba16f, size, null);
        _screen = Texture(PixelInternalFormat.Rgba8, size, null);
        _surface = Texture(PixelInternalFormat.Rgba32f, 1, new[] { 1f, 1f, 0f, 0f });
        _black = Texture(PixelInternalFormat.Rgba16f, 1, new[] { 0f, 0f, 0f, 1f });

        GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, _depth);
        GL.RenderbufferStorage(RenderbufferTarget.Renderbuffer, RenderbufferStorage.DepthComponent24, size, size);
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, _scene, 0);
        GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, _depth);
        Assert.Equal(FramebufferErrorCode.FramebufferComplete, GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer));
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _screenFramebuffer);
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, _screen, 0);
        Assert.Equal(FramebufferErrorCode.FramebufferComplete, GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer));
    }

    // One light of actor_look_samples.json into the FrameLighting and LightList blocks; no fog, mist, cloud or shadow.
    public void Light(JsonElement light)
    {
        static Vector4 Directional(JsonElement row, string direction, string colour) => new(
            ActorLookSampleGlTests.Vector(row.GetProperty(direction)),
            ActorLookSampleGlTests.Vector(row.GetProperty(colour)).LengthSquared > 0f ? 1f : 0f);

        FrameLighting frame = new()
        {
            SunDirection = Directional(light, "sunDirection", "sunColour"),
            SunColor = new Vector4(ActorLookSampleGlTests.Vector(light.GetProperty("sunColour")), 0f),
            MoonDirection = Directional(light, "moonDirection", "moonColour"),
            MoonColor = new Vector4(ActorLookSampleGlTests.Vector(light.GetProperty("moonColour")), 0f),
            AmbientSky = new Vector4(ActorLookSampleGlTests.Vector(light.GetProperty("ambientSky")), 0f),
            AmbientGround = new Vector4(ActorLookSampleGlTests.Vector(light.GetProperty("ambientGround")), 0f),
            Params = new Vector4(light.GetProperty("exposure").GetSingle(), light.GetProperty("floor").GetSingle(),
                light.GetProperty("ambientScale").GetSingle(), 0f),
        };

        LightList list = default;
        foreach (JsonElement point in light.GetProperty("points").EnumerateArray())
        {
            list.PositionRadius[list.Count] = new Vector4(
                ActorLookSampleGlTests.Vector(point.GetProperty("position")), point.GetProperty("radius").GetSingle());
            list.Color[list.Count] = new Vector4(ActorLookSampleGlTests.Vector(point.GetProperty("colour")), 0f);
            list.Count++;
        }

        _lighting.Upload(in frame, Vector3.Zero, Matrix4.Identity);
        _lighting.BindWorld();
        _lights.Upload(in list, Matrix4.Identity);
        _lights.BindWorld();
        _mist.Upload(new BoundaryMistInput(64f, 64f, 0d, Enabled: false), Vector3.Zero);
        _mist.BindWorld();
        FireShadowList none = default;
        _fires.Upload(in none);
        _fires.BindWorld();
    }

    // Uses the program with the sampler units the game pins, no texture on the material and every switch off.
    public void UseActorProgram(Shader shader)
    {
        shader.Use();
        shader.SetInt("material.baseColorTexture", 0);
        shader.SetInt("material.emissiveTexture", 3);
        shader.SetInt("uSurfaceMap", 4);
        shader.SetInt("uSunShadowMap", 5);
        shader.SetInt("uFireShadowAtlas", 6);
        shader.SetBool("material.hasBaseColorTexture", false);
        shader.SetHasEmissiveTexture(false);
        shader.SetEmissiveFactor(Vector3.Zero);
        shader.SetBool("useSkinning", false);
        shader.SetBool("useInstancing", false);
        shader.SetEquipmentSurface(Vector4.Zero);
        shader.SetEquipmentDetail(Vector4.Zero);
    }

    // The one texel of the surface map: r occlusion, g roughness, b metal, a trim.
    public void SurfaceMap(float occlusion, float roughness, float metal, float trim)
    {
        GL.ActiveTexture(TextureUnit.Texture4);
        GL.BindTexture(TextureTarget.Texture2D, _surface);
        GL.TexSubImage2D(TextureTarget.Texture2D, 0, 0, 0, 1, 1, PixelFormat.Rgba, PixelType.Float,
            new[] { occlusion, roughness, metal, trim });
    }

    // Binds the float target and clears it.
    public void Begin()
    {
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);
        GL.Viewport(0, 0, _size, _size);
        GL.ClearColor(0f, 0f, 0f, 1f);
        GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
    }

    // A triangle around `position` that covers the whole target, with one normal.
    public void DrawPoint(Vector3 position, Vector3 normal, float reach)
    {
        float[] vertices =
        {
            position.X - reach, position.Y - reach, position.Z,
            position.X + (3f * reach), position.Y - reach, position.Z,
            position.X - reach, position.Y + (3f * reach), position.Z,
        };
        Begin();
        GL.Disable(EnableCap.DepthTest);
        GL.Disable(EnableCap.CullFace);
        GL.Disable(EnableCap.Blend);
        GL.BindVertexArray(_vertexArray);
        GL.BindBuffer(BufferTarget.ArrayBuffer, _vertexBuffer);
        GL.BufferData(BufferTarget.ArrayBuffer, vertices.Length * sizeof(float), vertices, BufferUsageHint.StreamDraw);
        GL.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 0, 0);
        GL.EnableVertexAttribArray(0);
        GL.VertexAttrib3(1, normal.X, normal.Y, normal.Z);
        GL.VertexAttrib2(3, 0.5f, 0.5f);
        GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
    }

    // The resolve pass over the float target, without bloom, at the shipped neutralisation: the first pixel as bytes.
    public byte[] Resolve(Shader resolve)
    {
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _screenFramebuffer);
        resolve.Use();
        resolve.SetInt("uScene", 0);
        resolve.SetInt("uBloom", 1);
        resolve.SetFloat("uBloomStrength", 0f);
        resolve.SetFloat("uShadowNeutralise", Dream.Rendering.Post.PostSettings.DefaultShadowNeutraliseStrength);
        GL.ActiveTexture(TextureUnit.Texture1);
        GL.BindTexture(TextureTarget.Texture2D, _black);
        GL.ActiveTexture(TextureUnit.Texture0);
        GL.BindTexture(TextureTarget.Texture2D, _scene);
        GL.BindVertexArray(_emptyVertexArray);
        GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
        byte[] pixel = new byte[4];
        GL.ReadPixels(0, 0, 1, 1, PixelFormat.Rgba, PixelType.UnsignedByte, pixel);
        return pixel;
    }

    // Every value of the float target.
    public float[] ReadScene()
    {
        float[] pixels = new float[_size * _size * 4];
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);
        GL.ReadPixels(0, 0, _size, _size, PixelFormat.Rgba, PixelType.Float, pixels);
        return pixels;
    }

    private static int Texture(PixelInternalFormat format, int size, float[]? texels)
    {
        int handle = GL.GenTexture();
        GL.ActiveTexture(TextureUnit.Texture0);
        GL.BindTexture(TextureTarget.Texture2D, handle);
        GL.TexImage2D(TextureTarget.Texture2D, 0, format, size, size, 0, PixelFormat.Rgba, PixelType.Float, IntPtr.Zero);
        if (texels != null)
        {
            GL.TexSubImage2D(TextureTarget.Texture2D, 0, 0, 0, size, size, PixelFormat.Rgba, PixelType.Float, texels);
        }

        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
        return handle;
    }

    public void Dispose()
    {
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        GL.DeleteFramebuffer(_framebuffer);
        GL.DeleteFramebuffer(_screenFramebuffer);
        GL.DeleteRenderbuffer(_depth);
        GL.DeleteTexture(_scene);
        GL.DeleteTexture(_screen);
        GL.DeleteTexture(_surface);
        GL.DeleteTexture(_black);
        GL.DeleteVertexArray(_vertexArray);
        GL.DeleteVertexArray(_emptyVertexArray);
        GL.DeleteBuffer(_vertexBuffer);
        _fires.Dispose();
        _mist.Dispose();
        _lights.Dispose();
        _lighting.Dispose();
    }
}

using System.Text.Json;
using Dream.Rendering.Core;
using Dream.Tests.Integration;
using Dream.Tests.Support;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Core;

// What is not a marked actor asset looks as it did: a skinned model, a rigid one, an enemy and an equipment part are
// drawn with the shipped actor program and with the program from before the marked branch
// (Fixtures/enemyFragment.before.glsl, for this comparison only), and every value of every pixel has to be equal.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class UnmarkedModelsUnchangedGlTests
{
    private const int Size = 64;

    private const string Lights = """
        {
          "day": { "exposure": 1.0, "floor": 0.35, "ambientScale": 3.25, "ambientSky": [0.2, 0.22, 0.26],
                   "ambientGround": [0.17, 0.16, 0.14], "sunDirection": [-0.16, 0.86, -0.48], "sunColour": [0.8, 0.8, 0.77],
                   "moonDirection": [0.16, -0.86, 0.48], "moonColour": [0, 0, 0], "points": [] },
          "torch": { "exposure": 1.0, "floor": 0.0245, "ambientScale": 1.5, "ambientSky": [0.02, 0.03, 0.06],
                     "ambientGround": [0.02, 0.02, 0.03], "sunDirection": [0, -1, 0], "sunColour": [0, 0, 0],
                     "moonDirection": [0.3, 0.9, 0.3], "moonColour": [0.12, 0.15, 0.22],
                     "points": [ { "position": [-1.7, 1.3, 1.7], "colour": [2.1, 1.3, 0.67], "radius": 18 } ] }
        }
        """;

    private sealed record Part(string Name, bool Skinned, Vector3 Tint, Vector3 Rim, Vector3 Glow, Vector4 Equipment);

    private static readonly Part[] Parts =
    {
        new("an unmarked skinned model", true, Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector4.Zero),
        new("an unmarked rigid model", false, Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector4.Zero),
        new("a flashing, hovered enemy", true, new(0.45f, -0.27f, -0.27f), new(0.64f, 0.4f, 0.18f), new(0.2f, 0.05f, 0f), Vector4.Zero),
        new("an equipment part", false, Vector3.Zero, new(0.64f, 0.4f, 0.18f), Vector3.Zero, new(0.3f, 1f, 0f, 0f)),
    };

    [GlFact]
    public void Every_Pixel_Is_What_It_Was_Before_The_Marked_Branch()
    {
        string root = RepoRoot.Find();
        string shaders = Path.Combine(root, "dream", "shaders");
        string before = Path.Combine(Path.GetTempPath(), "dream-actor-before-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(before);
        try
        {
            foreach (string file in Directory.GetFiles(shaders, "*.glsl"))
            {
                File.Copy(file, Path.Combine(before, Path.GetFileName(file)));
            }

            File.Copy(Path.Combine(root, "dream.Tests", "Rendering", "Core", "Fixtures", "enemyFragment.before.glsl"),
                Path.Combine(before, "enemyFragment.glsl"), overwrite: true);
            HiddenGlContext.Run(() => Compare(shaders, before));
        }
        finally
        {
            Directory.Delete(before, recursive: true);
        }
    }

    private static void Compare(string shaders, string before)
    {
        using JsonDocument lights = JsonDocument.Parse(Lights);
        using ActorShaderStage stage = new(Size);
        using Shader shipped = new(Path.Combine(shaders, "cubeVertex.glsl"), Path.Combine(shaders, "enemyFragment.glsl"));
        using Shader old = new(Path.Combine(before, "cubeVertex.glsl"), Path.Combine(before, "enemyFragment.glsl"));
        using Ball ball = new();
        foreach (JsonProperty light in lights.RootElement.EnumerateObject())
        {
            stage.Light(light.Value);
            foreach (Part part in Parts)
            {
                float[] was = Draw(stage, old, ball, part);
                float[] now = Draw(stage, shipped, ball, part);
                int lit = Enumerable.Range(0, Size * Size).Count(i => was[i * 4] + was[(i * 4) + 1] + was[(i * 4) + 2] > 0f);
                Assert.True(lit > 500, $"{part.Name}, {light.Name}: only {lit} pixels drawn, nothing is compared");
                int differ = Enumerable.Range(0, was.Length).Count(i => was[i] != now[i]);
                Assert.True(differ == 0, $"{part.Name}, {light.Name}: {differ} values differ");
            }
        }

        Assert.Equal(ErrorCode.NoError, GL.GetError());
    }

    private static float[] Draw(ActorShaderStage stage, Shader shader, Ball ball, Part part)
    {
        Vector3 eye = new(3f, 5f, 3f);
        stage.UseActorProgram(shader);
        shader.SetMatrix4("view", Matrix4.LookAt(eye, Vector3.Zero, Vector3.UnitY));
        shader.SetMatrix4("projection", Matrix4.CreateOrthographic(2.4f, 2.4f, 0.1f, 20f));
        shader.SetModelMatrix(Matrix4.Identity);
        shader.SetVector4("material.baseColorFactor", new Vector4(0.42f, 0.25f, 0.17f, 1f));
        shader.SetEmissiveFactor(part.Glow);
        shader.SetBool("useSkinning", part.Skinned);
        shader.SetMatrix4("jointMatrices[0]", Matrix4.Identity);
        shader.SetMatrix4("jointMatrices[1]", Matrix4.CreateRotationZ(0.5f));
        shader.SetVector3("uActorTintOffset", part.Tint);
        shader.SetVector4("uActorRim", new Vector4(part.Rim, 0f));
        shader.SetVector3("uActorRimEye", eye);
        shader.SetEquipmentSurface(part.Equipment);
        shader.SetEquipmentEye(eye);
        // Off. What the marked branch would read is left as loud as it can be: none of it may show.
        shader.SetVector4("uActorMaterial", Vector4.Zero);
        shader.SetVector3("uItemTintPrimary", new Vector3(5f, 5f, 5f));
        shader.SetVector3("uItemTintAccent", new Vector3(5f, 5f, 5f));
        stage.SurfaceMap(1f, 0.2f, 1f, 1f);

        stage.Begin();
        GL.Enable(EnableCap.DepthTest);
        GL.Disable(EnableCap.Blend);
        ball.Draw();
        return stage.ReadScene();
    }

    // A ball of radius 0.8 with two joints, half and half above the equator.
    private sealed class Ball : IDisposable
    {
        private const int Rings = 24;
        private const int Stride = 16; // position 3, normal 3, uv 2, joints 4, weights 4
        private readonly int _vertexArray = GL.GenVertexArray();
        private readonly int _vertexBuffer = GL.GenBuffer();
        private readonly int _count;

        public Ball()
        {
            List<float> data = new();
            for (int ring = 0; ring < Rings; ring++)
            {
                for (int slice = 0; slice < Rings * 2; slice++)
                {
                    foreach ((int r, int s) in new[] { (0, 0), (1, 0), (1, 1), (0, 0), (1, 1), (0, 1) })
                    {
                        float polar = MathF.PI * (ring + r) / Rings;
                        float turn = MathF.PI * (slice + s) / Rings;
                        Vector3 n = new(MathF.Sin(polar) * MathF.Cos(turn), MathF.Cos(polar), MathF.Sin(polar) * MathF.Sin(turn));
                        float upper = n.Y > 0f ? 0.5f : 0f;
                        data.AddRange(new[] { n.X * 0.8f, n.Y * 0.8f, n.Z * 0.8f, n.X, n.Y, n.Z, 0.5f, 0.5f, 0f, 1f, 0f, 0f, 1f - upper, upper, 0f, 0f });
                    }
                }
            }

            _count = data.Count / Stride;
            GL.BindVertexArray(_vertexArray);
            GL.BindBuffer(BufferTarget.ArrayBuffer, _vertexBuffer);
            GL.BufferData(BufferTarget.ArrayBuffer, data.Count * sizeof(float), data.ToArray(), BufferUsageHint.StaticDraw);
            int offset = 0;
            foreach ((int location, int size) in new[] { (0, 3), (1, 3), (3, 2), (4, 4), (5, 4) })
            {
                GL.VertexAttribPointer(location, size, VertexAttribPointerType.Float, false, Stride * sizeof(float), offset * sizeof(float));
                GL.EnableVertexAttribArray(location);
                offset += size;
            }
        }

        public void Draw()
        {
            GL.BindVertexArray(_vertexArray);
            GL.DrawArrays(PrimitiveType.Triangles, 0, _count);
        }

        public void Dispose()
        {
            GL.DeleteVertexArray(_vertexArray);
            GL.DeleteBuffer(_vertexBuffer);
        }
    }
}

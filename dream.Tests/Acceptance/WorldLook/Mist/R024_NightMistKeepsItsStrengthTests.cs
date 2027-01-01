using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Dream.Rendering.Lighting;
using Dream.Rendering.LookContracts;
using Dream.Rendering.Mist;
using Dream.Tests.Support;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Mist;

// The war mist's veil alone, drawn at midnight over a flat colour under a light of this test's own, so that nothing
// but the mist itself can change what is drawn.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R024_NightMistKeepsItsStrengthTests
{
    private const int Side = 256;

    // Values of the base 7257adee. The grid holds for any driver within two steps of an 8 bit picture; the hash of all
    // drawn floats holds for this driver only and is compared nowhere else.
    private const string PinnedDriver = "NVIDIA GeForce RTX 4090/PCIe/SSE2 | 3.3.0 NVIDIA 617.42";
    private const string PinnedHash = "5507DF07A98363F33EE5B0EBB462F0A93C1114501ABC1FCEC84C99331E5801F1";
    private const float GridTolerance = 2f / 255f;
    private static readonly float[] PinnedGrid =
    [
        0.0736f, 0.0645f, 0.0880f, 0.0822f, 0.0720f, 0.0980f, 0.0880f, 0.0759f, 0.0959f, 0.0638f, 0.0574f, 0.0880f, 0.0761f, 0.0667f, 0.0904f,
        0.0649f, 0.0583f, 0.0882f, 0.1117f, 0.0949f, 0.1110f, 0.2893f, 0.2344f, 0.1974f, 0.1302f, 0.1096f, 0.1193f, 0.0699f, 0.0621f, 0.0900f,
        0.0717f, 0.0635f, 0.0911f, 0.2961f, 0.2399f, 0.2003f, 0.5000f, 0.3999f, 0.2998f, 0.2925f, 0.2369f, 0.1987f, 0.0759f, 0.0668f, 0.0919f,
        0.0846f, 0.0734f, 0.0956f, 0.1313f, 0.1100f, 0.1182f, 0.2964f, 0.2399f, 0.2003f, 0.1252f, 0.1054f, 0.1158f, 0.0772f, 0.0675f, 0.0908f,
        0.0942f, 0.0807f, 0.0977f, 0.0795f, 0.0693f, 0.0924f, 0.0688f, 0.0616f, 0.0918f, 0.0661f, 0.0590f, 0.0872f, 0.0758f, 0.0662f, 0.0892f,
    ];

    [WorldLookFact("R024")]
    public void By_Night_The_War_Mist_Is_Drawn_As_At_The_Base()
    {
        (float[] drawn, string driver) = DrawVeil();
        float[] grid = Grid(drawn);

        float[] changed = [.. drawn];
        changed[(((Side / 10) * Side) + (Side / 10)) * 3] += 0.05f;
        Assert.False(Hash(changed) == Hash(drawn), "R024: the measure accepts a picture with one value changed");
        Assert.False(Near(Grid(changed), grid), "R024: the measure accepts a grid with one value changed");

        Assert.True(Near(grid, PinnedGrid),
            $"R024: looked for the midnight war mist of the base; measured the grid {string.Join(", ", grid.Select(v => FormattableString.Invariant($"{v:0.0000}f")))} " +
            $"(hash {Hash(drawn)}, driver {driver})");
        if (driver == PinnedDriver)
        {
            Assert.True(Hash(drawn) == PinnedHash,
                $"R024: looked for the floats of the base bit for bit on the driver {PinnedDriver}; measured hash {Hash(drawn)}");
        }
    }

    private static (float[] Drawn, string Driver) DrawVeil()
    {
        float[] drawn = new float[Side * Side * 3];
        string driver = "";
        HiddenGlContext.Run(() =>
        {
            driver = $"{GL.GetString(StringName.Renderer)} | {GL.GetString(StringName.Version)}";
            Late late = new Late("R024").With(DayLook.At(0f));
            object renderer = late.Make(typeof(WarMistRenderer), 6);
            int lighting = Buffer(Light(), FrameLighting.BindingPoint);
            int boundary = Buffer(new float[BoundaryMistFrame.SizeInBytes / 4], BoundaryMistFrame.BindingPoint);
            int target = MistLooks.Texture(PixelInternalFormat.Rgba16f, Side, Side, null);
            int framebuffer = GL.GenFramebuffer();
            try
            {
                GL.BindFramebuffer(FramebufferTarget.Framebuffer, framebuffer);
                GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, target, 0);
                GL.Viewport(0, 0, Side, Side);
                GL.ClearColor(0.5f, 0.4f, 0.3f, 1f);
                GL.Clear(ClearBufferMask.ColorBufferBit);

                ExplorationMemory memory = new(64, 64);
                memory.Reveal(32f, 32f);
                late.Call(renderer, "Draw", Arguments(late, renderer.GetType(), memory));

                GL.PixelStore(PixelStoreParameter.PackAlignment, 1);
                GL.ReadPixels(0, 0, Side, Side, PixelFormat.Rgb, PixelType.Float, drawn);
                GL.PixelStore(PixelStoreParameter.PackAlignment, 4);
                Assert.Equal(ErrorCode.NoError, GL.GetError());
            }
            finally
            {
                GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
                GL.DeleteFramebuffer(framebuffer);
                GL.DeleteTexture(target);
                GL.DeleteBuffer(lighting);
                GL.DeleteBuffer(boundary);
                ((IDisposable)renderer).Dispose();
            }
        });
        return (drawn, driver);
    }

    // The arguments of the longest Draw, in its order: a view from above onto 32 m around the player, and a fixed time.
    // A number that is not the slab's size is the veil's strength, which the game then holds as MistLook.Veil.
    private static object?[] Arguments(Late late, Type renderer, ExplorationMemory memory)
    {
        MethodInfo? draw = renderer.GetMethods().Where(m => m.Name == "Draw").MaxBy(m => m.GetParameters().Length);
        Assert.True(draw != null, "R024: the war mist renderer has no Draw");
        Matrix4 view = Matrix4.LookAt(new Vector3(32f, 40f, 32f), new Vector3(32f, 0f, 32f), -Vector3.UnitZ)
            * Matrix4.CreateOrthographic(32f, 32f, 1f, 80f);
        Vector3 player = new(32f, 1f, 32f);
        List<object?> arguments = [];
        foreach (ParameterInfo parameter in draw!.GetParameters())
        {
            Type wanted = parameter.ParameterType.IsByRef ? parameter.ParameterType.GetElementType()! : parameter.ParameterType;
            if (wanted == typeof(Matrix4))
            {
                arguments.Add(view);
            }
            else if (wanted == typeof(Vector3))
            {
                arguments.Add(player);
            }
            else if (wanted == typeof(float))
            {
                bool slab = parameter.Name!.Contains("extent", StringComparison.OrdinalIgnoreCase);
                arguments.Add(slab ? 26f : VeilAtMidnight(late));
            }
            else if (wanted == typeof(double))
            {
                arguments.Add(100d);
            }
            else if (wanted == typeof(ExplorationMemory))
            {
                arguments.Add(memory);
            }
        }

        return [.. arguments];
    }

    private static float VeilAtMidnight(Late late)
    {
        Type look = late.Type("MistLook");
        bool method = look.GetMethods().Any(m => m.Name == "Veil");
        object? value = method ? late.Call(look, "Veil") : late.Get(look, "Veil");
        return Convert.ToSingle(value);
    }

    // The FrameLighting block (16 vec4): no sun, a low blue moon and ambient, exposure 1, no fog.
    private static float[] Light()
    {
        float[] block = new float[FrameLighting.SizeInBytes / 4];
        Set(2, 0.3f, 0.8f, 0.5f, 0.6f);
        Set(3, 0.35f, 0.45f, 0.75f, 0f);
        Set(4, 0.10f, 0.12f, 0.22f, 0f);
        Set(5, 0.06f, 0.05f, 0.08f, 0f);
        Set(8, 1f, 0f, 0f, 0f);
        return block;

        void Set(int row, float x, float y, float z, float w) => (block[row * 4], block[(row * 4) + 1], block[(row * 4) + 2], block[(row * 4) + 3]) = (x, y, z, w);
    }

    private static int Buffer(float[] data, int binding)
    {
        int buffer = GL.GenBuffer();
        GL.BindBuffer(BufferTarget.UniformBuffer, buffer);
        GL.BufferData(BufferTarget.UniformBuffer, data.Length * sizeof(float), data, BufferUsageHint.StaticDraw);
        GL.BindBuffer(BufferTarget.UniformBuffer, 0);
        GL.BindBufferBase(BufferRangeTarget.UniformBuffer, binding, buffer);
        return buffer;
    }

    // Five by five pixels spread over the picture.
    private static float[] Grid(float[] drawn) =>
    [
        .. from row in Enumerable.Range(0, 5)
           from column in Enumerable.Range(0, 5)
           from channel in Enumerable.Range(0, 3)
           select drawn[(((((2 * row) + 1) * Side / 10 * Side) + (((2 * column) + 1) * Side / 10)) * 3) + channel],
    ];

    private static bool Near(float[] grid, float[] pinned) =>
        grid.Length == pinned.Length && grid.Zip(pinned).All(pair => MathF.Abs(pair.First - pair.Second) <= GridTolerance);

    private static string Hash(float[] drawn) => Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(drawn.AsSpan())));
}

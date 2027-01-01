using System.Runtime.InteropServices;
using Dream.Rendering.Core;
using Dream.Rendering.Models;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;

namespace Dream.Rendering.Outfit;

// The GL state and the palette of one figure, in the visible pass or in one shadow view. Begin notes what
// it is about to change and End puts it back. The actor program is shared with every other actor draw, so
// Begin also writes what an earlier draw may have left in it, and End zeroes what only figures use.
// Render thread only, one open pass at a time: ActorMesh draws with the program of the open pass.
internal sealed class ActorPass : IDisposable
{
    internal const int SurfaceTextureUnit = 4;
    internal const int GlowTextureUnit = 3;
    private const int MaxJoints = AnimatedModelData.MaxSupportedJoints;

    // The hidden figure's outline, the tint of today's player silhouette.
    internal static readonly Vector3 SilhouetteTint = new(0.5f, 2f, 6f);
    private static readonly string[] PaletteUniform = ["jointMatrices[0]"];
    private static readonly int[] TextureUnits = [0, GlowTextureUnit, SurfaceTextureUnit];

    private readonly int[] _textures = new int[TextureUnits.Length];
    private Shader? _program;
    private bool _depthOnly;
    private bool _silhouette;

    private bool _depthTest;
    private bool _cull;
    private bool _depthMask;
    private int _cullMode;
    private int _depthFunc;
    private int _previousProgram;
    private int _vertexArray;
    private int _activeTexture;

    internal static ActorPass? Open { get; private set; }

    internal Shader Program => _program ?? throw new InvalidOperationException("The actor pass is not open.");

    internal bool DepthOnly => _depthOnly;

    internal bool Silhouette => _silhouette;

    internal Vector3 TintFor(Vector3 tintOffset) => _silhouette ? SilhouetteTint : tintOffset;

    internal void Begin(Shader program, in Matrix4 view, in Matrix4 projection, Vector3 eye, ReadOnlySpan<Matrix4> palette, bool silhouette)
    {
        Enter(program, depthOnly: false, silhouette);

        program.SetMatrix4("view", view);
        program.SetMatrix4("projection", projection);
        program.SetEquipmentSurface(Vector4.Zero);
        program.SetEquipmentDetail(Vector4.Zero);
        program.SetEquipmentEye(eye);
        // The last animated model leaves its own light by day in the program; the new figure has none yet.
        program.SetVector3("uFigureLight", Vector3.Zero);
        program.SetEmissiveFactor(Vector3.Zero);
        program.SetHasEmissiveTexture(false);
        program.SetEmissiveUvScroll(Vector2.Zero);
        program.SetInt("uSurfaceMap", SurfaceTextureUnit);
        UploadPalette(program, palette);

        GL.Enable(EnableCap.DepthTest);
        GL.DepthMask(!silhouette);
        if (silhouette)
        {
            GL.DepthFunc(DepthFunction.Greater);
        }
    }

    // The caller has put its view and projection into the depth program.
    internal void BeginDepth(Shader depth, ReadOnlySpan<Matrix4> palette)
    {
        Enter(depth, depthOnly: true, silhouette: false);
        UploadPalette(depth, palette);

        GL.Enable(EnableCap.DepthTest);
        GL.DepthMask(true);
        GL.Disable(EnableCap.CullFace);
    }

    internal void End()
    {
        if (_program is not { } program)
        {
            return;
        }

        _program = null;
        Open = null;

        if (!_depthOnly)
        {
            program.Use();
            program.SetVector4("uActorMaterial", Vector4.Zero);
            program.SetVector3("uActorTintOffset", Vector3.Zero);
            program.SetVector4("uActorRim", Vector4.Zero);

            for (int i = 0; i < TextureUnits.Length; i++)
            {
                GL.ActiveTexture(TextureUnit.Texture0 + TextureUnits[i]);
                GL.BindTexture(TextureTarget.Texture2D, _textures[i]);
            }
        }

        GL.ActiveTexture((TextureUnit)_activeTexture);
        GL.BindVertexArray(_vertexArray);
        GL.UseProgram(_previousProgram);
        SetEnabled(EnableCap.DepthTest, _depthTest);
        SetEnabled(EnableCap.CullFace, _cull);
        GL.CullFace((TriangleFace)_cullMode);
        GL.DepthFunc((DepthFunction)_depthFunc);
        GL.DepthMask(_depthMask);
    }

    public void Dispose() => End();

    private void Enter(Shader program, bool depthOnly, bool silhouette)
    {
        ArgumentNullException.ThrowIfNull(program);
        if (Open is not null)
        {
            throw new InvalidOperationException("An actor pass is already open.");
        }

        _depthTest = GL.IsEnabled(EnableCap.DepthTest);
        _cull = GL.IsEnabled(EnableCap.CullFace);
        _cullMode = GL.GetInteger(GetPName.CullFaceMode);
        _depthFunc = GL.GetInteger(GetPName.DepthFunc);
        _depthMask = GL.GetBoolean(GetPName.DepthWritemask);
        _previousProgram = GL.GetInteger(GetPName.CurrentProgram);
        _vertexArray = GL.GetInteger(GetPName.VertexArrayBinding);
        _activeTexture = GL.GetInteger(GetPName.ActiveTexture);
        if (!depthOnly)
        {
            for (int i = 0; i < TextureUnits.Length; i++)
            {
                GL.ActiveTexture(TextureUnit.Texture0 + TextureUnits[i]);
                _textures[i] = GL.GetInteger(GetPName.TextureBinding2D);
            }
        }

        _program = program;
        _depthOnly = depthOnly;
        _silhouette = silhouette;
        Open = this;

        program.Use();
        program.SetBool("useInstancing", false);
        program.SetVector2("uWind", Vector2.Zero);
    }

    private static void UploadPalette(Shader program, ReadOnlySpan<Matrix4> palette)
    {
        int count = Math.Min(palette.Length, MaxJoints);
        int location = program.GetUniformLocations(PaletteUniform)[0];
        if (count == 0 || location < 0)
        {
            return;
        }

        ReadOnlySpan<float> values = MemoryMarshal.Cast<Matrix4, float>(palette);
        GL.UniformMatrix4(location, count, false, ref MemoryMarshal.GetReference(values));
        RenderCounters.CountUniformUpload();
    }

    private static void SetEnabled(EnableCap cap, bool enabled)
    {
        if (enabled)
        {
            GL.Enable(cap);
        }
        else
        {
            GL.Disable(cap);
        }
    }
}

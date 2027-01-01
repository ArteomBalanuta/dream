using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Models;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using PrimitiveType = OpenTK.Graphics.OpenGL4.PrimitiveType;

namespace Dream.Rendering.Outfit;

// One uploaded actor model: vertices, textures and the index buffers it draws with. A body hides regions by
// drawing with an index buffer that leaves them out, so it stays one draw. The buffers are kept by mask; a
// new one is copied from the indices in memory, and the one unused longest goes first. Render thread only.
internal sealed class ActorMesh : IActorMesh, IDisposable
{
    private const int KeptMasks = 32;

    private readonly (uint Bit, int First, int Count)[] _regions;
    private readonly int[] _indices;
    private readonly uint _regionBits;
    private readonly bool _skinned;
    private readonly bool _cullBack;
    private int _vertexArray;
    private int _vertexBuffer;
    private int _allIndices;
    private int _baseColour;
    private int _surface;
    private int _glow;

    // Made only for a mesh with regions.
    private readonly int[] _scratch;
    private readonly MaskedIndices[] _masked;
    private long _uses;
    private bool _disposed;

    internal ActorMesh(AnimatedModelData.Vertex[] vertices, int[] indices, (string Name, int First, int Count)[] regions,
        DecodedTexture baseColour, DecodedTexture surface, DecodedTexture? glow, bool skinned, bool cullBack)
    {
        ArgumentNullException.ThrowIfNull(vertices);
        ArgumentNullException.ThrowIfNull(indices);
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(baseColour);
        ArgumentNullException.ThrowIfNull(surface);
        GLUtils.AssertRenderThread("ActorMesh upload");

        _indices = indices;
        _skinned = skinned;
        _cullBack = cullBack;
        _regions = new (uint, int, int)[regions.Length];
        for (int i = 0; i < regions.Length; i++)
        {
            (string name, int first, int count) = regions[i];
            if (first < 0 || count < 0 || first > indices.Length - count)
            {
                throw new ArgumentOutOfRangeException(nameof(regions), $"Region '{name}' lies outside the {indices.Length} indices.");
            }

            // A region the rig does not know is never hidden.
            uint bit = HumanJoints.TryParseRegion(name, out BodyRegions region) ? (uint)region : 0u;
            _regions[i] = (bit, first, count);
            _regionBits |= bit;
        }

        Array.Sort(_regions, static (a, b) => a.First.CompareTo(b.First));
        _scratch = _regionBits == 0 ? [] : new int[indices.Length];
        _masked = _regionBits == 0 ? [] : new MaskedIndices[KeptMasks];

        Vector3 min = new(float.PositiveInfinity);
        Vector3 max = new(float.NegativeInfinity);
        foreach (AnimatedModelData.Vertex vertex in vertices)
        {
            min = Vector3.ComponentMin(min, vertex.Position);
            max = Vector3.ComponentMax(max, vertex.Position);
        }

        Min = vertices.Length == 0 ? Vector3.Zero : min;
        Max = vertices.Length == 0 ? Vector3.Zero : max;

        int previousTexture = GL.GetInteger(GetPName.TextureBinding2D);
        int previousVertexArray = GL.GetInteger(GetPName.VertexArrayBinding);
        try
        {
            UploadGeometry(vertices);
            _baseColour = UploadTexture(baseColour);
            _surface = UploadTexture(surface);
            _glow = glow is null ? 0 : UploadTexture(glow);
        }
        catch
        {
            Dispose();
            throw;
        }
        finally
        {
            GL.BindVertexArray(previousVertexArray);
            GL.BindBuffer(BufferTarget.ArrayBuffer, 0);
            GL.BindTexture(TextureTarget.Texture2D, previousTexture);
        }
    }

    // The bounds of the vertices as they were authored.
    public Vector3 Min { get; }

    public Vector3 Max { get; }

    internal void Draw(in Matrix4 model, BodyRegions hidden, in EquipmentTint tint, Vector3 tintOffset, Vector3 rim, Vector3 rimEye)
    {
        if (_disposed)
        {
            return;
        }

        ActorPass pass = OpenPass(depthOnly: false);
        Shader shader = pass.Program;

        SetEnabled(EnableCap.CullFace, _cullBack || pass.Silhouette);
        GL.CullFace(TriangleFace.Back);
        shader.SetModelMatrix(model);
        shader.SetBool("useSkinning", _skinned);

        shader.SetVector4("material.baseColorFactor", Vector4.One);
        shader.SetFloat("material.metallicFactor", 1f);
        shader.SetFloat("material.roughnessFactor", 1f);
        shader.SetBool("material.hasBaseColorTexture", true);
        shader.SetAlphaCutoff(0.5f);
        shader.SetEmissiveFactor(_glow == 0 ? Vector3.Zero : Vector3.One);
        shader.SetHasEmissiveTexture(_glow != 0);
        shader.SetEmissiveUvScroll(Vector2.Zero);

        BindTexture(shader, "material.baseColorTexture", 0, _baseColour);
        BindTexture(shader, "material.emissiveTexture", ActorPass.GlowTextureUnit, _glow);
        BindTexture(shader, "uSurfaceMap", ActorPass.SurfaceTextureUnit, _surface);

        shader.SetVector4("uActorMaterial", new Vector4(1f, 0f, 0f, 0f));
        shader.SetVector3("uItemTintPrimary", tint.Primary);
        shader.SetVector3("uItemTintAccent", tint.Accent);
        shader.SetVector3("uActorTintOffset", pass.TintFor(tintOffset));
        shader.SetVector4("uActorRim", new Vector4(rim, rim == Vector3.Zero ? 0f : ActorHighlight.RimFill));
        shader.SetVector3("uActorRimEye", rimEye);

        DrawIndices(hidden);
    }

    internal void DrawDepth(in Matrix4 model, BodyRegions hidden)
    {
        if (_disposed)
        {
            return;
        }

        Shader shader = OpenPass(depthOnly: true).Program;
        shader.SetModelMatrix(model);
        shader.SetBool("useSkinning", _skinned);
        DrawIndices(hidden);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        GL.DeleteVertexArray(_vertexArray);
        GL.DeleteBuffer(_vertexBuffer);
        GL.DeleteBuffer(_allIndices);
        foreach (MaskedIndices masked in _masked)
        {
            GL.DeleteBuffer(masked.Buffer);
        }

        GL.DeleteTexture(_baseColour);
        GL.DeleteTexture(_surface);
        GL.DeleteTexture(_glow);
    }

    private static ActorPass OpenPass(bool depthOnly) =>
        ActorPass.Open is { } pass && pass.DepthOnly == depthOnly
            ? pass
            : throw new InvalidOperationException($"An actor mesh is drawn inside {(depthOnly ? "a depth" : "a visible")} actor pass.");

    private void DrawIndices(BodyRegions hidden)
    {
        GL.BindVertexArray(_vertexArray);
        uint mask = (uint)hidden & _regionBits;
        (int buffer, int count) = mask == 0 ? (_allIndices, _indices.Length) : Masked(mask);
        if (count == 0)
        {
            return;
        }

        // The element buffer is part of the vertex array, so it is chosen for every draw.
        GL.BindBuffer(BufferTarget.ElementArrayBuffer, buffer);
        GL.DrawElements(PrimitiveType.Triangles, count, DrawElementsType.UnsignedInt, 0);
        RenderCounters.CountDraw();
    }

    // Called with the vertex array bound.
    private (int Buffer, int Count) Masked(uint mask)
    {
        int oldest = 0;
        for (int i = 0; i < _masked.Length; i++)
        {
            if (_masked[i].Mask == mask)
            {
                _masked[i].LastUse = ++_uses;
                return (_masked[i].Buffer, _masked[i].Count);
            }

            if (_masked[i].LastUse < _masked[oldest].LastUse)
            {
                oldest = i;
            }
        }

        ref MaskedIndices slot = ref _masked[oldest];
        slot.Count = CopyVisible(mask);
        slot.Mask = mask;
        slot.LastUse = ++_uses;
        if (slot.Buffer == 0)
        {
            slot.Buffer = GL.GenBuffer();
        }

        GL.BindBuffer(BufferTarget.ElementArrayBuffer, slot.Buffer);
        GL.BufferData(BufferTarget.ElementArrayBuffer, slot.Count * sizeof(int), _scratch, BufferUsageHint.StaticDraw);
        return (slot.Buffer, slot.Count);
    }

    // The indices outside the hidden regions, in their order; an index no region names stays.
    private int CopyVisible(uint mask)
    {
        int from = 0;
        int length = 0;
        foreach ((uint bit, int first, int count) in _regions)
        {
            if ((bit & mask) == 0)
            {
                continue;
            }

            if (first > from)
            {
                Array.Copy(_indices, from, _scratch, length, first - from);
                length += first - from;
            }

            from = Math.Max(from, first + count);
        }

        Array.Copy(_indices, from, _scratch, length, _indices.Length - from);
        return length + _indices.Length - from;
    }

    private void UploadGeometry(AnimatedModelData.Vertex[] vertices)
    {
        const int stride = AnimatedModelData.Vertex.Size;
        _vertexArray = GL.GenVertexArray();
        _vertexBuffer = GL.GenBuffer();
        _allIndices = GL.GenBuffer();

        GL.BindVertexArray(_vertexArray);
        GL.BindBuffer(BufferTarget.ArrayBuffer, _vertexBuffer);
        GL.BufferData(BufferTarget.ArrayBuffer, vertices.Length * stride, vertices, BufferUsageHint.StaticDraw);

        // The layout of cubeVertex.glsl, as AnimatedModel uploads it.
        Attribute(0, 3, 0);
        Attribute(1, 3, 3);
        Attribute(2, 3, 6);
        Attribute(3, 2, 9);
        Attribute(4, 4, 11);
        Attribute(5, 4, 15);

        GL.BindBuffer(BufferTarget.ElementArrayBuffer, _allIndices);
        GL.BufferData(BufferTarget.ElementArrayBuffer, _indices.Length * sizeof(int), _indices, BufferUsageHint.StaticDraw);

        static void Attribute(int location, int size, int firstFloat)
        {
            GL.EnableVertexAttribArray(location);
            GL.VertexAttribPointer(location, size, VertexAttribPointerType.Float, false, stride, firstFloat * sizeof(float));
        }
    }

    private static int UploadTexture(DecodedTexture texture)
    {
        // GL reads Width x Height pixels whatever the array holds.
        if (texture.Width <= 0 || texture.Height <= 0 || texture.Rgba.LongLength < 4L * texture.Width * texture.Height)
        {
            throw new ArgumentException($"A {texture.Width} x {texture.Height} texture has {texture.Rgba.Length} bytes.");
        }

        return TextureDecoder.UploadTexture2D(texture, generateMipmaps: true);
    }

    private static void BindTexture(Shader shader, string sampler, int unit, int texture)
    {
        GL.ActiveTexture(TextureUnit.Texture0 + unit);
        GL.BindTexture(TextureTarget.Texture2D, texture);
        shader.SetInt(sampler, unit);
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

    private struct MaskedIndices
    {
        public uint Mask;      // never 0 once filled: the full buffer serves an empty mask
        public int Buffer;
        public int Count;
        public long LastUse;
    }
}

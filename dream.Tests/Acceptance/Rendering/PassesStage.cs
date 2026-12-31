using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Dream.Application;
using Dream.Client.Presentation;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Equipment;
using Dream.Rendering.Lighting;
using Dream.Rendering.Outfit;
using Dream.Rendering.Shadows;
using Dream.Rendering.Sky;
using Dream.Simulation.Inventory;
using Dream.Simulation.Players;
using Dream.Tests.Support;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

/// <summary>
/// The new figure alone in a framebuffer of the game's size, asked for directly, in a pose the test sets.
/// Model space is the rig's: +Y up, +Z forward, +X the figure's left.
/// </summary>
internal sealed class PassesStage : IDisposable
{
    public const int Width = 1440;
    public const int Height = 1024;
    public const int OwnerId = 7;
    public const float Noon = .5f;
    public const float Midnight = 0f;

    // Turned so that the figure faces the camera and neither hand is behind the body.
    public const float FacingCamera = 45f;
    public const float FacingAway = 225f;

    // What every frame is cleared to, and so the colour of a wall.
    public const float WallGrey = .25f;

    private const string Identity = "passes";
    private const double LoadSeconds = 20d;

    private static readonly ActorKey Actor = new(ActorKind.RemotePlayer, OwnerId);

    private readonly Render _render;
    private readonly Poses _poses = new();
    private readonly int _framebuffer;
    private readonly int _colour;
    private readonly int _depth;
    private FigureRenderer _renderer;

    private PassesStage()
    {
        _render = new Render(new GameSettings(new Vector2i(Width, Height)));
        _renderer = new FigureRenderer(EquipmentCatalog.Shipped, _poses, _ => { });

        _colour = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2D, _colour);
        GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba16f, Width, Height, 0, PixelFormat.Rgba, PixelType.Float, IntPtr.Zero);
        _depth = GL.GenRenderbuffer();
        GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, _depth);
        GL.RenderbufferStorage(RenderbufferTarget.Renderbuffer, RenderbufferStorage.DepthComponent32f, Width, Height);
        _framebuffer = GL.GenFramebuffer();
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, _colour, 0);
        GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, _depth);
        Assert.Equal(FramebufferErrorCode.FramebufferComplete, GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer));

        Camera = new Camera(Vector3.Zero);
        IsometricView.ResolveInto(Focus, Camera);
        View = Camera.GetViewMatrix();
        Projection = IsometricView.CreateProjection((float)Width / Height);
        Pose(FacingCamera);
    }

    public static Vector3 Focus => new(0f, .6f, 0f);

    public Camera Camera { get; }

    public Matrix4 View { get; }

    public Matrix4 Projection { get; }

    public Matrix4 ModelMatrix { get; private set; }

    /// <summary>World units of one rig unit.</summary>
    public static float Scale => HumanFigure.TargetWorldHeight / HumanFigure.RestHeight;

    public static void Run(Action<PassesStage> test) => HiddenGlContext.Run(() =>
    {
        try
        {
            using PassesStage stage = new();
            test(stage);
        }
        finally
        {
            ModelAssets.DisposeAll();
        }
    });

    /// <summary>Red before anything is drawn when the catalogue does not know the items.</summary>
    public static void RequireItems(string requirement, params string[] ids)
    {
        string[] missing = [.. ids.Where(id => !EquipmentCatalog.Shipped.TryGet(id, out _))];
        Assert.True(
            missing.Length == 0,
            $"{requirement}: {ids.Length} items expected in the equipment catalogue, {ids.Length - missing.Length} found; missing: {string.Join(", ", missing)}");
    }

    /// <summary>Red when an item that has to be shown as a model has none.</summary>
    public static void RequireModels(string requirement, params string[] ids)
    {
        RequireItems(requirement, ids);
        foreach (string id in ids)
        {
            Assert.True(EquipmentCatalog.Shipped.TryGet(id, out EquipmentItem? item));
            Assert.True(item.Form == EquipmentForm.Model, $"{requirement}: {id} has to be a model, the catalogue gives {item.Form}");
        }
    }

    /// <summary>A new renderer whose catalogue answers the part stand-in for these ids.</summary>
    public void AsStandIns(params string[] ids)
    {
        _renderer.Dispose();
        _renderer = new FigureRenderer(new StandIns(EquipmentCatalog.Shipped, ids), _poses, _ => { });
    }

    /// <summary>The rest pose, turned by <paramref name="yawDegrees"/>, with one hand and its sockets moved.</summary>
    public void Pose(float yawDegrees, string? movedHand = null, Vector3 by = default)
    {
        ModelMatrix = Matrix4.CreateScale(Scale)
            * Matrix4.CreateRotationY(MathHelper.DegreesToRadians(yawDegrees))
            * Matrix4.CreateTranslation(HumanFigure.BodyCenterToFootOffset + new Vector3(0f, .5f, 0f));
        _poses.Set(ModelMatrix, movedHand, by);
    }

    /// <summary>A socket's matrix in model space, as posed.</summary>
    public Matrix4 Socket(string name) => _poses.Pose.Sockets[HumanJoints.SocketIndexOf(name)];

    public Vector3 ToWorld(Vector3 model) => Vector3.TransformPosition(model, ModelMatrix);

    public Vector2 ToPixels(Vector3 model) => PassesProjection.ToPixels(ToWorld(model), View * Projection, Width, Height);

    /// <summary>One frame of the visible pass over an empty picture, once everything it asked for is loaded.</summary>
    public PassesPicture Draw(PlayerEquipmentVisuals equipment = default) =>
        Draw(equipment, silhouette: false, clearDepth: 1f);

    /// <summary>One frame over a wall of one colour at this depth value.</summary>
    public PassesPicture Draw(PlayerEquipmentVisuals equipment, bool silhouette, float clearDepth)
    {
        Stopwatch waited = Stopwatch.StartNew();
        while (true)
        {
            bool drew = Frame(equipment, silhouette, clearDepth);
            if (ModelAssets.PendingCount == 0)
            {
                Assert.True(drew, "FigureRenderer.Draw drew nothing");
                // A second frame, for whatever the first one found loaded.
                Assert.True(Frame(equipment, silhouette, clearDepth), "FigureRenderer.Draw drew nothing");
                return Read();
            }

            Assert.True(
                waited.Elapsed.TotalSeconds < LoadSeconds,
                $"models still loading after {LoadSeconds} s: {ModelAssets.PendingCount}");
            ModelAssets.PumpUploads(8);
            Thread.Sleep(5);
        }
    }

    public bool TryGetFlamePoint(in PlayerEquipmentVisuals shown, out Vector3 point) =>
        _renderer.TryGetFlamePoint(Actor, Identity, in shown, out point);

    /// <summary>The sun or moon map of the figures drawn last, at this time of day.</summary>
    public PassesShadow SunShadow(float timeOfDay)
    {
        FrameLighting lighting = SkyModel.Evaluate(timeOfDay).Lighting;
        ShadowMapTargets targets = _render.ShadowTargets!;
        Assert.True(targets.Enabled, "shadows are off (DREAM_SHADOWS=0)");
        ShadowFrame frame = Render.BuildSunFrame(in lighting, Focus, 1f, targets.SunResolution);
        Assert.True(frame.SunTexelWorld > 0f, $"no light casts at time {timeOfDay}");

        Matrix4 identity = Matrix4.Identity;
        ViewFrustum frustum = ShadowCasterSelection.SunFrustum(in frame.SunLightViewProjection);
        ShadowCasterView view = new(in identity, in frame.SunLightViewProjection, in frustum, Focus);
        targets.BeginSun();
        _renderer.DrawCasters(_render.GetShader(Render.ShadowDepthShaderName), in view);
        targets.End();

        PassesMask mask = ReadDepthTexture(targets.SunHandle, targets.SunResolution, 0, 0, targets.SunResolution);
        float texel = frame.SunTexelWorld;
        return new PassesShadow(mask, frame.SunLightViewProjection, _ => texel);
    }

    /// <summary>One face of a fire's atlas, the fire in front of the figure and looking back at it.</summary>
    public PassesShadow FireShadow(int excludeOwner)
    {
        ShadowMapTargets targets = _render.ShadowTargets!;
        Assert.True(targets.Enabled, "shadows are off (DREAM_SHADOWS=0)");
        Vector3 fire = Focus + new Vector3(0f, 0f, FireDistance);
        Matrix4 view = FireShadowAtlas.FaceView(fire, FireShadowAtlas.NegativeZ);
        Matrix4 projection = FireShadowAtlas.FaceProjection(FireShadowAtlas.NearPlane, FireShadowAtlas.FarPlane(FireRadius));
        ViewFrustum frustum = ShadowCasterSelection.FireFaceFrustum(in view, in projection);
        ShadowCasterView caster = new(in view, in projection, in frustum, Focus, excludeOwner);
        targets.BeginFireTile(0, FireShadowAtlas.NegativeZ);
        _renderer.DrawCasters(_render.GetShader(Render.ShadowDepthShaderName), in caster);
        targets.End();

        (int x, int y) = ShadowMapTargets.TileOrigin(0, FireShadowAtlas.NegativeZ, targets.TileSide);
        PassesMask mask = ReadDepthTexture(targets.AtlasHandle, targets.AtlasResolution, x, y, targets.TileSide);
        return new PassesShadow(
            mask, view * projection, world => ShadowSettings.FireTexelWorldAt(MathF.Abs(fire.Z - world.Z)));
    }

    public void ClearCasters() => _renderer.ClearCasters();

    public void Dispose()
    {
        _renderer.Dispose();
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        GL.DeleteFramebuffer(_framebuffer);
        GL.DeleteRenderbuffer(_depth);
        GL.DeleteTexture(_colour);
        _render.Dispose();
    }

    // Chosen: the reach of a fire the figure stands beside, far enough that its whole height is on one face.
    private const float FireDistance = 1.5f;
    private const float FireRadius = 8f;

    private bool Frame(PlayerEquipmentVisuals equipment, bool silhouette, float clearDepth)
    {
        _renderer.BeginFrame();
        FrameLighting lighting = SkyModel.Evaluate(Noon).Lighting;
        _render.SetFrameLighting(in lighting);
        _render.UploadFrameLighting(Camera);

        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);
        GL.Viewport(0, 0, Width, Height);
        GL.Disable(EnableCap.ScissorTest);
        GL.Disable(EnableCap.Blend);
        GL.Enable(EnableCap.DepthTest);
        GL.DepthFunc(DepthFunction.Less);
        GL.DepthMask(true);
        GL.ColorMask(true, true, true, true);
        GL.ClearColor(WallGrey, WallGrey, WallGrey, 1f);
        GL.ClearDepth(clearDepth);
        GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
        GL.ClearDepth(1d);

        FigureRequest request = new(
            Actor, Identity, HumanFigure.PlayerModelPath, equipment, OwnerId, silhouette, Vector3.Zero, Vector3.Zero);
        Matrix4 view = View;
        Matrix4 projection = Projection;
        return _renderer.Draw(_render.GetShader("enemy"), in view, in projection, Camera.Position, in request);
    }

    private PassesPicture Read()
    {
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);
        float[] colour = new float[Width * Height * 4];
        float[] depth = new float[Width * Height];
        GL.ReadPixels(0, 0, Width, Height, PixelFormat.Rgba, PixelType.Float, colour);
        GL.ReadPixels(0, 0, Width, Height, PixelFormat.DepthComponent, PixelType.Float, depth);
        return new PassesPicture(Width, Height, colour, depth);
    }

    private static PassesMask ReadDepthTexture(int texture, int textureSide, int left, int bottom, int side)
    {
        float[] texels = new float[textureSide * textureSide];
        GL.BindTexture(TextureTarget.Texture2D, texture);
        GL.GetTexImage(TextureTarget.Texture2D, 0, PixelFormat.DepthComponent, PixelType.Float, texels);
        PassesMask mask = new(side, side);
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                mask.Bits[y * side + x] = texels[(bottom + y) * textureSide + left + x] < 1f;
            }
        }

        return mask;
    }

    private sealed class Poses : IActorPoseSource
    {
        public ActorPose Pose { get; } = new(Actor, HumanJoints.Count, HumanJoints.Sockets.Length);

        public int PendingClips => 0;

        public bool TryGet(ActorKey actor, [NotNullWhen(true)] out ActorPose? pose)
        {
            pose = actor == Actor ? Pose : null;
            return pose is not null;
        }

        public void Set(in Matrix4 modelMatrix, string? movedHand, Vector3 by)
        {
            for (int i = 0; i < HumanJoints.Count; i++)
            {
                Pose.WritableJoints[i] = Matrix4.CreateTranslation(HumanJoints.RestPositions[i]);
            }

            for (int i = 0; i < HumanJoints.Sockets.Length; i++)
            {
                HumanSocket socket = HumanJoints.Sockets[i];
                Pose.WritableSockets[i] = socket.Local * Pose.WritableJoints[socket.Joint];
            }

            if (movedHand is not null)
            {
                Move(movedHand, by);
            }

            Pose.Publish(in modelMatrix, 0f, false, false, new ActorAnimationReport(string.Empty, 0f, 0f, null, 0f, 0f));
        }

        // The hand, what hangs on it and its sockets, moved as one.
        private void Move(string hand, Vector3 by)
        {
            string side = hand[^2..];
            Matrix4 shift = Matrix4.CreateTranslation(by);
            int[] joints = [.. new[] { "hand", "fingers", "wrist-half" }.Select(name => HumanJoints.IndexOf(name + side))];
            foreach (int joint in joints)
            {
                Pose.WritableJoints[joint] *= shift;
            }

            for (int i = 0; i < HumanJoints.Sockets.Length; i++)
            {
                if (joints.Contains(HumanJoints.Sockets[i].Joint))
                {
                    Pose.WritableSockets[i] *= shift;
                }
            }
        }
    }

    // The shipped catalogue, but the chosen ids are handed out without their models.
    private sealed class StandIns : IEquipmentCatalog
    {
        private readonly IEquipmentCatalog _inner;
        private readonly HashSet<string> _ids;
        private readonly EquipmentItem[] _items;

        public StandIns(IEquipmentCatalog inner, IEnumerable<string> ids)
        {
            _inner = inner;
            _ids = new HashSet<string>(ids, StringComparer.Ordinal);
            _items = [.. inner.Items.Select(Swap)];
        }

        public IReadOnlyList<EquipmentItem> Items => _items;

        public IReadOnlyList<EquipmentSet> Sets => _inner.Sets;

        public ReadOnlySpan<EquipmentItem> InSlot(EquipmentSlot slot)
        {
            ReadOnlySpan<EquipmentItem> inner = _inner.InSlot(slot);
            EquipmentItem[] items = new EquipmentItem[inner.Length];
            for (int i = 0; i < items.Length; i++)
            {
                items[i] = Swap(inner[i]);
            }

            return items;
        }

        public bool TryGet(string? visualId, [NotNullWhen(true)] out EquipmentItem? item)
        {
            if (!_inner.TryGet(visualId, out item))
            {
                return false;
            }

            item = Swap(item);
            return true;
        }

        public EquipmentItem Resolve(EquipmentSlot slot, string visualId) => Swap(_inner.Resolve(slot, visualId));

        public EquipmentItem WithoutModel(EquipmentItem item) => _inner.WithoutModel(item);

        private EquipmentItem Swap(EquipmentItem item) => _ids.Contains(item.VisualId) ? _inner.WithoutModel(item) : item;
    }
}

/// <summary>The texels a caster pass wrote, and the light's camera that wrote them.</summary>
internal sealed record PassesShadow(PassesMask Mask, Matrix4 ViewProjection, Func<Vector3, float> TexelWorld)
{
    public Vector2 ToTexels(Vector3 world) =>
        PassesProjection.ToPixels(world, ViewProjection, Mask.Width, Mask.Height);

    /// <summary>How many written texels lie within this world distance of where the point falls.</summary>
    public int CountNear(Vector3 world, float distance) => Mask.CountNear(ToTexels(world), distance / TexelWorld(world));
}

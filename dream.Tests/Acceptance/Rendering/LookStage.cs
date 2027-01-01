using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using Dream.Application;
using Dream.Client.Presentation;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Outfit;
using Dream.Rendering.Shadows;
using Dream.Rendering.Sky;
using Dream.Simulation.Players;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit;
using PlayerEquipmentVisuals = Dream.Rendering.Actors.PlayerEquipmentVisuals;

namespace Dream.Tests.Acceptance.Rendering;

/// <summary>Who is drawn: what they wear, the red flash and the hover rim.</summary>
internal sealed record LookActor(PlayerEquipmentVisuals Gear, float HitFlash = 0f, Vector3 Rim = default, int Id = 1);

/// <summary>
/// The figure renderer on a hidden context: the game's camera and noon light, a body in the rest pose at the middle of
/// a 1440 x 1024 framebuffer, and pictures of the middle of it, where the figure and all it holds are.
/// </summary>
internal sealed class LookStage : IDisposable
{
    private const int Width = 1440;
    private const int Height = 1024;
    private const int Crop = 384;           // chosen: the figure is about 110 px high; this holds a spear and a cape too
    private const int ShadowSide = 256;
    private const double LoadSeconds = 20;

    private static readonly Vector3 Body = new(0f, .5f, 0f);
    private static readonly Vector3 Centre = Body + HumanFigure.BodyCenterToFootOffset + new Vector3(0f, HumanFigure.TargetWorldHeight / 2f, 0f);

    private readonly Render _render = new(new GameSettings(new Vector2i(Width, Height)));
    private readonly Camera _camera = new(Vector3.Zero);
    private readonly Matrix4 _projection = IsometricView.CreateProjection(Width / (float)Height);
    private readonly LookPoses _poses = new();
    private readonly int _frame = GL.GenFramebuffer();
    private readonly int _colour = GL.GenRenderbuffer();
    private readonly int _depth = GL.GenRenderbuffer();
    private readonly int _shadowFrame = GL.GenFramebuffer();
    private readonly int _shadowDepth = GL.GenRenderbuffer();
    private FigureRenderer? _figure;

    public LookStage(IEquipmentCatalog catalog, Action<string>? log = null)
    {
        IsometricView.ResolveInto(Centre, _camera);
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _frame);
        Attach(_colour, RenderbufferStorage.Rgba16f, FramebufferAttachment.ColorAttachment0, Width, Height);
        Attach(_depth, RenderbufferStorage.DepthComponent32f, FramebufferAttachment.DepthAttachment, Width, Height);
        Assert.Equal(FramebufferErrorCode.FramebufferComplete, GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer));
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _shadowFrame);
        Attach(_shadowDepth, RenderbufferStorage.DepthComponent32f, FramebufferAttachment.DepthAttachment, ShadowSide, ShadowSide);
        GL.DrawBuffer(DrawBufferMode.None);
        GL.ReadBuffer(ReadBufferMode.None);
        Use(catalog, log);
    }

    /// <summary>A new figure renderer, so that nothing it kept of another catalogue stays.</summary>
    public void Use(IEquipmentCatalog catalog, Action<string>? log = null)
    {
        _figure?.Dispose();
        _figure = new FigureRenderer(catalog, _poses, log ?? (_ => { }));
    }

    /// <summary>One picture, once everything it needs is loaded. Fails at once when a figure is not drawn.</summary>
    public LookPicture Shoot(params LookActor[] actors)
    {
        Stopwatch clock = Stopwatch.StartNew();
        bool drawn = Frame(actors);
        // A first draw asks for the files; until they are there the renderer may draw nothing or a stand-in.
        while (ModelAssets.PendingCount > 0 || !drawn)
        {
            bool waiting = ModelAssets.PendingCount > 0;
            Assert.True(clock.Elapsed.TotalSeconds < LoadSeconds, $"{ModelAssets.PendingCount} model(s) still loading after {LoadSeconds} s");
            ModelAssets.PumpUploads(8);
            Thread.Sleep(5);
            drawn = Frame(actors);
            Assert.True(drawn || waiting || ModelAssets.PendingCount > 0, "FigureRenderer.Draw drew nothing");
        }

        return Read(_frame, Width, (Width - Crop) / 2, (Height - Crop) / 2, Crop, colour: true);
    }

    /// <summary>One frame of the game without waiting: true when every figure was drawn.</summary>
    public bool Frame(params LookActor[] actors)
    {
        foreach (LookActor actor in actors)
        {
            _poses.Publish(Key(actor), actor.HitFlash, Body);
        }

        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _frame);
        GL.Viewport(0, 0, Width, Height);
        Matrix4 view = _camera.GetViewMatrix();
        _render.SetFrameLighting(SkyModel.Evaluate(.5f).Lighting);
        _render.UploadFrameLighting(_camera);
        _render.BindWorldLighting();
        DepthPassState();
        GL.ClearColor(.1f, .1f, .12f, 1f);
        GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

        _figure!.ClearCasters();
        _figure.BeginFrame();
        bool all = true;
        foreach (LookActor actor in actors)
        {
            FigureRequest request = new(Key(actor), "look", HumanFigure.PlayerModelPath, actor.Gear, actor.Id,
                Silhouette: false, actor.Rim, _camera.Position);
            all &= _figure.Draw(_render.GetShader("enemy"), in view, in _projection, _camera.Position, in request);
        }

        return all;
    }

    /// <summary>
    /// The depth map of each shadow view after the last picture: the sun map and the four level faces of a fire, the
    /// fire standing two units from the figure so that the face looks at it. From straight above or below, legs are
    /// hidden by the body, so those two faces could not show them.
    /// </summary>
    public IReadOnlyList<(string Name, LookPicture Map)> ShadowViews()
    {
        List<(string, ShadowCasterView)> views = [];
        Vector3 sun = new Vector3(1f, 1f, .4f).Normalized();
        Matrix4 sunLight = Matrix4.LookAt(Centre + (sun * 10f), Centre, Vector3.UnitY)
            * Matrix4.CreateOrthographic(4f, 4f, 1f, 30f);
        Matrix4 identity = Matrix4.Identity;
        ViewFrustum sunFrustum = ShadowCasterSelection.SunFrustum(in sunLight);
        views.Add(("sun", new ShadowCasterView(in identity, in sunLight, in sunFrustum, Centre)));
        Matrix4 faceProjection = FireShadowAtlas.FaceProjection(.1f, 8f);
        for (int face = 0; face < FireShadowAtlas.FaceCount; face++)
        {
            Vector3 forward = FireShadowAtlas.Forward(face);
            if (MathF.Abs(forward.Y) > .5f)
            {
                continue;
            }

            Matrix4 faceView = FireShadowAtlas.FaceView(Centre - (forward * 2f), face);
            ViewFrustum frustum = ShadowCasterSelection.FireFaceFrustum(in faceView, in faceProjection);
            views.Add(($"fire face {face}", new ShadowCasterView(in faceView, in faceProjection, in frustum, Centre)));
        }

        List<(string, LookPicture)> maps = [];
        foreach ((string name, ShadowCasterView view) in views)
        {
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, _shadowFrame);
            GL.Viewport(0, 0, ShadowSide, ShadowSide);
            DepthPassState();
            GL.Clear(ClearBufferMask.DepthBufferBit);
            _figure!.DrawCasters(_render.GetShader(Render.ShadowDepthShaderName), in view);
            maps.Add((name, Read(_shadowFrame, ShadowSide, 0, 0, ShadowSide, colour: false)));
        }

        return maps;
    }

    public void Dispose()
    {
        _figure?.Dispose();
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        GL.DeleteFramebuffer(_frame);
        GL.DeleteFramebuffer(_shadowFrame);
        GL.DeleteRenderbuffer(_colour);
        GL.DeleteRenderbuffer(_depth);
        GL.DeleteRenderbuffer(_shadowDepth);
        _render.Dispose();
        ModelAssets.DisposeAll();
    }

    private static ActorKey Key(LookActor actor) => new(default, actor.Id);

    private static void DepthPassState()
    {
        GL.Enable(EnableCap.DepthTest);
        GL.DepthFunc(DepthFunction.Less);
        GL.DepthMask(true);
        GL.Disable(EnableCap.Blend);
        GL.Disable(EnableCap.ScissorTest);
    }

    private static void Attach(int buffer, RenderbufferStorage storage, FramebufferAttachment at, int width, int height)
    {
        GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, buffer);
        GL.RenderbufferStorage(RenderbufferTarget.Renderbuffer, storage, width, height);
        GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, at, RenderbufferTarget.Renderbuffer, buffer);
    }

    private static LookPicture Read(int frame, int frameWidth, int x, int y, int side, bool colour)
    {
        Debug.Assert(x + side <= frameWidth);
        GL.BindFramebuffer(FramebufferTarget.ReadFramebuffer, frame);
        float[] depth = new float[side * side];
        GL.ReadPixels(x, y, side, side, PixelFormat.DepthComponent, PixelType.Float, depth);
        float[] pixels = [];
        if (colour)
        {
            pixels = new float[side * side * 3];
            GL.ReadPixels(x, y, side, side, PixelFormat.Rgb, PixelType.Float, pixels);
        }

        return new LookPicture(side, side, pixels, depth);
    }

    /// <summary>Poses in the rest pose of the contract: joints at their rest positions, sockets on them.</summary>
    private sealed class LookPoses : IActorPoseSource
    {
        private readonly Dictionary<ActorKey, ActorPose> _poses = [];

        public int PendingClips => 0;

        public void Publish(ActorKey actor, float hitFlash, Vector3 body)
        {
            if (!_poses.TryGetValue(actor, out ActorPose? pose))
            {
                _poses[actor] = pose = new ActorPose(actor, HumanJoints.Count, HumanJoints.Sockets.Length);
                for (int i = 0; i < HumanJoints.Count; i++)
                {
                    pose.WritableJoints[i] = Matrix4.CreateTranslation(HumanJoints.RestPositions[i]);
                }

                for (int i = 0; i < HumanJoints.Sockets.Length; i++)
                {
                    HumanSocket socket = HumanJoints.Sockets[i];
                    pose.WritableSockets[i] = socket.Local * pose.WritableJoints[socket.Joint];
                }
            }

            Matrix4 model = Matrix4.CreateScale(HumanFigure.TargetWorldHeight / HumanFigure.RestHeight)
                * Matrix4.CreateTranslation(body + HumanFigure.BodyCenterToFootOffset);
            pose.Publish(in model, hitFlash, isDead: false, mainHandInLeft: false,
                new ActorAnimationReport("idle", 0f, 1f, null, 0f, 0f));
        }

        public bool TryGet(ActorKey actor, [NotNullWhen(true)] out ActorPose? pose) => _poses.TryGetValue(actor, out pose);
    }
}

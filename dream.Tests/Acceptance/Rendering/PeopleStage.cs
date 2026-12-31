using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Dream.Application;
using Dream.Client.Presentation;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Equipment;
using Dream.Rendering.Outfit;
using Dream.Rendering.Sky;
using Dream.Simulation.Players;
using Dream.Tests.Support;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit.Sdk;

namespace Dream.Tests.Acceptance.Rendering;

// Poses the tests set themselves, in the rest pose, or those of a motion system when one is given.
internal sealed class PeoplePoses : IActorPoseSource
{
    private readonly Dictionary<ActorKey, ActorPose> _poses = [];

    public IActorPoseSource? Motion { get; set; }

    public int PendingClips => Motion?.PendingClips ?? 0;

    public bool TryGet(ActorKey actor, [NotNullWhen(true)] out ActorPose? pose) =>
        Motion?.TryGet(actor, out pose) ?? _poses.TryGetValue(actor, out pose);

    // Publishing again gives the pose a new revision, so a renderer has a frame's work to do.
    public void Rest(ActorKey actor, Vector3 position)
    {
        if (!_poses.TryGetValue(actor, out ActorPose? pose))
        {
            pose = new ActorPose(actor, HumanJoints.Count, HumanJoints.Sockets.Length);
            for (int i = 0; i < HumanJoints.Count; i++)
            {
                pose.WritableJoints[i] = Matrix4.CreateTranslation(HumanJoints.RestPositions[i]);
            }

            for (int i = 0; i < HumanJoints.Sockets.Length; i++)
            {
                pose.WritableSockets[i] = HumanJoints.Sockets[i].Local * pose.WritableJoints[HumanJoints.Sockets[i].Joint];
            }

            _poses.Add(actor, pose);
        }

        Matrix4 model = Matrix4.CreateScale(HumanFigure.TargetWorldHeight / HumanFigure.RestHeight)
            * Matrix4.CreateTranslation(position + HumanFigure.BodyCenterToFootOffset);
        ActorAnimationReport report = new("rest", 0f, 1f, null, 0f, 0f);
        pose.Publish(in model, 0f, false, false, in report);
    }
}

// The new figure drawn into a 1440 x 1024 framebuffer of a hidden context, by day, through the game's camera.
internal sealed class PeopleStage : IDisposable
{
    public const int Width = 1440;
    public const int Height = 1024;

    private const int SettleFrames = 8;
    private static readonly TimeSpan LoadLimit = TimeSpan.FromSeconds(20);

    private readonly List<FigureRenderer> _figures = [];
    private readonly List<string> _log = [];
    private readonly int _framebuffer;
    private readonly int _colour;
    private readonly int _depth;
    private readonly Camera _camera = new(Vector3.Zero);

    private PeopleStage()
    {
        Render = new Render(new GameSettings(new Vector2i(Width, Height)));
        _colour = Target(PixelInternalFormat.Rgba16f, PixelFormat.Rgba);
        _depth = Target(PixelInternalFormat.DepthComponent32f, PixelFormat.DepthComponent);
        _framebuffer = GL.GenFramebuffer();
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, _colour, 0);
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, TextureTarget.Texture2D, _depth, 0);
        Figure = NewFigure(EquipmentCatalog.Shipped);
        Aim(Vector3.Zero);
    }

    public Render Render { get; }

    public PeoplePoses Poses { get; } = new();

    public FigureRenderer Figure { get; }

    public Matrix4 View { get; private set; }

    public Matrix4 Projection { get; } = IsometricView.CreateProjection((float)Width / Height);

    public static void Run(Action<PeopleStage> test) => HiddenGlContext.Run(() =>
    {
        using PeopleStage stage = new();
        test(stage);
    });

    public FigureRenderer NewFigure(IEquipmentCatalog catalog)
    {
        FigureRenderer figure = new(catalog, Poses, _log.Add);
        _figures.Add(figure);
        return figure;
    }

    public static FigureRequest Request(
        ActorKey actor, in PlayerEquipmentVisuals equipment = default, string body = HumanFigure.PlayerModelPath) =>
        new(actor, "people", body, equipment, actor.Id, Silhouette: false, Vector3.Zero, Vector3.Zero);

    public void Aim(Vector3 focus)
    {
        IsometricView.ResolveInto(focus, _camera);
        View = _camera.GetViewMatrix();
    }

    // Binds the framebuffer, clears it and uploads a clear noon.
    public void BeginPicture()
    {
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);
        GL.Viewport(0, 0, Width, Height);
        GL.Enable(EnableCap.DepthTest);
        GL.DepthMask(true);
        GL.DepthFunc(DepthFunction.Less);
        GL.ClearColor(0f, 0f, 0f, 1f);
        GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
        Render.SetFrameLighting(SkyModel.Evaluate(0.5f).Lighting);
        Render.UploadFrameLighting(_camera);
    }

    public bool DrawOne(FigureRenderer figure, in FigureRequest request) =>
        figure.Draw(Render.GetShader("enemy"), View, Projection, _camera.Position, in request);

    // Draws one frame of these figures; false when one of them was not drawn.
    public bool Frame(FigureRenderer figure, FigureRequest[] requests)
    {
        BeginPicture();
        figure.BeginFrame();
        bool all = true;
        foreach (FigureRequest request in requests)
        {
            all &= DrawOne(figure, in request);
        }

        return all;
    }

    // Draws until every model is loaded. A figure still not drawn a few frames later fails the test.
    public void Load(FigureRenderer figure, params FigureRequest[] requests)
    {
        Stopwatch clock = Stopwatch.StartNew();
        for (int settled = 0; ;)
        {
            bool all = Frame(figure, requests);
            ModelAssets.PumpUploads(8);
            settled = ModelAssets.PendingCount == 0 ? settled + 1 : 0;
            if (settled >= SettleFrames)
            {
                if (!all)
                {
                    throw new XunitException(
                        $"FigureRenderer.Draw drew nothing for {requests[0].BodyPath} of {requests[0].Actor}. Log: {string.Join("; ", _log)}");
                }

                return;
            }

            if (clock.Elapsed > LoadLimit)
            {
                throw new XunitException($"{ModelAssets.PendingCount} model(s) still loading after {LoadLimit.TotalSeconds:0} s");
            }

            Thread.Sleep(1);
        }
    }

    // The picture of these figures with the shipped catalogue, or with the given renderer.
    public PeoplePicture Picture(params FigureRequest[] requests) => Picture(Figure, requests);

    public PeoplePicture Picture(FigureRenderer figure, params FigureRequest[] requests)
    {
        Load(figure, requests);
        Frame(figure, requests);
        return Read();
    }

    // What the framebuffer holds now.
    public PeoplePicture Read()
    {
        byte[] colour = new byte[Width * Height * 3];
        float[] depth = new float[Width * Height];
        GL.PixelStore(PixelStoreParameter.PackAlignment, 1);
        GL.ReadPixels(0, 0, Width, Height, PixelFormat.Rgb, PixelType.UnsignedByte, colour);
        GL.ReadPixels(0, 0, Width, Height, PixelFormat.DepthComponent, PixelType.Float, depth);
        return new PeoplePicture(colour, depth);
    }

    public void Dispose()
    {
        _figures.ForEach(figure => figure.Dispose());
        Render.Dispose();
        ModelAssets.DisposeAll();
        GL.DeleteFramebuffer(_framebuffer);
        GL.DeleteTexture(_colour);
        GL.DeleteTexture(_depth);
    }

    private static int Target(PixelInternalFormat internalFormat, PixelFormat format)
    {
        int texture = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2D, texture);
        GL.TexImage2D(TextureTarget.Texture2D, 0, internalFormat, Width, Height, 0, format, PixelType.Float, IntPtr.Zero);
        GL.BindTexture(TextureTarget.Texture2D, 0);
        return texture;
    }
}

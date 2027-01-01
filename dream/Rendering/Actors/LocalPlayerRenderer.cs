using Dream.Client.Presentation;
using Dream.Rendering.Contracts;
using Dream.Rendering.Outfit;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Dream.Rendering.Core;
using Dream.Rendering.Models;
using Dream.Rendering.Shadows;
using Dream.Simulation.Players;

namespace Dream.Rendering.Actors;

// What the local player's animation needs besides its pose: the held items, and the events and
// movement the play scene knows. The scene sets it once per frame before the actors draw
// (LocalPlayerRenderer.SetFrameInputs); the Draw signature stays the pose alone.
public readonly record struct LocalPlayerFrameInputs(
    PlayerEquipmentVisuals Equipment,
    bool IsAlive,
    float HorizontalSpeed,
    bool Airborne,
    int AttackSerial,
    int HitSerial,
    // The scene's smoothed travel direction (LocalPlayerRenderPose.TravelDirection); zero when not moving.
    Vector3 TravelDirection = default,
    // Counts accepted MeleeArc skill swings (the scene bumps it when the cast is accepted); a new value plays the cleave clip.
    int SkillSwingSerial = 0);

// Hands one actor of the new figure to the renderer that draws it; false when nothing was drawn.
internal delegate bool FigureHandOver(Camera camera, in FigureRequest request);

public sealed class LocalPlayerRenderer : IDisposable
{
    private const int LocalActorId = 0;

    private readonly Render _render;
    private readonly PlayerAnimationClipTracker _clipTracker = new();
    private readonly PlayerAnimationStateMachine _machine = new();
    private readonly PlayerPoseLayers _layers = new();
    private readonly HeldWeaponRenderer _heldWeapons = new();
    private readonly WornArmourRenderer _wornArmour = new();
    private readonly ShadowActorCasters _casters = new();
    private LocalPlayerFrameInputs _inputs = new(default, true, 0f, false, 0, 0);
    private AnimatedModelInstanceHandle? _model;
    private Matrix4 _lastModelMatrix = Matrix4.Identity;
    private bool _hasDrawn;
    private bool _hasFlame;
    private Vector3 _flameModelPoint;
    private bool _disposed;

    private readonly bool _newFigure;
    private readonly FigureHandOver _handOver;

    public LocalPlayerRenderer(Render render)
        : this(render, FigureSwitch.UseNew, render.DrawFigure)
    {
    }

    // The figure and where its requests go, as values, so that Draw runs without a GL context.
    internal LocalPlayerRenderer(Render render, bool newFigure, FigureHandOver handOver)
    {
        _render = render;
        _newFigure = newFigure;
        _handOver = handOver;
    }

    public void SetFrameInputs(in LocalPlayerFrameInputs inputs)
    {
        _inputs = inputs;
    }

    // The player the last Draw put on screen, drawn depth-only into a shadow map (see ShadowActorCasters). The worn and
    // held items are separate geometry drawn by their own renderers and do not cast.
    public int DrawCasters(in ShadowCasterView view) => _casters.Draw(_render, in view);

    public void ClearCasters() => _casters.Clear();

    // The actor id the local player's held light carries as its flicker seed (PlayScene sets it each frame): the fire
    // shadow pass keeps this body out of that light's own tiles. 0 until set, which excludes nothing.
    public int HeldLightActorId { get; set; }

    // The flame of the held light in the model's own space, as the last Draw posed it; false when the last Draw
    // did not run (first person, model not loaded) or the figure holds no lit item.
    public bool TryGetHeldFlameModelPoint(out Vector3 modelPoint)
    {
        modelPoint = _flameModelPoint;
        return _hasFlame;
    }

    // Forgets the recorded flame point: called on frames Draw does not run (first person), so a later switch back to
    // third person cannot place the light from a point recorded before the switch.
    public void ClearHeldFlame()
    {
        _hasFlame = false;
        _flameModelPoint = default;
    }

    // The animation frame the last Draw selected, and the raw travel-minus-facing delta it was
    // selected from. The capture's status line logs them (acceptance M6): without this the chosen
    // clip is nowhere in the output, so "the state machine selects by C2" could only be DERIVED
    // from the logged axes plus a reading of ResolveWalkClip - which would not catch a machine that
    // computed the right sector and then played the wrong clip. Null until the player has been
    // drawn (Draw runs in third person only, and not before the model is uploaded).
    public PlayerAnimationFrame? LastAnimationFrame { get; private set; }

    public float LastRawLegTwistRadians { get; private set; }

    public void Draw(LocalPlayerPresentationState localPlayer, Camera camera, float deltaTime, bool silhouette = false)
    {
        _casters.Clear();
        _hasFlame = false;
        if (_disposed)
        {
            return;
        }

        // The new figure has one renderer for every actor; this one only says who is to be drawn, and how.
        if (_newFigure)
        {
            FigureRequest request = FigureRequestFor(_inputs.Equipment, HeldLightActorId, silhouette);
            _handOver(camera, in request);
            return;
        }

        // Draw runs only when third person is shown, so the player's instance is requested on
        // the first such draw and kept afterwards. The shared player model loads in the
        // background; skip the draw until it is uploaded. The clip is applied (and recorded) only
        // once the instance exists.
        _model ??= ModelAssets.RequestPlayerInstance();
        if (!_model.TryGet(out AnimatedModel? model, out AnimatedModelInstance? instance))
        {
            return;
        }

        PlayerRenderState renderState = PlayerRenderState.CreateLocal(
            localPlayer.Position,
            localPlayer.Facing,
            localPlayer.IsMoving);

        // Moving comes from the render pose (tick speed with hysteresis, see
        // LocalPlayerRenderSmoother); how fast is the body's, when it reports any. With no usable
        // speed the fallback assumes a WALK - ReferenceWalkSpeed is the walk clip's authored speed, so the
        // body plays the walk cycle at its authored rate rather than guessing at a faster gait.
        float speed = !localPlayer.IsMoving
            ? 0f
            : _inputs.HorizontalSpeed > PlayerAnimationStateMachine.MovingSpeedThreshold
                ? _inputs.HorizontalSpeed
                : PlayerAnimationStateMachine.ReferenceWalkSpeed;
        PlayerEquipmentVisuals equipment = _inputs.Equipment;
        PlayerAnimationInputs animationInputs = new(
            _inputs.IsAlive,
            speed,
            _inputs.Airborne,
            _inputs.AttackSerial,
            _inputs.HitSerial,
            equipment.MainHand is not null,
            equipment.OffHand is not null,
            WeaponMeshCatalog.IsRanged(equipment.MainHand),
            PlayerAnimationStateMachine.LegTwist(
                localPlayer.Facing.X, localPlayer.Facing.Z, _inputs.TravelDirection.X, _inputs.TravelDirection.Z),
            _inputs.SkillSwingSerial);
        _lastModelMatrix = renderState.ModelMatrix;
        _hasDrawn = true;
        PlayerAnimationFrame frame = _machine.Update(in animationInputs, deltaTime);
        LastAnimationFrame = frame;
        LastRawLegTwistRadians = animationInputs.LegTwistRadians;
        _clipTracker.ApplyFrame(LocalActorId, in frame, instance);
        instance.Update(deltaTime);
        _layers.Update(instance, in frame);
        _hasFlame = HeldWeaponRenderer.TryGetFlameModelPoint(instance, _layers, in equipment, out _flameModelPoint);

        Shader shader = _render.GetShader(renderState.ShaderName);
        model.FigurePaint = Look.DressedPaint.Of(model.MeanSurfacePaint, in equipment);
        if (silhouette)
        {
            // Silhouette first: the parts of the player the world hides, bright and flat enough to
            // read. Depth is not written, so the normal pass below still sorts itself.
            GL.DepthFunc(DepthFunction.Greater);
            GL.DepthMask(false);
            shader.Use();
            shader.SetVector3("uActorTintOffset", new Vector3(0.5f, 2f, 6f));
            // AnimatedModel.BindProgram is the only thing that uploads the tint to the MASK variant,
            // and it uploads the model's own value: without this a MASK part draws untinted.
            model.ActorTintOffset = new Vector3(0.5f, 2f, 6f);
            model.BeginRender(shader, camera.GetViewMatrix(), _render.ProjectionMatrix, enableCulling: true);
            model.RenderPrepared(shader, instance, renderState.ModelMatrix, _layers.Overrides);
            model.EndRender();
            _heldWeapons.Draw(shader, camera, _render.ProjectionMatrix, instance, _layers, in equipment, renderState.ModelMatrix);
            _wornArmour.Draw(shader, camera, _render.ProjectionMatrix, instance, _layers, in equipment, renderState.ModelMatrix);
            shader.Use();
            shader.SetVector3("uActorTintOffset", Vector3.Zero);
            model.ActorTintOffset = Vector3.Zero;
            GL.DepthMask(true);
            GL.DepthFunc(DepthFunction.Less);
        }

        bool flashing = frame.HitFlinch > 0.01f;
        if (flashing)
        {
            shader.Use();
            shader.SetVector3("uActorTintOffset", PlayerPoseLayers.HitFlashOffset(frame.HitFlinch));
            model.ActorTintOffset = PlayerPoseLayers.HitFlashOffset(frame.HitFlinch);
        }

        model.BeginRender(shader, camera.GetViewMatrix(), _render.ProjectionMatrix, enableCulling: false);
        model.RenderPrepared(shader, instance, renderState.ModelMatrix, _layers.Overrides);
        model.EndRender();
        _casters.Add(model, instance, renderState.ModelMatrix, _layers.Overrides, HeldLightActorId);
        _heldWeapons.Draw(shader, camera, _render.ProjectionMatrix, instance, _layers, in equipment, renderState.ModelMatrix);
        _wornArmour.Draw(shader, camera, _render.ProjectionMatrix, instance, _layers, in equipment, renderState.ModelMatrix);
        if (flashing)
        {
            shader.Use();
            shader.SetVector3("uActorTintOffset", Vector3.Zero);
            model.ActorTintOffset = Vector3.Zero;
        }
    }

    private static FigureRequest FigureRequestFor(PlayerEquipmentVisuals equipment, int heldLightActorId, bool silhouette) =>
        new(
            new ActorKey(ActorKind.LocalPlayer, LocalActorId), null, HumanFigure.PlayerModelPath, equipment,
            heldLightActorId, silhouette, Vector3.Zero, Vector3.Zero);

    // The corners of every worn and held box the last Draw put on screen, in world space, appended to
    // corners; modelMatrix is the model matrix those boxes were drawn under (returned so the caller can
    // tell how far the figure has moved since). False when nothing has been drawn yet. The capture's
    // actorbox unions these with the authored bounds: armour is separate geometry and stands outside
    // them. Computed on demand from the retained pose, so a frame that logs no box pays nothing.
    public bool TryAppendDrawnEquipmentCorners(List<Vector3> corners, out Matrix4 modelMatrix)
    {
        modelMatrix = _lastModelMatrix;
        if (_disposed || !_hasDrawn || _model is null || !_model.TryGet(out _, out AnimatedModelInstance? instance))
        {
            return false;
        }

        PlayerEquipmentVisuals equipment = _inputs.Equipment;
        HeldWeaponRenderer.AppendCorners(instance, _layers, in equipment, _lastModelMatrix, corners);
        WornArmourRenderer.AppendCorners(instance, _layers, in equipment, _lastModelMatrix, corners);
        return true;
    }

    // The player's instance handle is a per-instance request, so this renderer owns it: disposing
    // it drops the instance. Draw never requests after Dispose. The shared ModelAssets player
    // model is never disposed here.
    public void Dispose()
    {
        _disposed = true;
        AnimatedModelInstanceHandle? model = _model;
        _model = null;
        _heldWeapons.Dispose();
        _wornArmour.Dispose();
        model?.Dispose();
    }
}

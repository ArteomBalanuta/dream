using Dream.Rendering.Actors;
using Dream.Rendering.Core;
using Dream.Rendering.Models;
using Dream.Rendering.Shadows;
using Dream.Simulation.Inventory;
using OpenTK.Mathematics;

namespace Dream.Rendering.Drops;

// Draws the ground items as their category models (GroundDropCatalog) with the actors' lit program, each on a flat
// rarity ring tinted through uActorTintOffset. Shaped like PropRenderer: rigid models, no sorting beyond one run
// per model, a model that has not decoded yet is skipped this frame and appears when it is. A model whose decode
// failed draws as the sack instead, so a drop is never invisible.
public sealed class GroundDropRenderer
{
    private const string ShaderName = "enemy";
    private const string TintUniformName = "uActorTintOffset";

    private readonly Render _render;
    private readonly List<GroundDropInstance> _drops = new();
    private readonly bool[] _faultLogged = new bool[GroundDropCatalog.ModelCount];
    private bool _preloaded;

    public GroundDropRenderer(Render render)
    {
        _render = render;
    }

    // The drops the last Draw collected (the shadow pass reuses them), and how many it submitted.
    public IReadOnlyList<GroundDropInstance> Drops => _drops;

    public int LastDrawnCount { get; private set; }

    // The item the world hover rests on (item instance id): its model draws with the villagers' lift and rim.
    // Its rarity ring keeps its own tint, so the colour still tells the tier.
    public long? HighlightItemId { get; set; }

    public void Draw(Dream.Simulation.Players.Camera camera, Dream.Client.Replication.ClientGroundItemCache ground, Vector3 focus)
    {
        LastDrawnCount = 0;
        Matrix4 view = camera.GetViewMatrix();
        Matrix4 projection = _render.ProjectionMatrix;
        ViewFrustum frustum = ViewFrustum.FromViewAndProjection(view, projection);
        GroundDropLayout.Collect(ground, focus, in frustum, _drops);
        if (_drops.Count == 0)
        {
            return;
        }

        Preload();
        Shader shader = _render.GetShader(ShaderName);
        // The enemy pass leaves whatever tint and rim its last actor had on the shared uniforms.
        NpcModelRenderer.ZeroTint(shader);
        try
        {
            int cursor = 0;
            while (cursor < _drops.Count)
            {
                GroundDropModel model = _drops[cursor].Model;
                int end = cursor;
                while (end < _drops.Count && _drops[end].Model == model)
                {
                    end++;
                }

                if (TryGetModel(model, out AnimatedModel? mesh))
                {
                    mesh.BeginRender(shader, view, projection, enableCulling: false);
                    try
                    {
                        for (int i = cursor; i < end; i++)
                        {
                            GroundDropInstance d = _drops[i];
                            if (ActorHighlight.IsHoveredItem(HighlightItemId, d.ItemInstanceId))
                            {
                                DrawHovered(mesh, shader, ItemMatrix(in d), camera.Position);
                            }
                            else
                            {
                                mesh.RenderPrepared(shader, ItemMatrix(in d));
                            }

                            LastDrawnCount++;
                        }
                    }
                    finally
                    {
                        mesh.EndRender();
                    }
                }

                cursor = end;
            }

            DrawRings(shader, view, projection);
        }
        finally
        {
            NpcModelRenderer.ZeroTint(shader);
        }
    }

    // One item with the hover's lift and rim, both put back to zero right after: the next item of the run shares
    // the program and the model.
    private static void DrawHovered(AnimatedModel mesh, Shader shader, Matrix4 matrix, Vector3 eye)
    {
        Vector4 rim = new(ActorHighlight.Rim, ActorHighlight.RimFill);
        mesh.ActorTintOffset = ActorHighlight.Lift;
        mesh.ActorRim = rim;
        mesh.ActorRimEye = eye;
        shader.SetVector3(TintUniformName, ActorHighlight.Lift);
        shader.SetVector4(NpcModelRenderer.RimUniformName, rim);
        shader.SetVector3(NpcModelRenderer.RimEyeUniformName, eye);
        try
        {
            mesh.RenderPrepared(shader, matrix);
        }
        finally
        {
            mesh.ActorTintOffset = Vector3.Zero;
            mesh.ActorRim = Vector4.Zero;
            NpcModelRenderer.ZeroTint(shader);
        }
    }

    // The shadow caster counterpart of Draw: the items only, depth-only, from the drops Draw collected last frame.
    // The rings are flat and shadowless. Returns the number of items drawn.
    public int DrawCasters(in ShadowCasterView view)
    {
        if (_drops.Count == 0)
        {
            return 0;
        }

        Shader? shader = null;
        int drawn = 0;
        int cursor = 0;
        while (cursor < _drops.Count)
        {
            GroundDropModel model = _drops[cursor].Model;
            int end = cursor;
            while (end < _drops.Count && _drops[end].Model == model)
            {
                end++;
            }

            AnimatedModel? mesh = null;
            bool begun = false;
            try
            {
                for (int i = cursor; i < end; i++)
                {
                    GroundDropInstance d = _drops[i];
                    GroundDropLayout.Bounds(d.Position, out Vector3 min, out Vector3 max);
                    if (!view.Accepts(min, max))
                    {
                        continue;
                    }

                    if (!begun)
                    {
                        if (!TryGetModel(model, out mesh))
                        {
                            break;
                        }

                        shader ??= _render.GetShader(Render.ShadowDepthShaderName);
                        mesh.BeginDepthRender(shader, view.View, view.Projection);
                        begun = true;
                    }

                    mesh!.RenderPrepared(shader!, ItemMatrix(in d));
                    drawn++;
                }
            }
            finally
            {
                if (begun)
                {
                    mesh!.EndRender();
                }
            }

            cursor = end;
        }

        return drawn;
    }

    private void DrawRings(Shader shader, Matrix4 view, Matrix4 projection)
    {
        if (!ModelAssets.TryGet(GroundDropCatalog.RingPath, out AnimatedModel? ring))
        {
            return;
        }

        ring.BeginRender(shader, view, projection, enableCulling: false);
        try
        {
            ItemRarity current = ItemRarity.Common;
            shader.SetVector3(TintUniformName, GroundDropCatalog.RingTintOffset(current));
            for (int i = 0; i < _drops.Count; i++)
            {
                GroundDropInstance d = _drops[i];
                if (d.Rarity != current)
                {
                    current = d.Rarity;
                    shader.SetVector3(TintUniformName, GroundDropCatalog.RingTintOffset(current));
                }

                float scale = GroundDropCatalog.RingScale(new GroundDropVisual(d.Model, d.Scale));
                Vector3 at = d.Position + new Vector3(0f, GroundDropLayout.RingLift(d.ItemInstanceId), 0f);
                ring.RenderPrepared(shader, Matrix4.CreateScale(scale) * Matrix4.CreateTranslation(at));
            }
        }
        finally
        {
            ring.EndRender();
        }
    }

    // Scale, then yaw, then translation: the same matrix in the visible and the shadow pass.
    private static Matrix4 ItemMatrix(in GroundDropInstance d) =>
        Matrix4.CreateScale(d.Scale) *
        Matrix4.CreateRotationY(MathHelper.DegreesToRadians(d.YawDegrees)) *
        Matrix4.CreateTranslation(d.Position);

    private bool TryGetModel(GroundDropModel model, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out AnimatedModel? mesh)
    {
        string path = GroundDropCatalog.ModelPath(model);
        if (ModelAssets.TryGet(path, out mesh))
        {
            return true;
        }

        if (model != GroundDropModel.Sack && ModelAssets.IsFailed(path))
        {
            if (!_faultLogged[(int)model])
            {
                _faultLogged[(int)model] = true;
                Console.WriteLine($"[render-fault] drops model failed to load: {path}; drawing the sack");
            }

            return ModelAssets.TryGet(GroundDropCatalog.ModelPath(GroundDropModel.Sack), out mesh);
        }

        return false;
    }

    private void Preload()
    {
        if (_preloaded)
        {
            return;
        }

        string[] paths = new string[GroundDropCatalog.ModelCount + 1];
        for (int i = 0; i < GroundDropCatalog.ModelCount; i++)
        {
            paths[i] = GroundDropCatalog.ModelPath((GroundDropModel)i);
        }

        paths[GroundDropCatalog.ModelCount] = GroundDropCatalog.RingPath;
        ModelAssets.Preload(paths);
        _preloaded = true;
    }
}

using Dream.Client.Replication;
using Dream.Rendering.Actors;
using Dream.Rendering.Drops;
using Dream.Rendering.Hud;
using Dream.Rendering.Shadows;
using Dream.Rendering.Ui;
using Dream.Simulation.Players;
using OpenTK.Mathematics;

namespace Dream.Rendering.Core;

// Ground items and NPCs (M3): the item models and the villagers in the world pass and their clickable labels in the
// classic HUD. The scene calls DrawWorldEntities once a frame; the HUD pass then reads what it left.
public partial class Render
{
    private GroundDropRenderer? _groundDropRenderer;
    private NpcModelRenderer? _npcModelRenderer;
    private readonly List<WorldEntityLabel> _worldEntityLabels = new();
    private ClientGroundItemCache? _entityGround;
    private ClientNpcCache? _entityNpcs;
    private Vector3 _entityPlayerPosition;
    private int _entityLocalActorId;
    private ulong _entityServerTick;
    private HoverTargetId _entityInteractTarget;

    // The vendor window's state, drawn by the classic HUD; set with DrawWorldEntities.
    public VendorHudState? Vendor { get; private set; }

    // Ground items the last DrawWorldEntities submitted.
    public int LastGroundDropCount => _groundDropRenderer?.LastDrawnCount ?? 0;

    // The ground items' models, created on the first frame that draws them.
    public GroundDropRenderer Drops => _groundDropRenderer ??= new GroundDropRenderer(this);

    // The ground item the world hover rests on (its item instance id): its model draws lifted.
    public long? HighlightGroundItemId { get; set; }

    // The villagers' models, created on the first frame that draws them (a field initializer
    // cannot see `this`, and Render's constructor does not need one more renderer).

    public NpcModelRenderer Npcs => _npcModelRenderer ??= new NpcModelRenderer(this);

    // Draws the villagers' models, the ground items' models, and remembers what the HUD
    // labels need. deltaTime is this frame's dt: each villager's clip advances by it exactly once.
    public void DrawWorldEntities(
        Camera camera,
        ClientGroundItemCache ground,
        ClientNpcCache npcs,
        VendorHudState vendor,
        Vector3 playerPosition,
        int localActorId,
        ulong serverTick,
        HoverTargetId interactTarget,
        float deltaTime)
    {
        _entityGround = ground;
        _entityNpcs = npcs;
        Vendor = vendor;
        _entityPlayerPosition = playerPosition;
        _entityLocalActorId = localActorId;
        _entityServerTick = serverTick;
        _entityInteractTarget = interactTarget;

        Npcs.Draw(camera, npcs, deltaTime);

        Drops.HighlightItemId = HighlightGroundItemId;
        Drops.Draw(camera, ground, FogOrigin ?? camera.Position);
    }

    // The ground items as shadow casters: the drops DrawWorldEntities collected last frame, depth-only (no rings).
    // Returns the items drawn.
    internal int DrawShadowGroundItems(in ShadowCasterView view) => Drops.DrawCasters(in view);

    // Projects the ground-item and NPC labels into the classic HUD's label list.
    private void AppendEconomyLabels(Camera camera)
    {
        if (_entityGround is null || _entityNpcs is null)
        {
            return;
        }

        List<WorldEntityLabel> labels = _worldEntityLabels;
        labels.Clear();
        WorldEntityRenderer.CollectLabels(
            _entityGround, _entityNpcs, _entityPlayerPosition, _entityLocalActorId, _entityServerTick, _entityInteractTarget, labels);
        for (int i = 0; i < labels.Count; i++)
        {
            WorldEntityLabel label = labels[i];
            if (TryProjectWorldToScreen(camera, label.WorldAnchor, out System.Numerics.Vector2 screen))
            {
                _classicLabels.Add(new HudWorldLabel(
                    new Vector2(screen.X, screen.Y), label.Name, label.Sub, label.Click, label.Tier, label.Dim));
            }
        }
    }

    // Adds what the classic frame picked in a ground label or the vendor window.
    private HudInteractionRequest MergeEconomyRequest(HudInteractionRequest request)
    {
        HudEconomyRequest picked = _classicSurface?.TakeEconomyRequests() ?? default;
        return picked.IsEmpty
            ? request
            : request with
            {
                GroundPickupId = picked.GroundPickupId,
                InteractActorId = picked.InteractActorId,
                Vendor = picked.Vendor,
                CloseVendor = picked.CloseVendor
            };
    }
}

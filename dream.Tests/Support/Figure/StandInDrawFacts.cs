using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Support.Figure;

// IActorDrawFacts without a renderer: a test says what is lit, solved and drawn. The three questions
// allocate nothing once the caller's list has grown.
internal sealed class StandInDrawFacts : IActorDrawFacts
{
    private readonly Dictionary<string, Vector3> _flames = new(StringComparer.Ordinal);
    private readonly HashSet<ActorKey> _solved = [];
    private readonly Dictionary<ActorKey, Drawing> _drawn = [];

    // This held item is lit, in whichever hand it is, from now on.
    public void Flame(string visualId, Vector3 point) => _flames[visualId] = point;

    // Solved in this frame, not drawn.
    public void Pose(ActorKey actor) => _solved.Add(actor);

    // Solved and drawn in this frame.
    public void Draw(ActorKey actor, in Matrix4 modelMatrix, in ActorAnimationReport report, params ReadOnlySpan<Box3> boxes)
    {
        Vector3[] corners = new Vector3[boxes.Length * 8];
        for (int i = 0; i < corners.Length; i++)
        {
            Box3 box = boxes[i / 8];
            corners[i] = new Vector3(
                (i & 1) == 0 ? box.Min.X : box.Max.X,
                (i & 2) == 0 ? box.Min.Y : box.Max.Y,
                (i & 4) == 0 ? box.Min.Z : box.Max.Z);
        }

        Pose(actor);
        _drawn[actor] = new Drawing(corners, modelMatrix, report);
    }

    // A new frame: nobody is solved or drawn in it yet.
    public void NextFrame()
    {
        _solved.Clear();
        _drawn.Clear();
    }

    public bool TryGetFlamePoint(ActorKey actor, string? identity, in PlayerEquipmentVisuals shown, out Vector3 point)
    {
        point = default;
        return _solved.Contains(actor)
            && (TryGetLit(shown.OffHand, out point) || TryGetLit(shown.MainHand, out point));
    }

    public bool TryAppendBounds(ActorKey actor, List<Vector3> corners, out Matrix4 modelMatrix)
    {
        if (!_drawn.TryGetValue(actor, out Drawing drawing))
        {
            modelMatrix = Matrix4.Identity;
            return false;
        }

        // One by one: AddRange of an array goes through an interface and is not sure to stay free.
        foreach (Vector3 corner in drawing.Corners)
        {
            corners.Add(corner);
        }

        modelMatrix = drawing.ModelMatrix;
        return true;
    }

    public bool TryGetAnimation(ActorKey actor, out ActorAnimationReport report)
    {
        bool drawn = _drawn.TryGetValue(actor, out Drawing drawing);
        report = drawing.Report;
        return drawn;
    }

    private bool TryGetLit(string? visualId, out Vector3 point)
    {
        point = default;
        return visualId is not null && _flames.TryGetValue(visualId, out point);
    }

    private readonly record struct Drawing(Vector3[] Corners, Matrix4 ModelMatrix, ActorAnimationReport Report);
}

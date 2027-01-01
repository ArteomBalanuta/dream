using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Shadows;
using OpenTK.Mathematics;

namespace Dream.Rendering.Outfit;

// Copies of the figures drawn last, for the shadow passes of the next frame: the meshes, body mask and
// palette of the visible pass. One record per actor. Records are reused.
internal sealed class FigureCasters
{
    private sealed class Record
    {
        internal ActorKey Actor;
        internal int Owner;
        internal Matrix4 Root;          // rig space to world, moved with the pose's root
        internal readonly Matrix4[] Palette = new Matrix4[HumanJoints.Count];
        internal readonly FigurePieces Pieces = new();
    }

    private Record?[] _records = new Record?[64];
    private int _count;

    internal void Add(ActorKey actor, int owner, in Matrix4 root, ReadOnlySpan<Matrix4> palette, FigurePieces pieces)
    {
        int at = IndexOf(actor);
        if (at < 0)
        {
            if (_count == _records.Length)
            {
                Array.Resize(ref _records, _count * 2);
            }

            at = _count++;
        }

        Record record = _records[at] ??= new Record();
        record.Actor = actor;
        record.Owner = owner;
        record.Root = root;
        palette.CopyTo(record.Palette);
        record.Pieces.CopyFrom(pieces);
    }

    internal void Remove(ActorKey actor)
    {
        int at = IndexOf(actor);
        if (at >= 0)
        {
            int last = --_count;
            (_records[at], _records[last]) = (_records[last], _records[at]);
        }
    }

    internal void Clear() => _count = 0;

    internal void Draw(IActorMeshes meshes, Shader depth, in ShadowCasterView view)
    {
        bool viewSet = false;
        for (int i = 0; i < _count; i++)
        {
            Record record = _records[i]!;
            if (ShadowActorCasters.IsExcluded(record.Owner, view.ExcludeOwner))
            {
                continue;
            }

            (Vector3 min, Vector3 max) = ShadowCasterSelection.ActorBounds(in record.Root);
            if (!view.Accepts(min, max))
            {
                continue;
            }

            // The meshes' depth pass takes no matrices of the light; they are set on the program here.
            if (!viewSet)
            {
                depth.Use();
                depth.SetMatrix4("view", view.View);
                depth.SetMatrix4("projection", view.Projection);
                viewSet = true;
            }

            try
            {
                meshes.BeginDepth(depth, record.Palette);
                FigurePieces pieces = record.Pieces;
                for (int piece = 0; piece < pieces.Count; piece++)
                {
                    meshes.DrawDepth(pieces.Mesh(piece), in pieces.Model(piece), pieces.HiddenOf(piece));
                }
            }
            finally
            {
                meshes.End();
            }
        }
    }

    private int IndexOf(ActorKey actor)
    {
        for (int i = 0; i < _count; i++)
        {
            if (_records[i]!.Actor == actor)
            {
                return i;
            }
        }

        return -1;
    }
}

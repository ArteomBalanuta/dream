using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Models;
using OpenTK.Mathematics;

namespace Dream.Rendering.Outfit;

internal sealed class ActorMesh : IDisposable
{
    internal ActorMesh(AnimatedModelData.Vertex[] vertices, int[] indices, (string Name, int First, int Count)[] regions,
        DecodedTexture baseColour, DecodedTexture surface, DecodedTexture? glow, bool skinned, bool cullBack)
    {
    }

    public Vector3 Min { get; }

    public Vector3 Max { get; }

    internal void Draw(in Matrix4 model, BodyRegions hidden, in EquipmentTint tint, Vector3 tintOffset, Vector3 rim, Vector3 rimEye)
    {
    }

    internal void DrawDepth(in Matrix4 model, BodyRegions hidden)
    {
    }

    public void Dispose()
    {
    }
}

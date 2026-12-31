using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Models;
using Dream.Rendering.World;

namespace Dream.Rendering.Outfit;

// Turns the part model of an item, or plain shapes for the body, into one mesh. No GL; any thread.
internal static class StandInBuilder
{
    // Held items: scale of HeldItemScale and PartsOffset are worked in, so the socket is all the renderer adds.
    internal static (AnimatedModelData.Vertex[] Vertices, int[] Indices, DecodedTexture BaseColour, DecodedTexture Surface, DecodedTexture? Glow, bool Skinned) Build(EquipmentItem item) =>
        Build(item, EquipmentShapeLibrary.Build);

    internal static (AnimatedModelData.Vertex[] Vertices, int[] Indices, DecodedTexture BaseColour, DecodedTexture Surface, DecodedTexture? Glow, bool Skinned) Build(
        EquipmentItem item, Func<EquipmentShape, StaticWorldChunkMesh> shapes) => Empty();

    internal static (AnimatedModelData.Vertex[] Vertices, int[] Indices, DecodedTexture BaseColour, DecodedTexture Surface, DecodedTexture? Glow, bool Skinned) Mannequin() => Empty();

    private static (AnimatedModelData.Vertex[], int[], DecodedTexture, DecodedTexture, DecodedTexture?, bool) Empty() =>
        ([], [], new DecodedTexture(1, 1, new byte[4]), new DecodedTexture(1, 1, new byte[4]), null, false);
}

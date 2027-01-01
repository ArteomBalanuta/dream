using Dream.Rendering.Core;
using Dream.Rendering.Models;

namespace Dream.Rendering.Outfit;

// One actor asset as read from its file. Joint numbers are those of HumanJoints, texture coordinates and
// texture rows are flipped as for every other model, and Regions counts indices, not triangles.
internal sealed record ActorMeshData(
    string Kind,
    AnimatedModelData.Vertex[] Vertices,
    int[] Indices,
    (string Name, int First, int Count)[] Regions,
    DecodedTexture BaseColour,
    DecodedTexture Surface,
    DecodedTexture? Glow);

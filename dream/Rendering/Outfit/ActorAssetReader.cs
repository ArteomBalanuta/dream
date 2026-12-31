namespace Dream.Rendering.Outfit;

// Reads one actor asset (GLB) as tools/ui-assets/contracts/actor_asset.json describes it.
internal static class ActorAssetReader
{
    internal const int Version = 1;
    internal const string MarkerKey = "dreamActor";
    internal const string RegionsKey = "dreamRegions";
    internal const int MaxFileBytes = 16_000_000;
    internal const int MaxVertices = 40_000;
    internal const int MaxTriangles = 60_000;
    internal const int MaxTexturePixels = 512;
    internal const int MaxTextures = 2;
    internal const int MaxGlowMaps = 1;
    internal const int MaxJoints = 64;
    internal const int MaxRegions = 32;
    internal const float InverseBindTolerance = .0005f;
    internal const float WeightSumTolerance = .01f;

    internal static readonly (string Name, bool Skinned, int MaxPrimitives, bool Regions)[] Kinds =
    [
        ("body", true, 1, true),
        ("worn", true, 2, false),
        ("held", false, 2, false),
        ("drop", false, 2, false),
    ];

    internal static ActorMeshData Read(string path) => throw new NotImplementedException();
}

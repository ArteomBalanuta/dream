namespace Dream.Rendering.Outfit;

/// <summary>The rules an actor asset can break, as listed in <c>actor_asset.json</c>.</summary>
public enum ActorAssetRule
{
    Unreadable,
    Marker,
    Version,
    Kind,
    RigVersion,
    Joint,
    InverseBind,
    Attribute,
    Index,
    NotFinite,
    Weights,
    Region,
    Primitives,
    Texture,
    Limit,
}

/// <summary>An actor asset file that was refused.</summary>
public sealed class ActorAssetException(string path, ActorAssetRule rule, string detail) : Exception($"{rule}: {detail}")
{
    public string Path { get; } = path;

    public ActorAssetRule Rule { get; } = rule;

    public string Detail { get; } = detail;
}

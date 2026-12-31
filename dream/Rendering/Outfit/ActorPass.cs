using Dream.Rendering.Core;
using OpenTK.Mathematics;

namespace Dream.Rendering.Outfit;

internal sealed class ActorPass : IDisposable
{
    internal void Begin(Shader program, in Matrix4 view, in Matrix4 projection, ReadOnlySpan<Matrix4> palette, bool silhouette)
    {
    }

    internal void BeginDepth(Shader depth, ReadOnlySpan<Matrix4> palette)
    {
    }

    internal void End()
    {
    }

    public void Dispose()
    {
    }
}

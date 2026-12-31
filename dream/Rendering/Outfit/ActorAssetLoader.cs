using Dream.Rendering.Contracts;
using Dream.Rendering.Core;

namespace Dream.Rendering.Outfit;

internal sealed class ActorAssetLoader : IUploadQueue, IDisposable
{
    internal ActorAssetLoader(Func<string, Func<ActorMesh>> decode, Func<EquipmentItem?, Func<ActorMesh>> standIn, Action<string> log)
    {
    }

    public int PendingCount => 0;

    public int Pump(int maxUploads) => 0;

    internal AsyncResourceState Request(string path, out ActorMesh? mesh)
    {
        mesh = null;
        return AsyncResourceState.Pending;
    }

    internal ActorMesh StandIn(EquipmentItem? item) => throw new NotImplementedException("stand-ins are not made yet");

    public void Dispose()
    {
    }
}

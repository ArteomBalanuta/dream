using System.Collections.Concurrent;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;

namespace Dream.Rendering.Outfit;

// The actor files of one scene and the stand-ins for them. Decoding runs on the thread pool and hands back
// the upload, so this class knows neither the file format nor the stand-in shapes. ModelAssets counts and
// pumps it beside the models while it lives. Everything but the decoding is on the render thread, the log
// lines included.
internal sealed class ActorAssetLoader : IUploadQueue, IDisposable
{
    private const string FaultSource = "actor-assets";

    // What was logged, for the life of the process: a new scene tries a broken file again and says nothing.
    private static readonly ConcurrentDictionary<string, bool> Logged = new(StringComparer.Ordinal);

    private readonly AsyncResourceLoader<Func<ActorMesh>, ActorMesh> _files;
    private readonly Dictionary<EquipmentItem, ActorMesh> _standIns = new(ReferenceEqualityComparer.Instance);
    private readonly Func<string, Func<ActorMesh>> _decode;
    private readonly Func<EquipmentItem?, Func<ActorMesh>> _standIn;
    private readonly Action<string> _log;
    private ActorMesh? _mannequin;
    private bool _disposed;

    internal ActorAssetLoader(Func<string, Func<ActorMesh>> decode, Func<EquipmentItem?, Func<ActorMesh>> standIn, Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(decode);
        ArgumentNullException.ThrowIfNull(standIn);
        ArgumentNullException.ThrowIfNull(log);
        _decode = decode;
        _standIn = standIn;
        _log = log;
        _files = new(Decode, static upload => upload(), SilentFaults.Instance, FaultSource);
        ModelAssets.Attach(this);
    }

    public int PendingCount => _files.PendingCount;

    public int Pump(int maxUploads) => _files.PumpUploads(maxUploads);

    internal void PreloadStandIns(IEnumerable<EquipmentItem?> items)
    {
    }

    internal int PendingStandIns => 0;

    // Starts the load the first time. Never throws, and allocates nothing for a file it knows.
    internal AsyncResourceState Request(string path, out ActorMesh? mesh)
    {
        mesh = null;
        if (_disposed)
        {
            return AsyncResourceState.Disposed;
        }

        if (string.IsNullOrEmpty(path))
        {
            return AsyncResourceState.Failed;
        }

        if (_files.TryGet(path, out mesh))
        {
            return AsyncResourceState.Ready;
        }

        AsyncResourceState state = _files.GetState(path);
        if (state != AsyncResourceState.NotRequested)
        {
            return state;
        }

        _files.Request(path);
        return AsyncResourceState.Pending;
    }

    // Built at the first call and kept. Null asks for the mannequin, which also stands for an item whose
    // stand-in cannot be made.
    internal ActorMesh StandIn(EquipmentItem? item)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (item is null)
        {
            return _mannequin ??= _standIn(null)();
        }

        if (_standIns.TryGetValue(item, out ActorMesh? mesh))
        {
            return mesh;
        }

        try
        {
            mesh = _standIn(item)();
        }
        catch (Exception ex)
        {
            LogOnce("stand-in:" + item.VisualId, $"equipment:{item.VisualId}: {ex.Message}");
            mesh = StandIn(null);
        }

        _standIns.Add(item, mesh);
        return mesh;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ModelAssets.Detach(this);
        try
        {
            _files.Dispose();
        }
        finally
        {
            // An item may share the mannequin; a mesh can be disposed twice.
            foreach (ActorMesh mesh in _standIns.Values)
            {
                mesh.Dispose();
            }

            _standIns.Clear();
            _mannequin?.Dispose();
            _mannequin = null;
        }
    }

    // The inner loader reports a fault without saying which file it was, so both steps log here. A decode
    // that failed is handed on as an upload that throws: it is then logged on the render thread, and not at
    // all once the scene is gone.
    private Func<ActorMesh> Decode(string path)
    {
        Func<ActorMesh> upload;
        try
        {
            upload = _decode(path);
        }
        catch (Exception ex)
        {
            return () =>
            {
                LogFailure(path, ex);
                throw new InvalidOperationException($"'{path}' did not decode.", ex);
            };
        }

        return () =>
        {
            try
            {
                return upload();
            }
            catch (Exception ex)
            {
                LogFailure(path, ex);
                throw;
            }
        };
    }

    private void LogFailure(string path, Exception exception)
    {
        string folder = Path.GetFileName(Path.GetDirectoryName(path)) ?? string.Empty;
        string prefix = folder is "players" or "npcs" ? "figure" : "equipment";
        LogOnce(path, $"{prefix}:{Path.GetFileNameWithoutExtension(path)}: {exception.Message}");
    }

    internal void LogOnce(string key, string line)
    {
        if (Logged.TryAdd(key, true))
        {
            _log(line);
        }
    }

    // Every fault of a file is logged by name before the inner loader sees it.
    private sealed class SilentFaults : IRenderFaultSink
    {
        public static readonly SilentFaults Instance = new();

        public void Report(string source, Exception exception)
        {
        }
    }
}

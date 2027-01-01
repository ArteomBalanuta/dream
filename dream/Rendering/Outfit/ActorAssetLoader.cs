using System.Collections.Concurrent;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;

namespace Dream.Rendering.Outfit;

// The actor files of one scene and the stand-ins for them. Decoding files and building preloaded stand-ins
// run on the thread pool and hand back the upload, so this class knows neither the file format nor the
// stand-in shapes. ModelAssets counts the files and pumps both beside the models while it lives. Everything
// but the decoding and the building is on the render thread, the log lines included.
internal sealed class ActorAssetLoader : IUploadQueue, IDisposable
{
    private const string FaultSource = "actor-assets";

    // What was logged, for the life of the process: a new scene tries a broken file again and says nothing.
    private static readonly ConcurrentDictionary<string, bool> Logged = new(StringComparer.Ordinal);

    private readonly AsyncResourceLoader<Func<ActorMesh>, ActorMesh> _files;
    private readonly Dictionary<EquipmentItem, ActorMesh> _standIns = new(ReferenceEqualityComparer.Instance);
    // Preloaded stand-ins that have no mesh yet, in the order they were asked for.
    private readonly List<(EquipmentItem? Item, Task<Func<ActorMesh>> Build)> _builds = [];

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

    // Files first; what is left of the budget goes to preloaded stand-ins that are built.
    public int Pump(int maxUploads)
    {
        int uploaded = _files.PumpUploads(maxUploads);
        int next = 0;
        while (uploaded < maxUploads && next < _builds.Count)
        {
            (EquipmentItem? item, Task<Func<ActorMesh>> build) = _builds[next];
            if (!build.IsCompleted)
            {
                next++;
                continue;
            }

            // Off the list first: whatever the upload does, nothing waits for it any longer.
            _builds.RemoveAt(next);
            Keep(item, build.Result);
            uploaded++;
        }

        return uploaded;
    }

    // Starts one build on the thread pool for each stand-in that is neither there nor under way. Null is
    // the mannequin.
    internal void PreloadStandIns(IEnumerable<EquipmentItem?> items)
    {
        if (_disposed)
        {
            return;
        }

        foreach (EquipmentItem? item in items)
        {
            bool made = item is null ? _mannequin is not null : _standIns.ContainsKey(item);
            if (!made && BuildOf(item) < 0)
            {
                _builds.Add((item, Task.Run(() => Prepare(item))));
            }
        }
    }

    // Not built or not uploaded. Not part of PendingCount, which is the files.
    internal int PendingStandIns => _builds.Count;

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

    // Built at the first call and kept, unless a preload has made it. One that is still under way is built
    // here at once and the late result is dropped: nothing waits. Null asks for the mannequin, which also
    // stands for an item whose stand-in cannot be made.
    internal ActorMesh StandIn(EquipmentItem? item)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (item is null && _mannequin is { } mannequin)
        {
            return mannequin;
        }

        if (item is not null && _standIns.TryGetValue(item, out ActorMesh? kept))
        {
            return kept;
        }

        int build = BuildOf(item);
        if (build >= 0)
        {
            _builds.RemoveAt(build);
        }

        return item is null ? _mannequin = _standIn(null)() : Add(item, upload: null);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ModelAssets.Detach(this);
        // A build that ends later holds no GL object, and nobody asks for its result.
        _builds.Clear();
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

    private int BuildOf(EquipmentItem? item)
    {
        for (int i = 0; i < _builds.Count; i++)
        {
            if (ReferenceEquals(_builds[i].Item, item))
            {
                return i;
            }
        }

        return -1;
    }

    // On the thread pool. A build that failed is handed on as an upload that throws, as a decode is.
    private Func<ActorMesh> Prepare(EquipmentItem? item)
    {
        try
        {
            return _standIn(item);
        }
        catch (Exception ex)
        {
            return () => throw new InvalidOperationException(ex.Message, ex);
        }
    }

    // The upload of a preloaded stand-in. It never throws: a mannequin that cannot be made is logged here and
    // tried again by whoever asks for it.
    private void Keep(EquipmentItem? item, Func<ActorMesh> upload)
    {
        try
        {
            if (item is null)
            {
                _mannequin = upload();
            }
            else
            {
                Add(item, upload);
            }
        }
        catch (Exception ex)
        {
            LogOnce("stand-in:mannequin", $"figure:mannequin: {ex.Message}");
        }
    }

    // Keeps the mesh of an item's stand-in; the mannequin where it cannot be made. Without an upload it is
    // built here. No lambda for that: it would make every StandIn call allocate.
    private ActorMesh Add(EquipmentItem item, Func<ActorMesh>? upload)
    {
        ActorMesh mesh;
        try
        {
            mesh = (upload ?? _standIn(item))();
        }
        catch (Exception ex)
        {
            LogOnce("stand-in:" + item.VisualId, $"equipment:{item.VisualId}: {ex.Message}");
            mesh = StandIn(null);
        }

        _standIns.Add(item, mesh);
        return mesh;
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

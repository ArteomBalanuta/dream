namespace Dream.Rendering.Core;

// Files that load beside the models of ModelAssets and are counted and uploaded with them.
internal interface IUploadQueue
{
    // Requested and not uploaded yet.
    int PendingCount { get; }

    // Uploads up to maxUploads finished files and returns how many. Render thread only.
    int Pump(int maxUploads);
}

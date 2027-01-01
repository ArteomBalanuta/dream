namespace Dream.Tests.Acceptance.WorldLook.Files;

// A temporary folder of one test, removed with all it holds.
internal sealed class Scratch : IDisposable
{
    public string Folder { get; } = Directory.CreateTempSubdirectory("dream-worldlook-files-").FullName;

    public void Dispose()
    {
        // A process that was just ended can hold a file for a moment.
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Delete(Folder, recursive: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 20)
            {
                Thread.Sleep(250);
            }
        }
    }
}

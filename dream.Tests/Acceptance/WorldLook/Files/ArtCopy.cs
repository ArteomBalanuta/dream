namespace Dream.Tests.Acceptance.WorldLook.Files;

// The scripts and shipped files in a temporary folder, laid out as in the repository, so that a script finds its
// neighbours there and writes there.
internal static class ArtCopy
{
    // The asset library holds other people's art; only the terrain tiles under forge/ are this repository's own.
    private const string Library = "dream/animations/library/";

    public static void Make(string folder, Func<string, bool> wanted)
    {
        foreach (string file in Repository.Files("tools", "dream", "docs"))
        {
            bool others = file.StartsWith(Library, StringComparison.Ordinal) && !file.StartsWith(Library + "forge/", StringComparison.Ordinal);
            if (others || !wanted(file))
            {
                continue;
            }

            string target = Path.Combine(folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Repository.Full(file), target);
        }
    }
}

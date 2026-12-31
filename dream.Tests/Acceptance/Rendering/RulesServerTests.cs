using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

public sealed class RulesServerTests
{
    // The folders of the built program that hold what only a client draws or plays.
    private static readonly string[] ClientAssets = ["animations", "shaders", "ui", "fonts", "audio"];

    // A start takes seconds. A minute allows for a machine that is building and testing something else.
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(60);

    [AcceptanceFact("R010")]
    public void TheDedicatedServerStartsWithoutAnyClientAsset()
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("dream-rules-server-");
        try
        {
            string program = Path.Combine(folder.FullName, "program");
            Copy(AppContext.BaseDirectory, program, ClientAssets);
            foreach (string asset in ClientAssets)
            {
                Assert.True(Directory.Exists(Path.Combine(AppContext.BaseDirectory, asset)), $"R010: the build has no {asset} folder");
                Assert.False(Directory.Exists(Path.Combine(program, asset)), $"R010: {asset} was copied");
            }

            string? listening = Start(program, Path.Combine(folder.FullName, "data"), out string output);
            Assert.True(listening != null, $"R010: the server did not start without {string.Join(", ", ClientAssets)}:\n{output}");
            Assert.Contains("127.0.0.1", listening);
        }
        finally
        {
            try
            {
                folder.Delete(recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A file the ended process has not let go of yet stays in the temporary folder.
            }
        }
    }

    // Runs "dream --server" from the folder until it says that it listens, then ends that process and no other.
    private static string? Start(string program, string data, out string output)
    {
        ProcessStartInfo start = new(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            WorkingDirectory = program,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add(Path.Combine(program, "dream.dll"));
        start.ArgumentList.Add("--server");
        foreach (string name in start.Environment.Keys.Where(k => k.StartsWith("DREAM_", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            start.Environment.Remove(name);
        }

        // Loopback only: without it the server listens on every network interface.
        start.Environment["DREAM_BIND_ADDRESS"] = "127.0.0.1";
        start.Environment["DREAM_PORT"] = FreePort().ToString(System.Globalization.CultureInfo.InvariantCulture);
        start.Environment["DREAM_DATA_DIR"] = data;

        ConcurrentQueue<string> lines = new();
        using BlockingCollection<string> listening = new();
        using Process server = new() { StartInfo = start };
        void Read(object sender, DataReceivedEventArgs received)
        {
            if (received.Data is not { } line)
            {
                return;
            }

            lines.Enqueue(line);
            if (line.Contains("Server listening on", StringComparison.Ordinal) && !listening.IsAddingCompleted)
            {
                listening.TryAdd(line);
            }
        }

        server.OutputDataReceived += Read;
        server.ErrorDataReceived += Read;
        server.Start();
        try
        {
            server.BeginOutputReadLine();
            server.BeginErrorReadLine();
            Stopwatch waited = Stopwatch.StartNew();
            string? line = null;
            while (line == null && waited.Elapsed < StartLimit)
            {
                if (!listening.TryTake(out line, 100) && server.HasExited)
                {
                    // Lets the last lines arrive.
                    server.WaitForExit();
                    listening.TryTake(out line);
                    break;
                }
            }

            output = string.Join('\n', lines.TakeLast(20));
            return line;
        }
        finally
        {
            if (!server.HasExited)
            {
                server.Kill();
            }

            server.WaitForExit();
        }
    }

    private static int FreePort()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static void Copy(string from, string to, IReadOnlyCollection<string> left)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(from))
        {
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        }

        foreach (string folder in Directory.GetDirectories(from))
        {
            string name = Path.GetFileName(folder);
            if (!left.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                Copy(folder, Path.Combine(to, name), []);
            }
        }
    }
}

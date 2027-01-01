using System.Buffers.Binary;
using System.Text.RegularExpressions;
using Dream.Client.Audio;
using Dream.Tests.Integration;

namespace Dream.Tests.Acceptance.NewSkills.Support.Files;

// The shipped one-shots.
internal static class SoundFiles
{
    // The quietest peak tools/audio/build_all.py accepts (a value of the base).
    private const double SilentPeak = 0.2;

    public static string Folder => Path.Combine(RepoRoot.Find(), "dream", "audio", "sfx");

    // What is wrong with the files of a sound; null when it ships and can be heard.
    public static string? Fault(SoundId id)
    {
        string stem = SoundIds.FileStem(id);
        string[] files = [.. Directory.GetFiles(Folder, "*.wav")
            .Where(file => Regex.IsMatch(Path.GetFileName(file), $@"^{stem}(_\d+)?\.wav$"))];
        if (files.Length == 0)
        {
            return $"the sound {id} has no file in dream/audio/sfx";
        }

        string[] silent = [.. files.Where(file => Peak(File.ReadAllBytes(file)) < SilentPeak).Select(file => Path.GetFileName(file))];
        return silent.Length == 0 ? null : $"the sound {id} is silent in {string.Join(", ", silent)}";
    }

    // Channels, sample rate and bits of a WAV file, and its samples.
    public static (int Channels, int Rate, int Bits, byte[] Data) Read(byte[] wav)
    {
        int channels = 0, rate = 0, bits = 0;
        for (int at = 12; at + 8 <= wav.Length;)
        {
            string chunk = System.Text.Encoding.ASCII.GetString(wav, at, 4);
            int size = BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(at + 4));
            if (chunk == "fmt ")
            {
                channels = BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(at + 10));
                rate = BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(at + 12));
                bits = BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(at + 22));
            }
            else if (chunk == "data")
            {
                return (channels, rate, bits, wav.AsSpan(at + 8, Math.Min(size, wav.Length - at - 8)).ToArray());
            }

            at += 8 + size + (size & 1);
        }

        return (channels, rate, bits, []);
    }

    private static double Peak(byte[] wav)
    {
        byte[] data = Read(wav).Data;
        int peak = 0;
        for (int i = 0; i + 1 < data.Length; i += 2)
        {
            peak = Math.Max(peak, Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(i))));
        }

        return peak / 32768.0;
    }
}

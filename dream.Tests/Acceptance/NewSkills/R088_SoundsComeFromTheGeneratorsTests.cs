using Dream.Tests.Acceptance.NewSkills.Support.Files;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R088_SoundsComeFromTheGeneratorsTests
{
    private const string Id = "R088";

    // The one-shots of dream/audio/sfx at the base.
    private static readonly string[] AtBase =
    [
        "block_break", "block_crack", "block_place", "equip", "footstep_1", "footstep_2", "footstep_3", "footstep_4",
        "hit_1", "hit_2", "hit_3", "hit_critical", "inventory_close", "inventory_open", "jump", "land", "level_up",
        "loot_pickup", "player_death", "player_hurt", "potion_drink", "respawn", "stat_spend", "swing_1", "swing_2",
        "swing_3", "ui_click", "ui_hover", "unequip", "vendor_coin", "vendor_refuse", "wolf_death", "wolf_growl_1",
        "wolf_growl_2", "wolf_howl_1", "wolf_howl_2", "wolf_howl_3", "wolf_hurt"
    ];

    // Runs the families of tools/audio/build_all.py that write one-shots, and any family newer than the base. The
    // slow wolves and the loops of the base are left out: sfx_wolf takes over 230 s.
    private const string Driver = """
        import importlib, pathlib, sys

        def main():
            tools, out = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
            sys.path.insert(0, str(tools))
            import build_all
            for name in build_all.FAMILIES:
                if name not in ("sfx_wolf", "gen_music", "gen_ambience"):
                    importlib.import_module(name).build(out)

        if __name__ == "__main__":
            main()
        """;

    [NewSkillsAcceptanceFact(Id)]
    public void TheNewSoundsAreWhatTheGeneratorsWriteEveryTime()
    {
        // A made-up sound written the same way twice passes; one that changes between runs or was not written fails.
        byte[] good = Wave(channels: 1, rate: 44100);
        Dictionary<string, byte[]> shipped = new() { ["a.wav"] = good };
        Assert.True(Faults(shipped, shipped, shipped).Count == 0, $"{Id}: the measure refuses a generated sound");
        Assert.True(Faults(shipped, shipped, new() { ["a.wav"] = Wave(1, 22050) }).Count > 0, $"{Id}: the measure takes a changing sound");
        Assert.True(Faults(shipped, new(), new()).Count > 0, $"{Id}: the measure takes a sound that no generator wrote");

        Dictionary<string, byte[]> added = Directory.GetFiles(SoundFiles.Folder, "*.wav")
            .Where(file => !AtBase.Contains(Path.GetFileNameWithoutExtension(file)))
            .ToDictionary(file => Path.GetFileName(file), File.ReadAllBytes);
        Assert.True(added.Count > 0, $"{Id}: dream/audio/sfx holds no sound beyond the {AtBase.Length} of the base");

        using GeneratorCopy copy = new(Id, Path.Combine("tools", "audio"));
        Dictionary<string, byte[]> first = Generate(copy, "first");
        Dictionary<string, byte[]> second = Generate(copy, "second");
        Eight.NoneFails(Id, Faults(added, first, second));
    }

    private static Dictionary<string, byte[]> Generate(GeneratorCopy copy, string name)
    {
        string folder = copy.NewFolder(name);
        copy.Run(Driver, TimeSpan.FromSeconds(60), Path.Combine(copy.Root, "tools", "audio"), folder);
        return Directory.GetFiles(folder, "*.wav", SearchOption.AllDirectories)
            .ToDictionary(file => Path.GetFileName(file), File.ReadAllBytes);
    }

    // The format of the existing one-shots is 16-bit mono at 44.1 kHz (build_all.py of the base).
    private static List<string> Faults(Dictionary<string, byte[]> added, Dictionary<string, byte[]> first, Dictionary<string, byte[]> second)
    {
        List<string> faults = [];
        foreach ((string file, byte[] shipped) in added)
        {
            (int channels, int rate, int bits, _) = SoundFiles.Read(shipped);
            if (channels != 1 || rate != 44100 || bits != 16)
            {
                faults.Add($"{file} has {channels} channels, {rate} Hz and {bits} bits");
            }

            if (!first.TryGetValue(file, out byte[]? once))
            {
                faults.Add($"no generator wrote {file}");
            }
            else if (!second.TryGetValue(file, out byte[]? again) || !once.AsSpan().SequenceEqual(again))
            {
                faults.Add($"two runs of the generator gave different bytes for {file}");
            }
            else if (!once.AsSpan().SequenceEqual(shipped))
            {
                faults.Add($"the shipped {file} is not what the generator writes");
            }
        }

        return faults;
    }

    private static byte[] Wave(int channels, int rate)
    {
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream);
        writer.Write("RIFF"u8);
        writer.Write(40);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)channels);
        writer.Write(rate);
        writer.Write(rate * channels * 2);
        writer.Write((short)(channels * 2));
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(4);
        writer.Write(0);
        writer.Flush();
        return stream.ToArray();
    }
}

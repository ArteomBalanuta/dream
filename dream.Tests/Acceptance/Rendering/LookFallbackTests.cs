using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dream.Assets;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Equipment;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

/// <summary>
/// An item whose model is deleted or cut short, in a copy of the shipped equipment folder: it is drawn anyway, and
/// one line says so, through the log the catalogue and the renderer are given.
/// </summary>
[Collection(Dream.Tests.RenderThreadAffinityCollection.Name)]
public sealed class LookFallbackTests
{
    private const int Frames = 100;

    // The two new models that ship first: one worn, one held.
    private static readonly string[] Items = [LookItems.Cuirass, LookItems.Sword];

    [AcceptanceFact("R132")]
    public void AnItemWhoseModelIsMissingIsStillDrawn() => Broken("R132", "deleted", File.Delete, countLines: false);

    [AcceptanceFact("R133")]
    public void AnItemWhoseModelIsCutShortIsStillDrawn() => Broken("R133", "cut in half", CutInHalf, countLines: false);

    [AcceptanceFact("R134")]
    public void AMissingOrBrokenModelIsLoggedOnce()
    {
        Broken("R134", "deleted", File.Delete, countLines: true);
        Broken("R134", "cut in half", CutInHalf, countLines: true);
    }

    private static void CutInHalf(string file)
    {
        byte[] bytes = File.ReadAllBytes(file);
        File.WriteAllBytes(file, bytes[..(bytes.Length / 2)]);
    }

    private static void Broken(string requirement, string how, Action<string> damage, bool countLines)
    {
        LookItems.AssertModels(requirement, Items);
        DirectoryInfo temporary = Directory.CreateTempSubdirectory("dream-look-");
        try
        {
            string whole = Copy(Path.Combine(temporary.FullName, "whole"));
            IEquipmentCatalog untouched = EquipmentCatalog.Load(whole, _ => { });
            foreach (string id in Items)
            {
                // Without this a catalogue that never reads the folder would pass with the shipped files.
                Assert.True(untouched.TryGet(id, out EquipmentItem? item) && item.Form == EquipmentForm.Model,
                    $"{requirement}: the catalogue of an untouched copy of the folder expected to have {id} as a model");
            }

            string broken = Copy(Path.Combine(temporary.FullName, "broken"));
            foreach (string id in Items)
            {
                damage(Path.Combine(broken, id + ".glb"));
            }

            HiddenGlContext.Run(() => Draw(requirement, how, broken, countLines));
        }
        finally
        {
            temporary.Delete(recursive: true);
        }
    }

    private static void Draw(string requirement, string how, string folder, bool countLines)
    {
        List<string> lines = [];
        void Log(string line)
        {
            lock (lines)
            {
                lines.Add(line);
            }
        }

        IEquipmentCatalog catalog = EquipmentCatalog.Load(folder, Log);
        using LookStage stage = new(catalog, Log);
        LookActor[] two = [new(LookItems.Wearing(Items), Id: 1), new(LookItems.Wearing(Items), Id: 2)];
        stage.Shoot(two);
        for (int frame = 1; frame <= Frames; frame++)
        {
            ModelAssets.PumpUploads(8);
            Assert.True(stage.Frame(two), $"{requirement}: FigureRenderer.Draw drew nothing in frame {frame}, {how}");
        }

        LookFailures failures = new(requirement);
        if (countLines)
        {
            foreach (string id in Items)
            {
                string[] about = lines.Where(line => line.Contains(id, StringComparison.Ordinal)).ToArray();
                if (about.Length != 1)
                {
                    failures.Add($"{id} {how}: {about.Length} log lines over {Frames} frames and two actors, exactly 1 expected");
                }
            }
        }
        else
        {
            // After the frames, what is drawn: the two actors share one place, so one of them shows it.
            LookActor one = new(LookItems.Wearing(Items));
            LookPicture all = stage.Shoot(one);
            foreach (string id in Items)
            {
                int seen = all.Added(stage.Shoot(one with { Gear = LookItems.Wearing(Items.Where(other => other != id).ToArray()) }));
                if (seen < LookPicture.SeenPixels)
                {
                    failures.Add($"{id} {how}: {seen} pixels after {Frames} frames, at least {LookPicture.SeenPixels} expected");
                }
            }
        }

        failures.Assert();
    }

    private static string Copy(string target)
    {
        string source = AssetPaths.Animation("equipment");
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }

        return target;
    }
}

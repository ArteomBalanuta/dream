using System;
using System.Collections.Generic;
using System.Linq;
using Dream.Rendering.Contracts;
using Dream.Rendering.Equipment;
using Dream.Simulation.Inventory;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

/// <summary>Old and new equipment side by side, and every mixture of the seven worn slots.</summary>
[Collection(Dream.Tests.RenderThreadAffinityCollection.Name)]
public sealed class LookMixTests
{
    private const int Mixtures = 40;

    [AcceptanceFact("R014")]
    public void NewModelsAndOldPartsAreDrawnSideBySide()
    {
        LookItems.AssertModels("R014", LookItems.Cuirass, LookItems.Sword);
        LookItems.AssertKnown("R014", EquipmentCatalog.Shipped, LookItems.Cuirass, LookItems.Sword, LookItems.Leggings,
            LookItems.Boots, LookItems.Axe);
        LookCatalog catalog = LookCatalog.StandIns(LookItems.Leggings, LookItems.Boots, LookItems.Axe);
        Assert.NotEqual(EquipmentForm.Model, catalog.Resolve(EquipmentSlot.Legs, LookItems.Leggings).Form);

        HiddenGlContext.Run(() =>
        {
            using LookStage stage = new(catalog);
            LookFailures failures = new("R014");
            foreach (string held in new[] { LookItems.Sword, LookItems.Axe })
            {
                string[] worn = [LookItems.Cuirass, held, LookItems.Leggings, LookItems.Boots];
                LookPicture all = stage.Shoot(new LookActor(LookItems.Wearing(worn)));
                IReadOnlyList<(string Name, LookPicture Map)> shadows = stage.ShadowViews();
                foreach (string item in worn)
                {
                    string?[] rest = worn.Where(id => id != item).ToArray<string?>();
                    int seen = all.Added(stage.Shoot(new LookActor(LookItems.Wearing(rest))));
                    if (seen < LookPicture.SeenPixels)
                    {
                        failures.Add($"{item} beside {held}: {seen} pixels in the visible pass, at least {LookPicture.SeenPixels} expected");
                    }

                    foreach (((string name, LookPicture with), (_, LookPicture without)) in shadows.Zip(stage.ShadowViews()))
                    {
                        int cast = with.Added(without);
                        if (cast < LookPicture.SeenPixels)
                        {
                            failures.Add($"{item} beside {held}: {cast} texels in the {name} view, at least {LookPicture.SeenPixels} expected");
                        }
                    }
                }
            }

            failures.Assert();
        });
    }

    [AcceptanceFact("R265")]
    public void EveryItemCanBeWornOrHeldInItsOldForm()
    {
        string[] items = [.. LookItems.Worn, .. LookItems.Held];
        Assert.Equal(50, items.Length);
        LookItems.AssertKnown("R265", EquipmentCatalog.Shipped, items);
        LookItems.AssertBody("R265");
        LookCatalog catalog = LookCatalog.StandIns(items);

        HiddenGlContext.Run(() =>
        {
            using LookStage stage = new(catalog);
            LookPicture bare = stage.Shoot(new LookActor(default));
            LookFailures failures = new("R265");
            foreach (string item in items)
            {
                int seen = stage.Shoot(new LookActor(LookItems.Wearing(item))).Added(bare);
                if (seen < LookPicture.SeenPixels)
                {
                    failures.Add($"{item} as stand-in: {seen} pixels, at least {LookPicture.SeenPixels} expected");
                }
            }

            failures.Assert();
        });
    }

    [AcceptanceFact("R101")]
    public void AnyMixtureOfTheSevenWornSlotsIsDrawn()
    {
        LookItems.AssertKnown("R101", EquipmentCatalog.Shipped, LookItems.Worn);
        LookItems.AssertBody("R101");
        Assert.Equal(7, LookItems.WornSlots.Length);
        List<string?[]> figures = [.. Fixed(), .. Pairs()];
        Assert.Equal(Mixtures + 21, figures.Count);

        HiddenGlContext.Run(() =>
        {
            using LookStage stage = new(EquipmentCatalog.Shipped);
            LookFailures failures = new("R101");
            foreach (string?[] worn in figures)
            {
                LookPicture all = stage.Shoot(new LookActor(LookItems.Wearing(worn)));
                foreach (string item in worn.OfType<string>())
                {
                    string?[] rest = worn.Where(id => id != item).ToArray();
                    int seen = all.Added(stage.Shoot(new LookActor(LookItems.Wearing(rest))));
                    if (seen < LookPicture.SeenPixels)
                    {
                        failures.Add($"{item} with {string.Join(", ", rest.OfType<string>())}: {seen} pixels, at least {LookPicture.SeenPixels} expected");
                    }
                }
            }

            failures.Assert();
        });
    }

    /// <summary>Forty figures dressed in all seven slots. Each slot steps through its items at its own pace.</summary>
    internal static IEnumerable<string?[]> Fixed()
    {
        for (int i = 0; i < Mixtures; i++)
        {
            yield return LookItems.WornSlots.Select((slot, s) =>
            {
                string[] choices = LookItems.WornIn(slot);
                return (string?)choices[((i * ((2 * s) + 1)) + (i / choices.Length) + s) % choices.Length];
            }).ToArray();
        }
    }

    /// <summary>Every pair of two slots once, the two items from different places in their lists.</summary>
    internal static IEnumerable<string?[]> Pairs()
    {
        EquipmentSlot[] slots = LookItems.WornSlots;
        for (int a = 0; a < slots.Length; a++)
        {
            for (int b = a + 1; b < slots.Length; b++)
            {
                string[] first = LookItems.WornIn(slots[a]);
                string[] second = LookItems.WornIn(slots[b]);
                yield return [first[(a + b) % first.Length], second[(a + b + 1) % second.Length]];
            }
        }
    }
}

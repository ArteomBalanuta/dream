using System;
using System.Collections.Generic;
using System.Linq;
using Dream.Rendering.Contracts;
using Dream.Rendering.Equipment;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using Xunit;
using EquipmentTier = Dream.Rendering.Actors.EquipmentTier;
using EquipmentTint = Dream.Rendering.Actors.EquipmentTint;
using PlayerEquipmentVisuals = Dream.Rendering.Actors.PlayerEquipmentVisuals;

namespace Dream.Tests.Acceptance.Rendering;

/// <summary>The hit flash, the hover rim, and the tints and tiers of items on the new figure.</summary>
[Collection(Dream.Tests.RenderThreadAffinityCollection.Name)]
public sealed class LookShadingTests
{
    /// <summary>Chosen: five 8-bit steps of red over green and blue; a flash smaller than that goes unnoticed.</summary>
    private const float MinReddening = 5f / 255f;

    /// <summary>Chosen: three 8-bit steps, the least a lit edge needs to stand out on a figure a few pixels wide.</summary>
    private const float MinRimGain = 3f / 255f;

    /// <summary>Chosen: an accent is an emphasis on fittings (the contract's trimShare ends at a quarter), so not on half the item.</summary>
    private const float MaxAccentShare = .5f;

    // Today's hover colour, as the game passed it at 1fbfac0d (ActorHighlight.Rim).
    private static readonly Vector3 HoverRim = new(.64f, .40f, .18f);

    // The tints of tools/ui-assets/contracts/actor_asset.json.
    private static readonly (EquipmentTier Tier, Vector3 Primary, Vector3 Accent)[] Tints =
    [
        (EquipmentTier.Common, Vector3.One, Vector3.One),
        (EquipmentTier.Uncommon, new(.96f, 1f, .96f), new(.72f, .98f, .8f)),
        (EquipmentTier.Rare, new(.94f, .97f, 1.04f), new(.66f, .82f, 1.05f)),
        (EquipmentTier.Epic, new(.98f, .92f, 1.04f), new(.92f, .66f, 1.08f)),
        (EquipmentTier.Legendary, new(1.02f, .96f, .84f), new(1.05f, .86f, .58f)),
    ];

    // The three things a flash and a rim have to reach: the body, a new model on it, an old part model on it.
    private static readonly (string Name, string? Item)[] Surfaces =
        [("body", null), ("model", LookItems.Cuirass), ("stand-in", LookItems.Leggings)];

    [AcceptanceFact("R062")]
    public void TheHitFlashReddensBodyModelAndStandIn()
    {
        OnEachSurface("R062", (stage, name, item, gear, bare, failures) =>
        {
            LookPicture calm = stage.Shoot(new LookActor(gear));
            bool[] mask = item is null ? calm.CoveredMask() : calm.AddedMask(bare);
            LookPicture flash = stage.Shoot(new LookActor(gear, HitFlash: 1f));
            float reddened = flash.ReddenedBy(calm, mask);
            if (reddened < MinReddening)
            {
                failures.Add($"{name}: red rose by {reddened:F4} at HitFlash 1, at least {MinReddening:F4} expected");
            }

            int left = stage.Shoot(new LookActor(gear)).Differing(calm);
            if (left != 0)
            {
                failures.Add($"{name}: {left} pixels still differ with HitFlash back at 0");
            }
        });
    }

    [AcceptanceFact("R072")]
    public void TheHoverRimBrightensTheEdgeOfBodyModelAndStandIn()
    {
        OnEachSurface("R072", (stage, name, item, gear, bare, failures) =>
        {
            LookPicture calm = stage.Shoot(new LookActor(gear));
            bool[] edge = calm.Edge(item is null ? calm.CoveredMask() : calm.AddedMask(bare));
            LookPicture lit = stage.Shoot(new LookActor(gear, Rim: HoverRim));
            float gain = lit.BrightenedBy(calm, edge);
            int darker = lit.Darkened(calm, edge);
            if (gain < MinRimGain || darker != 0)
            {
                failures.Add($"{name}: edge brighter by {gain:F4} with a rim, at least {MinRimGain:F4} expected; {darker} edge pixels darker, 0 expected");
            }

            int left = stage.Shoot(new LookActor(gear, Rim: Vector3.Zero)).Differing(calm);
            if (left != 0)
            {
                failures.Add($"{name}: {left} pixels differ with a zero rim");
            }
        });
    }

    [AcceptanceFact("R113")]
    public void FiveTiersOfOneModelLookDifferentAndCommonIsUntinted()
    {
        LookItems.AssertModels("R113", LookItems.Cuirass);
        LookItems.AssertKnown("R113", EquipmentCatalog.Shipped, LookItems.Cuirass);
        Assert.Equal(5, Tints.Length);

        HiddenGlContext.Run(() =>
        {
            using LookStage stage = new(EquipmentCatalog.Shipped);
            LookActor wearer = new(LookItems.Wearing(LookItems.Cuirass));
            Dictionary<EquipmentTier, LookPicture> pictures = Tints.ToDictionary(t => t.Tier,
                t => Tinted(stage, wearer, t.Tier, new EquipmentTint(t.Primary, t.Accent)));
            LookPicture untinted = Tinted(stage, wearer, EquipmentTier.Common, EquipmentTint.Neutral);

            LookFailures failures = new("R113");
            for (int a = 0; a < Tints.Length; a++)
            {
                for (int b = a + 1; b < Tints.Length; b++)
                {
                    int differ = pictures[Tints[a].Tier].Differing(pictures[Tints[b].Tier]);
                    if (differ < LookPicture.SeenPixels)
                    {
                        failures.Add($"{LookItems.Cuirass}: {Tints[a].Tier} and {Tints[b].Tier} differ in {differ} pixels, at least {LookPicture.SeenPixels} expected");
                    }
                }
            }

            int common = pictures[EquipmentTier.Common].Differing(untinted);
            if (common != 0)
            {
                failures.Add($"{LookItems.Cuirass}: Common differs from the untinted item in {common} pixels");
            }

            failures.Assert();
        });
    }

    [AcceptanceFact("R114")]
    public void TheAccentOfABetterTierShowsOnPartOfTheModel()
    {
        LookItems.AssertModels("R114", LookItems.Cuirass);
        LookItems.AssertKnown("R114", EquipmentCatalog.Shipped, LookItems.Cuirass);

        HiddenGlContext.Run(() =>
        {
            using LookStage stage = new(EquipmentCatalog.Shipped);
            LookPicture bare = stage.Shoot(new LookActor(default));
            LookActor wearer = new(LookItems.Wearing(LookItems.Cuirass));
            LookFailures failures = new("R114");
            foreach ((EquipmentTier tier, Vector3 primary, Vector3 accent) in Tints.Skip(1))
            {
                // The same tier without its emphasis: the accent replaced by the primary tint.
                LookPicture plain = Tinted(stage, wearer, tier, new EquipmentTint(primary, primary));
                LookPicture emphasised = Tinted(stage, wearer, tier, new EquipmentTint(primary, accent));
                bool[] item = plain.AddedMask(bare);
                bool[] changed = emphasised.AddedMask(plain).Zip(item, (moved, on) => moved && on).ToArray();
                int count = changed.Count(set => set);
                int all = item.Count(set => set);
                Vector3 target = Vector3.Divide(accent, primary);
                float towards = LookPicture.Towards(emphasised.HueShift(plain, changed), target);
                if (count < LookPicture.SeenPixels || count > all * MaxAccentShare || towards <= 0f)
                {
                    failures.Add($"{LookItems.Cuirass} {tier}: the accent changes {count} of {all} pixels ({LookPicture.SeenPixels} to half expected), "
                        + $"towards the accent by {towards:F5} (above 0 expected)");
                }
            }

            failures.Assert();
        });
    }

    private static LookPicture Tinted(LookStage stage, LookActor wearer, EquipmentTier tier, EquipmentTint tint)
    {
        stage.Use(LookCatalog.Retinted(LookItems.Cuirass, tier, tint));
        return stage.Shoot(wearer);
    }

    private delegate void SurfaceCheck(LookStage stage, string name, string? item, PlayerEquipmentVisuals gear,
        LookPicture bare, LookFailures failures);

    private static void OnEachSurface(string requirement, SurfaceCheck check)
    {
        LookItems.AssertModels(requirement, LookItems.Cuirass);
        LookItems.AssertKnown(requirement, EquipmentCatalog.Shipped, LookItems.Cuirass, LookItems.Leggings);

        HiddenGlContext.Run(() =>
        {
            using LookStage stage = new(LookCatalog.StandIns(LookItems.Leggings));
            LookPicture bare = stage.Shoot(new LookActor(default));
            LookFailures failures = new(requirement);
            foreach ((string name, string? item) in Surfaces)
            {
                PlayerEquipmentVisuals gear = LookItems.Wearing(item);
                if (item is not null && stage.Shoot(new LookActor(gear)).Added(bare) < LookPicture.SeenPixels)
                {
                    failures.Add($"{name}: {item} adds no pixels to the body");
                    continue;
                }

                check(stage, name, item, gear, bare, failures);
            }

            failures.Assert();
        });
    }
}

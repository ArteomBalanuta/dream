using Dream.Multiplayer.Protocol;
using Dream.Rendering.Core;
using Dream.Rendering.Shadows;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Cost;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R106: casting adds no draw call per caster in the world, and a geared player stays at 25 at most (10.1 of the
// specification of graphics-overhaul). Counted in the visible pass, shadows left out, with 1 and with 9 geared casters.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R106_DrawCallsStayInsideTheLimitsTests
{
    private const string Id = "R106";
    private const int PerGearedPlayer = 25;
    private const int More = 8;

    // Every cell of the 8 by 8 bag is tried until all pieces are on.
    private const int BagSlots = 64;

    private static readonly string[] Gear =
    [
        "gear.leather-cap", "gear.leather-vest", "gear.iron-gauntlets", "gear.iron-boots", "gear.plated-leggings",
        "gear.travel-cloak", "gear.iron-blade", "gear.ward-lantern"
    ];

    [NewSkillsAcceptanceFact(Id)]
    public void CastingAddsNoDrawCallPerCasterAndAGearedPlayerStaysAtTwentyFive()
    {
        Assert.Empty(Faults(idleAlone: 100, idleOne: 120, idleNine: 280, castOne: 123, castNine: 284));
        Assert.True(Faults(100, 120, 280, 123, 299).Count == 1, $"{Id}: the measure passed two draw calls more for each caster");
        Assert.True(Faults(100, 130, 370, 130, 370).Count == 1, $"{Id}: the measure passed a player of 30 draw calls");
        Skills.RequireCasts(Id, Skills.All);

        Stage.Run(Id, stage =>
        {
            stage.Place(new Vector3(44.5f, 1.5f, 37.5f));
            stage.Step(60);
            int alone = Most(stage, 16);

            List<Fighter> casters = [Geared(stage.Arena, 0)];
            stage.Step(60);
            int idleOne = Most(stage, 16);
            Dictionary<string, int> one = CastEach(stage, casters);

            casters.AddRange(Enumerable.Range(1, More).Select(i => Geared(stage.Arena, i)));
            stage.Step(60);
            int idleNine = Most(stage, 16);
            Dictionary<string, int> nine = CastEach(stage, casters);

            List<string> faults = [.. Skills.All.SelectMany(skill =>
                Faults(alone, idleOne, idleNine, one[skill], nine[skill]).Select(fault => $"{skill}: {fault}")).Distinct()];
            Assert.True(faults.Count == 0, $"{Id}: {string.Join("; ", faults)}");
        });
    }

    private static List<string> Faults(int idleAlone, int idleOne, int idleNine, int castOne, int castNine)
    {
        List<string> faults = [];
        float geared = (idleNine - idleOne) / (float)More;
        if (geared > PerGearedPlayer)
        {
            faults.Add($"a geared player takes {geared:0.0} draw calls ({idleAlone} without one, {idleOne} with 1, {idleNine} with 9)");
        }

        // What the cast adds with 9 casters may exceed what it adds with 1 by less than one for each caster added.
        int added = castNine - idleNine - (castOne - idleOne);
        if (added >= More)
        {
            faults.Add($"casting added {castOne - idleOne} draw calls with 1 caster and {castNine - idleNine} with 9");
        }

        return faults;
    }

    private static Fighter Geared(Arena arena, int i)
    {
        Fighter fighter = arena.Join($"geared-{i}", Crowd.Place(i));
        foreach (string item in Gear)
        {
            (bool ok, string message) = arena.World.DevGive(fighter.Session, item, null, 1);
            Assert.True(ok, $"{Id}: {message}");
        }

        int put = 0;
        for (int slot = 0; slot < BagSlots && put < Gear.Length; slot++)
        {
            put += fighter.Send(new InventoryEquipIntent(slot)).Accepted ? 1 : 0;
        }

        Assert.True(put == Gear.Length, $"{Id}: looked for a geared player, {put} of {Gear.Length} pieces could be put on");

        return fighter;
    }

    private static Dictionary<string, int> CastEach(Stage stage, List<Fighter> casters) => Skills.All.ToDictionary(skill => skill, skill =>
    {
        casters.ForEach(caster => caster.Place(Crowd.Place(casters.IndexOf(caster))));
        casters.ForEach(caster => Crowd.Cast(Id, caster, skill));
        stage.Step(2);
        Assert.True(casters.All(caster => !caster.IsReady(skill)), $"{Id}: the server did not start {skill} of every caster");
        int most = Most(stage, Skills.EndTick(Id, skill));
        stage.Step(60);
        return most;
    });

    // The most draw calls of any of these frames, without those that only fill the shadow maps.
    private static int Most(Stage stage, int frames)
    {
        int most = 0;
        for (int i = 0; i < frames; i++)
        {
            stage.Step();
            ShadowPassStats shadows = stage.Late.Get<ShadowPassStats>(stage.Render, "LastShadowPassStats");
            most = Math.Max(most, RenderCounters.DrawCalls - shadows.TotalDraws);
        }

        return most;
    }
}

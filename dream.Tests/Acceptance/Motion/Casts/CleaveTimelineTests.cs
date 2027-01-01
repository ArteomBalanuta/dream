using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.Effects;
using Dream.Simulation.Combat;
using Dream.Simulation.Enemies;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;
using Dream.Tests.Simulation.Runtime;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Casts;

/// <summary>
/// What stays as it was at commit 1fbfac0d while Cleave gets a new clip: its blade trail, its 8/6/16 ticks at 64 Hz
/// and its hit window. Every expected value is written out here.
/// </summary>
public sealed class CleaveTimelineTests
{
    private const float Tick = 1f / 64f;

    // World units in one metre of the trail's geometry: 1.408 model units, on a figure of 2.6805 units drawn 1.2 high.
    private const float WorldPerMetre = 1.408f * 1.2f / 2.6805f;

    [AcceptanceFact("R126")]
    public void R126_TheBladeTrailIsLaidOnTheSamePathAtTheSameTimes()
    {
        var origin = new Vector3(10f, 1f, 4f);
        var camera = new Vector3(10f, 2f, 10f);
        // With no caster to find, the soles are .9 below the cast's origin.
        float feet = origin.Y - .9f;

        FxSimulation simulation = new(3u);
        simulation.SpawnSkillCast(SkillFxKind.Arc, origin, Vector3.UnitX, 3.5f);
        FxFrameInputs step = new(Tick, camera, -Vector3.UnitZ, camera, 0f, new FxViewBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ));
        FxInstance[] all = new FxInstance[FxLimits.MaxInstances];

        // Segments that exist after each tick: none before the window, ten by its end, all gone 12 ticks after their birth.
        List<int> counts = [];
        List<Vector3> born = [];
        for (int tick = 1; tick <= 30; tick++)
        {
            simulation.Advance(in step, []);
            int count = simulation.WriteInstances(all);
            Vector3[] trail = [.. all.Take(count).Where(i => i.Frame == (float)FxFrame.Trail).Select(i => i.Position)];
            counts.Add(trail.Length);
            if (tick == 14) born = [.. trail];
        }

        Assert.Equal([0, 0, 0, 0, 0, 0, 0, 1, 2, 4, 6, 7, 9, 10], counts.Take(14));
        Assert.Equal(0, counts[^1]);

        // Aimed along +X, the caster's right is +Z. Segment i lies at (i + .5)/10 of the way from 60 degrees left to
        // 60 degrees right, 1 m out, falling from 1.4 m to 1 m.
        for (int i = 0; i < 10; i++)
        {
            float share = (i + .5f) / 10f;
            float angle = MathHelper.DegreesToRadians((120f * share) - 60f);
            var want = new Vector3(
                origin.X + (MathF.Cos(angle) * WorldPerMetre),
                feet + ((1.4f - (.4f * share)) * WorldPerMetre),
                origin.Z + (MathF.Sin(angle) * WorldPerMetre));
            Assert.True(Vector3.Distance(want, born[i]) < .001f, $"trail segment {i} is at {born[i]}, not at {want}");
        }
    }

    [AcceptanceFact("R169")]
    public void R169_CleaveKeepsItsEightSixSixteenTicksAt64Hz()
    {
        Assert.Equal(64, SimulationClock.AuthoritativeTicksPerSecond);
        Assert.Equal((8, 6, 16), (MeleeArcSwing.WindupTicks, MeleeArcSwing.ActiveTicks, MeleeArcSwing.RecoveryTicks));
        Assert.Equal(30f / 64f, MeleeArcSwing.TotalSeconds);
    }

    // One enemy for each tick after the cast, in the arc during that tick alone: who is hit says which ticks hit.
    [AcceptanceFact("R170")]
    public void R170_CleaveHitsInTicksEightToThirteenAlone()
    {
        const string cleave = "skill.cleave";
        const int ticks = 30;
        PlayerSessionId caster = new("casts-cleave");
        SceneEventHub events = new();
        using WorldSessionRuntime runtime = new(WorldDefaults.StartupFloorSize, WaveIRuntimeKit.FarStart, events);
        runtime.AttachRemoteSession(caster, "Alice");
        ulong now = 0;
        WaveIRuntimeKit.Tick(runtime, ref now, 10);
        IAuthoritativePlayerTarget target = WaveIRuntimeKit.Target(runtime, caster.Value);
        WaveIRuntimeKit.EnterCombat(runtime, caster);

        ulong cast = 0;
        List<(int Tick, int Actor)> hits = [];
        events.Subscribe<DamageAppliedEvent>(damage => hits.Add(((int)(now - cast), damage.Actor.Id)));

        Vector3 facing = Vector3.Normalize(new Vector3(target.Facing.X, 0f, target.Facing.Z));
        Vector3 inArc = target.EyePosition + (facing * 1.5f) - new Vector3(0f, WolfDefinition.CombatAnchorHeight, 0f);
        Vector3 away = inArc + (facing * 40f);
        List<EnemyActor> enemies = [];
        for (int tick = 1; tick <= ticks; tick++)
        {
            Vector3 position = away;
            EnemyCombatant combatant = new(
                () => position, events, actorId: 9100 + tick, maxHealth: 1_000_000, attackDamage: 1, attackIntervalSeconds: 1f);
            EnemyActor enemy = new(combatant, away, aggroRange: 0f, attackRange: 0f, moveSpeed: 0f, displayName: "Wolf", level: 1);
            runtime.Enemies.Add(enemy);
            enemies.Add(enemy);
        }

        cast = now;
        Assert.True(runtime.ProcessAuthoritativeAction(new PlayerActionMessage(caster, 1, new SkillUseIntent(cleave))).Accepted);
        for (int tick = 1; tick <= ticks; tick++)
        {
            enemies[tick - 1].SetPosition(inArc);
            WaveIRuntimeKit.Tick(runtime, ref now, 1);
            enemies[tick - 1].SetPosition(away);
        }

        Assert.Equal([8, 9, 10, 11, 12, 13], hits.Select(h => h.Tick));
        Assert.Equal([9108, 9109, 9110, 9111, 9112, 9113], hits.Select(h => h.Actor));
    }
}

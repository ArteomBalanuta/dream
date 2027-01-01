using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using OpenTK.Mathematics;
using Xunit;
using Xunit.Abstractions;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;
using Dream.Tests.Simulation.Runtime;

namespace Dream.Tests.Load;

// The server's share of casting (no network, no client): 25 seats among 60 enemies on the startup map, each
// casting whatever is ready for 64 s of game time, beside the same run without casts. Ticks are timed one
// after another, not paced. A machine doing other work gives wrong numbers, so it counts only when run alone.
// DREAM_LOAD_TEST=1; the numbers also go to artifacts/load/skill-casts.json.
[Collection(TimingSensitiveCollection.Name)]
public sealed class SkillCastLoadTests(ITestOutputHelper output)
{
    private const int Seats = 25;
    private const int Wolves = 60;
    private const int Ticks = 64 * SimulationClock.AuthoritativeTicksPerSecond;
    private const int WarmUpTicks = 12 * SimulationClock.AuthoritativeTicksPerSecond;
    private const double MaxMillisecondsAtP99 = 0.5;

    private static readonly string[] Skills =
    [
        "skill.whirlwind", "skill.leap-slam", "skill.ground-slam", "skill.dash-strike",
        "skill.multishot", "skill.falling-star", "skill.frost-nova", "skill.war-cry"
    ];

    private sealed record Run(
        double[] Milliseconds, Dictionary<string, int> Started, int Refused, Dictionary<string, int> Reasons, long Damage)
    {
        public double Mean => Milliseconds.Average();

        public double P99 => Milliseconds.Order().ElementAt((int)(Milliseconds.Length * 0.99));
    }

    [LoadFact]
    public void Twenty_Five_Casters_Fit_The_Tick()
    {
        // Warm-up: both kinds of run once, so that neither of the measured ones pays for the compiler.
        Play(casting: false, WarmUpTicks);
        Play(casting: true, WarmUpTicks);

        Run quiet = Play(casting: false, Ticks);
        Run casting = Play(casting: true, Ticks);

        double mean = casting.Mean - quiet.Mean;
        double p99 = casting.P99 - quiet.P99;
        string report = string.Create(
            CultureInfo.InvariantCulture,
            $"{Seats} seats, {Wolves} enemies, {Ticks} ticks; without casts mean {quiet.Mean:0.000} ms, p99 {quiet.P99:0.000} ms; " +
            $"with casts mean {casting.Mean:0.000} ms, p99 {casting.P99:0.000} ms; difference mean {mean:0.000} ms, p99 {p99:0.000} ms; " +
            $"{casting.Started.Values.Sum()} casts started, {casting.Refused} refused, {casting.Damage} damage to enemies");
        output.WriteLine(report);
        string directory = Path.Combine(LoadPaths.FindRepoRoot(), "artifacts", "load");
        Directory.CreateDirectory(directory);
        File.WriteAllText(
            Path.Combine(directory, "skill-casts.json"),
            JsonSerializer.Serialize(new { report, mean, p99, casting.Started, casting.Refused, casting.Reasons }));

        // The measurement says nothing unless every skill was cast and hits fell.
        Assert.All(Skills, key => Assert.True(casting.Started[key] > 0, $"{key} never started"));
        Assert.True(casting.Damage > 0, "no cast hit anything");
        Assert.True(p99 < MaxMillisecondsAtP99, report);
    }

    private static Run Play(bool casting, int ticks)
    {
        WorldSessionRuntime runtime = new(WorldDefaults.StartupFloorSize, WaveIRuntimeKit.FarStart, new SceneEventHub());
        using RuntimeAuthoritativeSessionHost host = new(runtime);
        PlayerSessionId[] seats = [.. Enumerable.Range(0, Seats).Select(i => new PlayerSessionId($"caster-{i:00}"))];
        foreach (PlayerSessionId seat in seats)
        {
            host.JoinSession(seat.Value, seat.Value);
        }

        ulong now = 0;
        void Tick(PlayerCommandFrame[] commands, QueuedPlayerAction[] actions, List<AuthoritativeActionResult>? results)
        {
            IReadOnlyList<AuthoritativeActionResult> answered = host.AdvanceTick(
                ++now, SimulationClock.FixedDeltaSeconds, commands, actions, PlayerSimulationTuning.AuthoritativeDefault);
            results?.AddRange(answered);
        }

        // Spread over the middle of the map, on the first places from which each seat can call a star: parts of
        // the map are built over.
        Assert.True(ContentCatalog.Shipped.TryGetSkill(CastRig.Star, out SkillDefinition? star));
        Vector3[] stars = new Vector3[Seats];
        int seated = 0;
        for (int cell = 0; cell < 81 && seated < Seats; cell++)
        {
            IAuthoritativePlayerTarget target = WaveIRuntimeKit.Target(runtime, seats[seated].Value);
            // 40 has no common divisor with 81, so the cells are visited all over and each once.
            int spread = cell * 40 % 81;
            target.SetWorldPosition(new Vector3(16f + (spread % 9 * 3f), target.Position.Y, 16f + (spread / 9 * 3f)));
            if (StarPlace(runtime, target, star!) is Vector3 place)
            {
                stars[seated++] = place;
            }
        }

        Assert.Equal(Seats, seated);

        for (int i = 0; i < 10; i++)
        {
            Tick([], [], null);
        }

        Tick([.. seats.Select(seat => CastRig.Command(seat, 1, combat: true))], [], null);
        Vector3[] homes = [.. seats.Select(seat => WaveIRuntimeKit.Target(runtime, seat.Value).Position)];

        // Ten rows of six between and around them, so that every seat has enemies within reach.
        EnemyActor[] wolves = new EnemyActor[Wolves];
        for (int i = 0; i < Wolves; i++)
        {
            Vector3 place = new(11f + (i % 6 * 6f), homes[0].Y - 0.5f, 13f + (i / 6 * 3f));
            EnemyCombatant combatant = new(
                () => place, new SceneEventHub(), actorId: 9600 + i, maxHealth: 1_000_000_000, attackDamage: 1, attackIntervalSeconds: 1f);
            wolves[i] = new EnemyActor(combatant, place, aggroRange: 0f, attackRange: 0f, moveSpeed: 0f, displayName: "Wolf", level: 1);
            runtime.Enemies.Add(wolves[i]);
        }

        double[] milliseconds = new double[ticks];
        Dictionary<string, int> started = Skills.ToDictionary(key => key, _ => 0);
        int refused = 0;
        Dictionary<string, int> reasons = [];
        ulong[] sequences = new ulong[Seats];
        int[] next = [.. Enumerable.Range(0, Seats)];
        ulong receiveOrder = 0;
        List<QueuedPlayerAction> actions = [];
        List<AuthoritativeActionResult> results = [];
        Dictionary<(string, ulong), string> asked = [];
        for (int tick = 0; tick < ticks; tick++)
        {
            actions.Clear();
            results.Clear();
            for (int i = 0; i < Seats; i++)
            {
                IAuthoritativePlayerTarget target = WaveIRuntimeKit.Target(runtime, seats[i].Value);
                target.Combatant.Health.SetAuthoritativeState(
                    target.Combatant.Health.MaxHealth, target.Combatant.Health.MaxHealth);
                if (!casting || runtime.IsSeatLocked(seats[i]))
                {
                    continue;
                }

                Assert.True(runtime.Sessions.TryGet(seats[i], out ConnectedPlayer? player));
                target.Combatant.RestoreMana(target.Combatant.MaxMana);
                for (int offset = 0; offset < Skills.Length; offset++)
                {
                    string key = Skills[(next[i] + offset) % Skills.Length];
                    if (!player!.Cooldowns.IsReady(key, now + 1))
                    {
                        continue;
                    }

                    // Back home first: leaps and dashes would carry the seats away from the enemies.
                    target.SetWorldPosition(homes[i]);
                    Vector3 west = new(-1f, 0f, 0f);
                    Vector3? point = key switch
                    {
                        CastRig.Leap => homes[i] - new Vector3(0f, 0.5f, 0f) + (west * 3f),
                        CastRig.Star => stars[i],
                        _ => null
                    };
                    PlayerActionMessage message = new(seats[i], ++sequences[i], new SkillUseIntent(key, west, point));
                    actions.Add(new QueuedPlayerAction(++receiveOrder, seats[i], message));
                    asked[(seats[i].Value, sequences[i])] = key;
                    next[i] = (next[i] + offset + 1) % Skills.Length;
                    break;
                }
            }

            QueuedPlayerAction[] queued = [.. actions];
            long before = Stopwatch.GetTimestamp();
            Tick([], queued, results);
            runtime.ExportServerSnapshotEnvelope();
            milliseconds[tick] = Stopwatch.GetElapsedTime(before).TotalMilliseconds;

            foreach (AuthoritativeActionResult result in results)
            {
                if (result.Accepted)
                {
                    started[asked[(result.SessionId, result.ActionSequence)]]++;
                }
                else
                {
                    refused++;
                    string why = $"{asked[(result.SessionId, result.ActionSequence)]}: {result.Rejection?.Reason}";
                    reasons[why] = reasons.GetValueOrDefault(why) + 1;
                }
            }
        }

        long damage = wolves.Sum(wolf => (long)(wolf.Combatant.Health.MaxHealth - wolf.Combatant.Health.CurrentHealth));
        return new Run(milliseconds, started, refused, reasons, damage);
    }

    // The first point around the seat where the server accepts a star; null when there is none.
    private static Vector3? StarPlace(WorldSessionRuntime runtime, IAuthoritativePlayerTarget target, SkillDefinition star)
    {
        Vector3 feet = target.Position - new Vector3(0f, 0.5f, 0f);
        for (int metres = 3; metres <= 8; metres++)
        {
            for (int eighth = 0; eighth < 8; eighth++)
            {
                float angle = eighth * MathF.PI / 4f;
                Vector3 point = feet + (new Vector3(-MathF.Cos(angle), 0f, MathF.Sin(angle)) * metres);
                if (CastChecks.CheckStarPlace(star, runtime.Map, target.Position, target.EyePosition, point, out _)
                    == CastRefusal.None)
                {
                    return point;
                }
            }
        }

        return null;
    }
}

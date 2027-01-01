using System.Text;
using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Enemies;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;

namespace Dream.Tests.Simulation.Runtime;

// What a changed client can send for one of the eight: it is refused or it costs its sender, and nobody else
// notices.
public sealed class CastHostileTests
{
    private static readonly PlayerSessionId A = new("hostile-a");
    private static readonly PlayerSessionId B = new("hostile-b");

    private static readonly string[] Eight =
    [
        "skill.whirlwind", "skill.leap-slam", "skill.ground-slam", "skill.dash-strike",
        "skill.multishot", "skill.falling-star", "skill.frost-nova", "skill.war-cry"
    ];

    public static TheoryData<string> EverySkill()
    {
        TheoryData<string> data = [];
        foreach (string key in Eight)
        {
            data.Add(key);
        }

        return data;
    }

    private static bool NamesAPlace(string key) => key is "skill.leap-slam" or "skill.falling-star";

    private static Vector3 Feet(CastRig rig, PlayerSessionId session)
        => rig.Body(session).GetWorldPosition() - new Vector3(0f, 0.5f, 0f);

    // A request that says west and, where the skill names a place, 3 m that way.
    private static SkillUseIntent Intent(CastRig rig, PlayerSessionId session, string key, ulong? startCommand = null)
        => new(
            key,
            new Vector3(-1f, 0f, 0f),
            NamesAPlace(key) ? Feet(rig, session) + new Vector3(-3f, 0f, 0f) : null,
            startCommand);

    private static AuthoritativeActionResult Send(CastRig rig, ulong sequence, IPlayerActionPayload payload)
        => Assert.Single(rig.Send(new PlayerActionMessage(A, sequence, payload)));

    private static void Refused(CastRig rig, AuthoritativeActionResult result, CastRefusal refusal, int mana, string key)
    {
        Assert.Equal(CastChecks.Say(refusal), result.Rejection?.Reason);
        Assert.Equal(mana, rig.Target(A).Combatant.CurrentMana);
        Assert.True(rig.Seat(A).Cooldowns.IsReady(key, rig.Now));
        Assert.Empty(rig.Casts());
    }

    [Theory]
    [MemberData(nameof(EverySkill))]
    public void A_Bad_Aim_Is_Refused_Before_The_Map_Is_Read(string key)
    {
        using CastRig rig = new(A, B);
        int mana = rig.Target(A).Combatant.CurrentMana;
        ulong sequence = 0;
        foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            SkillUseIntent intent = Intent(rig, A, key);
            intent = NamesAPlace(key)
                ? intent with { AimPoint = new Vector3(bad, 1f, 40f) }
                : intent with { AimDirection = new Vector3(bad, 0f, 0f) };
            Refused(rig, Send(rig, ++sequence, intent), CastRefusal.BadAim, mana, key);
        }

        if (!NamesAPlace(key))
        {
            // No direction: the caster's facing.
            AuthoritativeActionResult faced = Send(rig, ++sequence, new SkillUseIntent(key));
            Assert.True(faced.Accepted, faced.Rejection?.Reason);
            Vector3 facing = rig.Target(A).Facing;
            facing.Y = 0f;
            CastEventDelta cast = Assert.Single(rig.Casts());
            Assert.Equal(facing.Normalized().X, cast.Direction.X, 0.001f);
            Assert.Equal(facing.Normalized().Z, cast.Direction.Z, 0.001f);
            return;
        }

        Refused(rig, Send(rig, ++sequence, new SkillUseIntent(key)), CastRefusal.BadAim, mana, key);
        // 60 m away, outside the world, where there is no ground: out of range, so the map was not asked.
        SkillUseIntent far = new(key, AimPoint: Feet(rig, A) + new Vector3(-60f, 0f, 0f));
        Refused(rig, Send(rig, ++sequence, far), CastRefusal.OutOfRange, mana, key);
    }

    // A number too large for its type, written into the message as it arrives.
    [Theory]
    [MemberData(nameof(EverySkill))]
    public void A_Number_Too_Large_For_The_Wire_Is_A_Bad_Aim(string key)
    {
        using CastRig rig = new(A, B);
        int mana = rig.Target(A).Combatant.CurrentMana;
        TransportJsonCodec codec = new();
        Vector3 marked = new(1234.5f, 0f, 0f);
        SkillUseIntent intent = NamesAPlace(key) ? new(key, AimPoint: marked) : new(key, marked);
        PlayerActionMessage message = new(A, 1, intent);
        string json = Encoding.UTF8.GetString(codec.Encode(
            new TransportEnvelope(TransportEnvelope.CurrentProtocolVersion, message.MessageKind, 1), message));
        Assert.Contains("1234.5", json);
        byte[] bytes = Encoding.UTF8.GetBytes(json.Replace("1234.5", "1e999"));

        PlayerActionMessage decoded = Assert.IsType<PlayerActionMessage>(codec.DecodeFromClient(bytes).Message);

        Refused(rig, Assert.Single(rig.Send(decoded)), CastRefusal.BadAim, mana, key);
    }

    [Theory]
    [MemberData(nameof(EverySkill))]
    public void Made_Up_Numbers_Gain_Nothing(string key)
    {
        // A command far ahead: sixteen ticks, then nothing.
        using (CastRig rig = new(A, B))
        {
            int mana = rig.Target(A).Combatant.CurrentMana;
            Assert.Empty(rig.Send(
                new PlayerActionMessage(A, 1, Intent(rig, A, key, startCommand: ulong.MaxValue))));
            rig.Tick(15);

            AuthoritativeActionResult late = Assert.Single(rig.Tick([]));

            Refused(rig, late, CastRefusal.TooLate, mana, key);
        }

        // A command long gone by: it starts now, on arrival. The same request again, beside it or later, starts
        // nothing.
        using (CastRig rig = new(A, B))
        {
            PlayerActionMessage request = new(A, 1, Intent(rig, A, key, startCommand: 0));

            AuthoritativeActionResult started = Assert.Single(rig.Send(request, request));

            Assert.True(started.Accepted, started.Rejection?.Reason);
            Assert.Equal(rig.Now, started.ServerTick);
            Assert.Equal(rig.Now, Assert.Single(rig.Casts()).StartTick);
            Assert.False(Assert.Single(rig.Send(request)).Accepted);
            Assert.Empty(rig.Casts());
        }
    }

    // What B sees of their own cast and attack, and of the enemy in front of them.
    private static List<string> Neighbour(string key, bool flooded)
    {
        using StrikeRig rig = new(A, B);
        CastRig cast = rig.Rig;
        // In front of B, wherever the rig has put them.
        EnemyActor wolf = rig.Enemy(1.5f);
        wolf.SetPosition(
            cast.Target(B).EyePosition + new Vector3(-1.5f, -WolfDefinition.CombatAnchorHeight, 0f));
        List<string> seen = [];
        List<AuthoritativeActionResult> own = [];
        ulong sequence = 20;
        Vector3 west = new(-1f, 0f, 0f);
        for (int tick = 0; tick < 100; tick++)
        {
            List<PlayerActionMessage> actions = [];
            if (flooded && tick < 50)
            {
                actions.Add(new PlayerActionMessage(A, ++sequence, Intent(cast, A, key)));
                actions.Add(new PlayerActionMessage(A, ++sequence, Intent(cast, A, key)));
            }

            if (tick == 5)
            {
                actions.Add(cast.Request(B, 1, "skill.whirlwind"));
            }
            else if (tick == 80)
            {
                actions.Add(new PlayerActionMessage(B, 2, new CombatUseIntent(cast.Target(B).EyePosition, west)));
            }

            foreach (AuthoritativeActionResult result in cast.Tick([], [.. actions]))
            {
                if (result.SessionId == A.Value)
                {
                    own.Add(result);
                }
                else
                {
                    seen.Add($"{tick}: {result.ActionSequence} {result.Accepted} {result.Rejection?.Reason}");
                }
            }

            seen.Add($"{tick}: wolf {wolf.Combatant.Health.CurrentHealth}");
        }

        if (flooded)
        {
            // Every request is answered once, one is paid for, and the others hear why not.
            Assert.Equal(100, own.Count);
            Assert.Single(own, result => result.Accepted);
            Assert.All(own.Where(result => !result.Accepted), result => Assert.Contains(
                result.Rejection!.Reason,
                new[] { CastChecks.Say(CastRefusal.StillCasting), CastChecks.Say(CastRefusal.OnCooldown) }));
            Assert.False(cast.Seat(A).Cooldowns.IsReady(key, cast.Now));
        }

        return seen;
    }

    [Theory]
    [MemberData(nameof(EverySkill))]
    public void A_Flood_Is_Harmless_And_Unnoticed(string key)
    {
        List<string> quiet = Neighbour(key, flooded: false);
        // The cast and the attack were accepted, and the enemy felt them.
        Assert.Equal(2, quiet.Count(line => line.Contains(" True ", StringComparison.Ordinal)));
        Assert.Contains(quiet, line => line.Contains("wolf", StringComparison.Ordinal)
            && !line.EndsWith("wolf 1000000", StringComparison.Ordinal));

        Assert.Equal(quiet, Neighbour(key, flooded: true));
    }

    [Theory]
    [MemberData(nameof(EverySkill))]
    public void Flipping_The_Mode_Only_Costs_The_Caster(string key)
    {
        using CastRig rig = new(A, B);
        int mana = rig.Target(A).Combatant.CurrentMana;
        int neighbour = rig.Target(B).Combatant.CurrentMana;
        AuthoritativeActionResult started = Send(rig, 1, Intent(rig, A, key));
        Assert.True(started.Accepted, started.Rejection?.Reason);
        int paid = rig.Target(A).Combatant.CurrentMana;
        Assert.True(paid < mana);
        rig.Casts();

        List<CastEndDelta> ends = [];
        ulong command = 10;
        for (int i = 0; i < 20; i++)
        {
            Assert.Empty(rig.Tick([CastRig.Command(A, ++command) with
            {
                RequestedMode = new PlayerModeSwitchIntent(
                    i % 2 == 0 ? PlayerInteractionMode.Building : PlayerInteractionMode.Combat)
            }]));
            ends.AddRange(rig.Runtime.ExportServerSnapshotEnvelope().CastEnds ?? []);
        }

        CastEndDelta end = Assert.Single(ends);
        Assert.Equal((rig.Target(A).ActorId, CastEndReason.LeftCombat), (end.ActorId, end.Reason));
        Assert.Null(rig.Runtime.CaptureRunningCasts());
        // Nothing comes back but what time brings, and the cooldown runs on.
        Assert.InRange(rig.Target(A).Combatant.CurrentMana, paid, mana - 1);
        Assert.Equal(CastChecks.Say(CastRefusal.OnCooldown), Send(rig, 2, Intent(rig, A, key)).Rejection?.Reason);
        Assert.Equal(neighbour, rig.Target(B).Combatant.CurrentMana);
        Assert.True(rig.Seat(B).Cooldowns.IsReady(key, rig.Now));
    }
}

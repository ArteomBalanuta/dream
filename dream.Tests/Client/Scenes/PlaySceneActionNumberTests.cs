using System.Reflection;
using OpenTK.Mathematics;
using Xunit;
using Dream.Client.Hover;
using Dream.Client.Input;
using Dream.Client.Replication;
using Dream.Client.Scenes;
using Dream.Multiplayer.Protocol;
using Dream.Rendering.Hud;
using Dream.Rendering.Ui;
using Dream.Server;
using Dream.Simulation.Combat;
using Dream.Simulation.Enemies;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;
using Dream.Tests.Integration;
using Dream.Tests.Server.Persistence.Migrations;

namespace Dream.Tests.Client.Scenes;

// A result message arriving in a real PlayScene (no GL) puts one number over the right actor.
public sealed class PlaySceneActionNumberTests
{
    private const string Session = "action-numbers";
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    private static async Task<WireLoopbackServer> StartAsync(MigrationTestDatabase db)
    {
        DedicatedServerHost host = ServerBootstrap.CreateAuthoritativeHost(
            ServerBootstrap.CreatePersistenceBundle(db.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)));
        return await WireLoopbackServer.StartAsync(host);
    }

    private static object? Field(PlayScene scene, string name) => typeof(PlayScene).GetField(name, Any)!.GetValue(scene);

    private static List<FloatingCombatTextRenderState> Numbers(HeadlessPlayScene client)
    {
        List<FloatingCombatTextRenderState> states = [];
        ((CombatFeedbackSystem)Field(client.Scene, "_combatFeedback")!).CollectRenderStates(states);
        return states;
    }

    private static void Apply(HeadlessPlayScene client, IActionResultPayload payload, bool accepted = true, string? session = null) =>
        client.Scene.ApplyReplicatedMessage(new ServerActionMessage(
            new AuthoritativeActionResult(session ?? client.SessionId, 1, 1, accepted, payload)));

    private static CombatResolutionResult Miss() => new(null, null, 0, false, 0, 0);

    private static EnemyActor[] AddEnemies(HeadlessPlayScene client, params int[] ids)
    {
        RemoteEnemyStateApplier.ApplyActorSnapshots(client.World.Enemies, ids
            .Select(id => new ActorSnapshot(id, CreatureKind.Enemy, null, new Vector3(8f, 1.5f, id - 3000f), -Vector3.UnitZ, 70, 100, true))
            .ToArray());
        return ids.Select(id =>
        {
            Assert.True(client.World.Enemies.TryGetEnemyByActorId(id, out EnemyActor? actor));
            return actor!;
        }).ToArray();
    }

    private static void Attack(HeadlessPlayScene client, EnemyActor enemy)
    {
        object controller = typeof(PlayScene).GetProperty("_clickMove", Any)!.GetValue(client.Scene)!;
        controller.GetType().GetField("_target", Any)!.SetValue(controller, new EnemyClickTarget(enemy, client.World.Enemies));
    }

    private static void Hover(HeadlessPlayScene client, EnemyActor enemy) =>
        typeof(PlayScene).GetField("_hover", Any)!.SetValue(
            client.Scene,
            default(HoverFrame) with { Current = new HoverTargetId(HoverKind.Enemy, enemy.Combatant.Actor.Id) });

    private static EnemyActor? Targeted(HeadlessPlayScene client)
    {
        object?[] arguments = [null];
        bool found = (bool)typeof(PlayScene).GetMethod("TryGetTargetedEnemy", Any)!.Invoke(client.Scene, arguments)!;
        return found ? (EnemyActor)arguments[0]! : null;
    }

    [Fact]
    public async Task AnOwnHeal_PutsOneNumberOverThePlayer_UnderTheClientRegistrysId()
    {
        using MigrationTestDatabase db = new();
        await using WireLoopbackServer server = await StartAsync(db);
        await using HeadlessPlayScene client = await HeadlessPlayScene.JoinAsync(server, Session);
        // The server's id of the player is another number than the client registry's.
        typeof(PlayScene).GetField("_serverLocalActorId", Any)!.SetValue(client.Scene, 4321);

        Apply(client, new AbilityUsedResult("skill.mend", 0, 0, 10));

        FloatingCombatTextRenderState state = Assert.Single(Numbers(client));
        Assert.Equal("+10", state.Text);
        Assert.Equal(FloatingCombatTextKind.Heal, state.Kind);
        Assert.Equal(client.World.Player.Combatant.Actor.Id, state.TargetId);
        Assert.Equal(client.World.Player.Combatant.GetCombatAnchorWorldPosition(), state.WorldAnchor);
    }

    [Fact]
    public async Task AMiss_StandsOverTheTargetedEnemy_ElseTheHoveredOne()
    {
        using MigrationTestDatabase db = new();
        await using WireLoopbackServer server = await StartAsync(db);
        await using HeadlessPlayScene client = await HeadlessPlayScene.JoinAsync(server, Session);
        EnemyActor[] enemies = AddEnemies(client, 3001, 3002);
        Attack(client, enemies[0]);
        Hover(client, enemies[1]);
        Assert.Same(enemies[0], Targeted(client));

        Apply(client, Miss());

        FloatingCombatTextRenderState state = Assert.Single(Numbers(client));
        Assert.Equal("Miss", state.Text);
        Assert.Equal(FloatingCombatTextKind.Miss, state.Kind);
        Assert.Equal(3001, state.TargetId);
        Assert.Equal(enemies[0].Combatant.GetCombatAnchorWorldPosition(), state.WorldAnchor);

        client.World.Enemies.Remove(3001);
        Assert.Null(Targeted(client));
        Apply(client, new AbilityUsedResult("skill.bolt", 0, 0, 0));

        Assert.Equal(2, Numbers(client).Count);
        Assert.Single(Numbers(client), number => number.TargetId == 3002 && number.Text == "Miss");
    }

    [Fact]
    public async Task ResultsWithNothingToShow_PutNoNumber()
    {
        using MigrationTestDatabase db = new();
        await using WireLoopbackServer server = await StartAsync(db);
        await using HeadlessPlayScene client = await HeadlessPlayScene.JoinAsync(server, Session);

        Assert.Null(Targeted(client));
        Apply(client, Miss());   // no targeted or hovered enemy

        EnemyActor[] enemies = AddEnemies(client, 3001);
        Attack(client, enemies[0]);
        Apply(client, Miss(), accepted: false);
        Apply(client, Miss(), session: "someone-else");
        Apply(client, new AbilityUsedResult("skill.mend", 0, 0, 0));
        Apply(client, new AbilityUsedResult("skill.cleave", 0, 0, 0));

        Assert.Empty(Numbers(client));
    }
}

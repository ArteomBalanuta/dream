using System.Reflection;
using System.Runtime.CompilerServices;
using Dream.Client.Scenes;
using Dream.Client.Presentation;
using Dream.Client.World;
using Dream.Multiplayer.Protocol;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Tests.Integration;
using Dream.Tests.Server.Persistence.Migrations;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Casts;

/// <summary>
/// Two real scenes on one server, without a window: one player casts, the other sees it. The one who sees gets, for
/// the motion step of each frame only, a Render that holds nothing but the motion system. Neither the step nor the
/// place for the system is offered by a contract, so this file looks them up by name.
/// </summary>
internal sealed class CastScene : IAsyncDisposable
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private const float Seconds = 1f / 64f;

    private delegate void AdvanceHook(
        in WorldSessionPresentationState presentation,
        IReadOnlyList<RemotePlayerPresentationState> remotePlayers,
        float seconds);

    private readonly MigrationTestDatabase _db;
    private readonly M4BRig _rig;
    private readonly MotionStage _stage;
    private readonly AdvanceHook _advance;
    private readonly FieldInfo _render;
    private readonly object _renderWithMotion;
    private readonly IActorPoseSource _poses;
    private ActorKey _caster;

    private CastScene(MigrationTestDatabase db, M4BRig rig)
    {
        _db = db;
        _rig = rig;
        _stage = MotionStage.Open();

        MethodInfo? advance = typeof(PlayScene).GetMethod("AdvanceActorMotion", Members);
        Assert.True(advance is not null, "PlayScene has no AdvanceActorMotion");
        _advance = advance!.CreateDelegate<AdvanceHook>(rig.A.Scene);

        FieldInfo? render = typeof(PlayScene).GetField("_render", Members);
        Assert.True(render is not null, "PlayScene has no field _render");
        _render = render!;
        _renderWithMotion = RuntimeHelpers.GetUninitializedObject(typeof(Render));
        FieldInfo? held = typeof(Render).GetField("<ActorMotion>k__BackingField", Members);
        Assert.True(held is not null, "Render has no property ActorMotion");
        object system = typeof(MotionStage).GetField("_poses", Members)!.GetValue(_stage)!;
        held!.SetValue(_renderWithMotion, system);
        _poses = (IActorPoseSource)system;
    }

    /// <summary>Both players joined, in Combat, and seen by the one who watches for a second.</summary>
    public static async Task<CastScene> OpenAsync()
    {
        Assert.True(FigureSwitch.UseNew, "the old figure is on: DREAM_NEW_FIGURE is set to something else than 1");
        MigrationTestDatabase db = new();
        M4BRig rig = await M4BRig.StartAsync(db);
        CastScene? scene = null;
        try
        {
            scene = new CastScene(db, rig);
            for (int i = 0; i < 64; i++) await scene.FrameAsync();
            return scene;
        }
        catch
        {
            await (scene?.DisposeAsync() ?? rig.DisposeAsync());
            throw;
        }
    }

    /// <summary>One tick of the server and one drawn frame of the watching scene.</summary>
    private async Task FrameAsync()
    {
        await _rig.StepAsync();
        HeadlessPlayScene watcher = _rig.A;
        ServerTickClock clock = Field<ServerTickClock>("_serverTickClock");
        clock.Advance(Seconds);
        IReadOnlyList<RemotePlayerPresentationState> others =
            Field<ClientScenePresenter>("_scenePresenter").BuildRemotePlayerStates(clock.RenderTick);
        RemotePlayerPresentationState other = Assert.Single(others);
        _caster = new ActorKey(ActorKind.RemotePlayer, other.ActorId);
        WorldSessionPresentationState presentation = watcher.World.CapturePresentationState(64f, frameSeconds: Seconds);

        object? before = _render.GetValue(watcher.Scene);
        _render.SetValue(watcher.Scene, _renderWithMotion);
        try
        {
            _advance(in presentation, others, Seconds);
        }
        finally
        {
            _render.SetValue(watcher.Scene, before);
        }
    }

    /// <summary>
    /// The caster as the other scene draws it: once before the cast, then every frame of two seconds. Red when the cast
    /// is refused, or its event never reaches the watching client.
    /// </summary>
    public async Task<(Figure Before, List<Figure> After)> CastAsync(string skill)
    {
        // A missing pose is reported after the cast's way to the watcher is shown to work.
        Figure? before = _poses.TryGet(_caster, out _) ? _stage.Read(_caster) : null;
        // Mend is refused at full health.
        _rig.Combatant(_rig.B).Health.ApplyDamage(50);
        await _rig.B.SendActionAsync(new SkillUseIntent(skill));

        List<Figure> after = [];
        for (int i = 0; i < 128; i++)
        {
            await FrameAsync();
            if (_poses.TryGet(_caster, out _)) after.Add(_stage.Read(_caster));
        }

        Assert.Contains(_rig.B.Applied.OfType<ServerActionMessage>(),
            m => m.Result.Accepted && m.Result.Payload is AbilityUsedResult used && used.Key == skill);
        Assert.Contains(_rig.A.Applied.OfType<ServerSnapshotMessage>(), m => m.Snapshot.CastEvents is { Count: > 0 });
        // Red here when no pose was solved.
        _stage.Read(_caster);
        Assert.NotNull(before);
        Assert.Equal(128, after.Count);
        return (before!, after);
    }

    private T Field<T>(string name) => (T)typeof(PlayScene).GetField(name, Members)!.GetValue(_rig.A.Scene)!;

    public async ValueTask DisposeAsync()
    {
        await _rig.DisposeAsync();
        _db.Dispose();
    }
}

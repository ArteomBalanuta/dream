using System.Diagnostics;
using Dream.Assets;
using Dream.Client.Scenes;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.Actors;
using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Equipment;
using Dream.Rendering.Outfit;
using Dream.Rendering.Shadows;
using Dream.Rendering.Sky;
using Dream.Server;
using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Tests.Integration;
using Dream.Tests.Simulation.Runtime;
using Dream.Tests.Server.Persistence.Migrations;
using Dream.Tests.Support;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

// The whole game: it can be played with the new figure, the first set is there, and drawing stays in budget.
[Collection(Dream.Tests.RenderThreadAffinityCollection.Name)]
public sealed class GameAcceptanceTests
{
    private const float Frame = 1f / 60f;
    private const int Figures = 8;
    private const int WarmFrames = 120;

    // Spec 10.1: at most 25 draws a geared player in the visible pass, so 200 for eight.
    private const int DrawsPerPlayer = 25;

    // Spec 10.1: the client keeps its 144 FPS cap, 6.94 ms a frame. Chosen: figures may take a quarter of it,
    // since terrain, enemies, effects and HUD need the rest.
    private const double FigureMilliseconds = 6.94 / 4;

    // Chosen: a pose or a piece that moves less than 2 px, or changes fewer than 4 pixels, cannot be seen.
    private const float SeenShift = 2f * PeopleJoints.Pixel;
    private const int SeenPixels = 4;

    private const string SetForTheEye =
        "The user looks at the plate set with grave mantle, long sword and kite shield on the local player in the game, "
        + "standing, walking, running and attacking (the capture of spec 9.2), and at the set pictures of spec 9.1; "
        + "this test does not verify the look.";

    private const string SpeedForTheEye =
        "The user looks at the crowd capture (eight geared players, twenty enemies, 1440 x 1024) and its frame rate "
        + "against the 144 FPS cap; this test measures only the figures' share and does not verify the frame rate.";

    private static readonly string[] SetForSlots =
    [
        "worn.head.greathelm", "worn.body.plate-cuirass", "worn.hands.plate-gauntlets", "worn.legs.plate-greaves",
        "worn.feet.plate-sabatons", "worn.back.grave-mantle", GameGear.Sword, GameGear.Shield,
    ];

    [AcceptanceFact("R013")]
    public async Task The_game_can_be_played_and_the_player_drawn()
    {
        // Its own limit: a game that stops answering fails here instead of hanging the run.
        PlayerEquipmentVisuals equipped = await PlayAsync().WaitAsync(TimeSpan.FromSeconds(120));
        PeopleStage.Run(stage =>
        {
            ActorKey player = new(ActorKind.LocalPlayer, 0);
            stage.Poses.Rest(player, Vector3.Zero);
            PeoplePicture armed = stage.Picture(PeopleStage.Request(player, equipped));
            Assert.True(armed.DifferingFrom(stage.Picture(PeopleStage.Request(player))) > 0,
                "R013: the equipped items change no pixel of the player");
        });
    }

    // R255 is judged by eye as well: see SetForTheEye, which its failures repeat.
    [AcceptanceFact("R255")]
    public void The_plate_set_with_sword_and_shield_stands_walks_runs_and_attacks()
    {
        AssertModels("R255", SetForSlots);
        ActorKey player = new(ActorKind.LocalPlayer, 0);
        PeopleStage.Run(stage =>
        {
            (string Name, float Speed, bool Attack)[] moments =
            [
                ("standing", 0f, false),
                ("walking", PlayerSimulationTuning.DefaultWalkSpeed, false),
                ("running", PlayerSimulationTuning.DefaultRunSpeed, false),
                ("attacking", 0f, true),
            ];
            List<Matrix4[][]> poses = [];
            List<PeoplePicture> pictures = [];
            foreach ((string name, float speed, bool attack) in moments)
            {
                ActorMotionSystem motion = new();
                stage.Poses.Motion = motion;
                ActorMotionInputs[] inputs = new ActorMotionInputs[1];
                List<Matrix4[]> samples = [];
                for (int frame = 0; frame < 90; frame++)
                {
                    Vector3 position = new(0f, 0f, frame * Frame * speed);
                    inputs[0] = Moving(player, position, speed, attack && frame >= 60 ? 1 : 0, GameGear.Plate);
                    motion.Advance(inputs, Frame);
                    Assert.True(motion.TryGet(player, out ActorPose? pose), $"R255: no pose is solved while {name}. {SetForTheEye}");
                    if (frame >= 60)
                    {
                        samples.Add(pose!.Joints.ToArray());
                    }

                    if (frame == 72)
                    {
                        stage.Aim(position);
                        pictures.Add(stage.Picture(PeopleStage.Request(player, GameGear.Plate)));
                    }
                }

                poses.Add([.. samples]);
            }

            for (int one = 0; one < moments.Length; one++)
            {
                for (int other = one + 1; other < moments.Length; other++)
                {
                    float shift = poses[one].Zip(poses[other], (a, b) => PeopleJoints.FarthestShift(a, b)).Max();
                    Assert.True(shift >= SeenShift && pictures[one].DifferingFrom(pictures[other]) > 0,
                        $"R255: {moments[one].Name} and {moments[other].Name} look alike: joints differ by {shift:0.###} rig units, "
                        + $"needs {SeenShift}. {SetForTheEye}");
                }
            }

            stage.Poses.Motion = null;
            stage.Poses.Rest(player, Vector3.Zero);
            stage.Aim(Vector3.Zero);
            PeoplePicture whole = stage.Picture(PeopleStage.Request(player, GameGear.Plate));
            List<string> failures = [];
            foreach (EquipmentSlot slot in PlayerEquipmentVisuals.KeyFields.Where(slot => GameGear.Plate.Get(slot) is not null))
            {
                int pixels = whole.DifferingFrom(stage.Picture(PeopleStage.Request(player, Without(GameGear.Plate, slot))));
                if (pixels < SeenPixels)
                {
                    failures.Add($"R255: {GameGear.Plate.Get(slot)} changes {pixels} pixels of the figure, needs {SeenPixels}. {SetForTheEye}");
                }
            }

            PeopleReport.None(failures);
        });
    }

    // R257 is judged by eye as well: see SpeedForTheEye, which its failures repeat.
    [AcceptanceFact("R257")]
    public void Eight_geared_players_fit_the_frame()
    {
        const int Measured = 300;
        PeopleStage.Run(stage =>
        {
            ActorMotionSystem motion = new();
            stage.Poses.Motion = motion;
            GameCrowd crowd = new(stage);
            ActorMotionInputs[] inputs = crowd.Actors.Select((actor, i) => Moving(actor, GameCrowd.Spot(i), 0f, 0, GameGear.Plate)).ToArray();
            motion.Advance(inputs, Frame);
            Assert.True(crowd.Actors.All(actor => motion.TryGet(actor, out _)), $"R257: no pose is solved for the eight players. {SpeedForTheEye}");
            stage.Load(stage.Figure, crowd.Requests);

            double[] milliseconds = new double[Measured];
            long allocated = 0;
            int draws = 0;
            for (int frame = -WarmFrames; frame < Measured; frame++)
            {
                long bytes = GC.GetAllocatedBytesForCurrentThread();
                long ticks = Stopwatch.GetTimestamp();
                motion.Advance(inputs, Frame);
                ticks = Stopwatch.GetTimestamp() - ticks;
                bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
                crowd.Draw();
                if (frame >= 0)
                {
                    milliseconds[frame] = (ticks + crowd.Ticks) * 1000.0 / Stopwatch.Frequency;
                    allocated += bytes + crowd.Allocated;
                    draws = Math.Max(draws, crowd.VisibleDraws);
                }

                GL.Finish();    // outside the measured time: the card must not queue frames up
            }

            Assert.True(crowd.Missed == 0, $"R257: {crowd.Missed} draws of the eight players drew nothing. {SpeedForTheEye}");
            double median = GameMeasure.Median(milliseconds);
            Assert.True(draws > 0 && draws <= Figures * DrawsPerPlayer && allocated == 0 && median <= FigureMilliseconds,
                $"R257: {draws} draws in the visible pass (at most {Figures * DrawsPerPlayer}), {allocated} bytes allocated in {Measured} "
                + $"frames (0), median CPU time {median:0.###} ms (at most {FigureMilliseconds:0.###}). {SpeedForTheEye}");
        });
    }

    [AcceptanceFact("R258")]
    public void A_geared_player_takes_at_most_25_draws()
    {
        AssertModels("R258", GameGear.Sets.SelectMany(set => GameGear.Ids(set.Gear)).Distinct().ToArray());
        ActorKey player = new(ActorKind.LocalPlayer, 0);
        PeopleStage.Run(stage =>
        {
            stage.Poses.Rest(player, Vector3.Zero);
            List<string> failures = [];
            foreach ((string set, PlayerEquipmentVisuals gear) in GameGear.Sets)
            {
                GameStandIns standIns = new(EquipmentCatalog.Shipped, GameGear.Ids(gear));
                foreach (string id in GameGear.Ids(gear))
                {
                    Assert.True(standIns.TryGet(id, out EquipmentItem? item) && item.Form != EquipmentForm.Model,
                        $"R258: {id} has no part model to stand in");
                }

                foreach ((string form, FigureRenderer figure) in new[] { ("models", stage.Figure), ("stand-ins", stage.NewFigure(standIns)) })
                {
                    stage.Load(figure, PeopleStage.Request(player, gear));
                    if (figure.LastDrawCalls is <= 0 or > DrawsPerPlayer)
                    {
                        failures.Add($"R258: the {set} set as {form} takes {figure.LastDrawCalls} draws, expected 1 to {DrawsPerPlayer}");
                    }
                }
            }

            PeopleReport.None(failures);
        });
    }

    [AcceptanceFact("R260")]
    public void Drawing_a_frame_allocates_nothing()
    {
        PeopleStage.Run(stage =>
        {
            GameCrowd crowd = new(stage);
            for (int i = 0; i < Figures; i++)
            {
                stage.Poses.Rest(crowd.Actors[i], GameCrowd.Spot(i));
            }

            stage.Load(stage.Figure, crowd.Requests);
            long allocated = 0;
            for (int frame = -WarmFrames; frame < 120; frame++)
            {
                for (int i = 0; i < Figures; i++)
                {
                    stage.Poses.Rest(crowd.Actors[i], GameCrowd.Spot(i));
                }

                crowd.Draw();
                allocated += frame >= 0 ? crowd.Allocated : 0;
            }

            Assert.True(crowd.Missed == 0, $"R260: {crowd.Missed} draws drew nothing, so nothing was measured");
            Assert.True(allocated == 0, $"R260: {allocated} bytes allocated in 120 warm frames of eight figures, expected 0");
        });
    }

    [AcceptanceFact("R261")]
    public void OpenGl_33_with_version_330_is_enough()
    {
        string folder = Path.Combine(RepoRoot.Find(), "dream", "shaders");
        Dictionary<string, string> sources = Directory.GetFiles(folder, "*.glsl")
            .ToDictionary(path => Path.GetFileName(path), File.ReadAllText);
        Dictionary<string, string> programs = sources.Where(file => GameMeasure.ShaderVersion(file.Value) is not null)
            .ToDictionary(file => file.Key, file => file.Value);
        Assert.NotEmpty(programs);
        PeopleReport.None(programs.Where(file => GameMeasure.ShaderVersion(file.Value) != "330")
            .Select(file => $"R261: {file.Key} says #version {GameMeasure.ShaderVersion(file.Value)}, not 330").ToArray());

        // The hidden context asks for 3.3 core, and its Render compiles the world programs.
        PeopleStage.Run(stage =>
        {
            List<string> failures = [];
            foreach ((string name, string source) in programs)
            {
                ShaderType type = name.Contains("vertex", StringComparison.OrdinalIgnoreCase) ? ShaderType.VertexShader : ShaderType.FragmentShader;
                int shader = GL.CreateShader(type);
                GL.ShaderSource(shader, GameMeasure.Included(source, include => sources[include]));
                GL.CompileShader(shader);
                GL.GetShader(shader, ShaderParameter.CompileStatus, out int compiled);
                if (compiled == 0)
                {
                    failures.Add($"R261: {name} does not compile: {GL.GetShaderInfoLog(shader)}");
                }

                GL.DeleteShader(shader);
            }

            PeopleReport.None(failures);
            ActorKey player = new(ActorKind.LocalPlayer, 0);
            stage.Poses.Rest(player, Vector3.Zero);
            while (GL.GetError() != ErrorCode.NoError)
            {
            }

            PeoplePicture picture = stage.Picture(PeopleStage.Request(player, GameGear.Plate));
            ErrorCode error = GL.GetError();
            Assert.True(error == ErrorCode.NoError && picture.Covered > 0,
                $"R261: the figure covers {picture.Covered} pixels and leaves the GL error {error}");
        });
    }

    private static ActorMotionInputs Moving(ActorKey actor, Vector3 position, float speed, int attack, PlayerEquipmentVisuals gear) => new(
        actor, "people", position, Vector3.UnitZ, Vector3.UnitZ * speed,
        MoveIntent: speed > 0f, Grounded: true, IsAlive: true, Discontinuity: false,
        AttackSerial: attack, AttackIntervalSeconds: 1f, MainHand: gear.MainHand, OffHand: gear.OffHand, WearsCloth: true);

    private static PlayerEquipmentVisuals Without(PlayerEquipmentVisuals gear, EquipmentSlot slot) => slot switch
    {
        EquipmentSlot.MainHand => gear with { MainHand = null },
        EquipmentSlot.OffHand => gear with { OffHand = null },
        EquipmentSlot.Head => gear with { Head = null },
        EquipmentSlot.Body => gear with { Body = null },
        EquipmentSlot.Hands => gear with { Hands = null },
        EquipmentSlot.Feet => gear with { Feet = null },
        EquipmentSlot.Legs => gear with { Legs = null },
        EquipmentSlot.Back => gear with { Back = null },
        _ => gear with { Companion = null },
    };

    // Every item has its own shipped model, not a stand-in.
    private static void AssertModels(string requirement, string[] ids)
    {
        string eye = requirement == "R255" ? " " + SetForTheEye : "";
        string[] missing = ids.Where(id => !File.Exists(AssetPaths.Animation($"equipment/{id}.glb"))).ToArray();
        Assert.True(missing.Length == 0,
            $"{requirement}: {ids.Length} worn and held models expected, {ids.Length - missing.Length} found in dream/animations/equipment; "
            + $"first missing: dream/animations/equipment/{missing.FirstOrDefault()}.glb.{eye}");
        string[] standIns = ids.Where(id => !EquipmentCatalog.Shipped.TryGet(id, out EquipmentItem? item) || item.Form != EquipmentForm.Model).ToArray();
        Assert.True(standIns.Length == 0,
            $"{requirement}: {ids.Length} models expected in the shipped catalogue, not there: {string.Join(", ", standIns)}.{eye}");
    }

    // Joins a real server, walks, attacks, drops an item and picks it up again, equips it, and plays on for
    // ten seconds of ticks. Returns what the player then holds.
    private static async Task<PlayerEquipmentVisuals> PlayAsync()
    {
        const string SessionId = "game-r013";
        const string Blade = "tool.field-blade";
        const int Ticks = 640;    // ten seconds at 64 Hz

        using MigrationTestDatabase database = new();
        DedicatedServerHost host = ServerBootstrap.CreateAuthoritativeHost(ServerBootstrap.CreatePersistenceBundle(
            database.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)));
        await using WireLoopbackServer server = await WireLoopbackServer.StartAsync(host);
        server.Runtime.EnemyContent = ContentCatalog.Shipped;
        await using HeadlessPlayScene client = await HeadlessPlayScene.JoinAsync(server, SessionId);
        PlayerSessionId session = new(SessionId);
        int ticks = 0;

        async Task StepAsync(PlayerMoveIntent move, bool attack)
        {
            foreach (var enemy in server.Runtime.Enemies.ActiveActors)
            {
                enemy.SetPosition(new Vector3(45f, 1f, 45f));    // out of the player's way
            }

            await client.SendCommandAsync(move, Vector3.UnitZ, attack);
            await server.TickAsync();
            Assert.True(await client.FlushAsync());
            await client.PumpToSnapshotAsync(server.Runtime.CurrentServerTick + 1 - (ulong)server.Service.SnapshotIntervalTicks);
            ticks++;
        }

        async Task ActAsync(IPlayerActionPayload action)
        {
            ulong sequence = await client.SendActionAsync(action);
            for (int i = 0; i < 8; i++)
            {
                await StepAsync(PlayerMoveIntent.None, attack: false);
                ServerActionMessage? answer = client.Applied.OfType<ServerActionMessage>().FirstOrDefault(m => m.Result.ActionSequence == sequence);
                if (answer is not null)
                {
                    Assert.True(answer.Result.Accepted, $"R013: {action.GetType().Name} was refused: {answer.Result.Rejection?.Reason}");
                    return;
                }
            }

            Assert.Fail($"R013: no answer to {action.GetType().Name}");
        }

        PlayerInventorySnapshot Inventory() => server.Runtime.TryCaptureInventorySnapshot(session)!.Value;

        Vector3 start = WaveIRuntimeKit.Target(server.Runtime, SessionId).Position;
        for (int i = 0; i < 64; i++)
        {
            await StepAsync(new PlayerMoveIntent(1f, 0f), attack: false);
        }

        Vector3 walked = WaveIRuntimeKit.Target(server.Runtime, SessionId).Position;
        Assert.True(Vector3.Distance(start, walked) > 0.25f, $"R013: a second of walking moved the player from {start} to {walked}");
        for (int i = 0; i < 64; i++)
        {
            await StepAsync(PlayerMoveIntent.None, attack: true);
        }

        InventorySlotSnapshot blade = Inventory().Slots.First(slot => slot.Item?.ItemKind == Blade);
        long id = blade.Item!.Value.ItemInstanceId;
        await ActAsync(new InventoryDropIntent(blade.SlotIndex, id));
        await ActAsync(new GroundPickupIntent(id));
        InventorySlotSnapshot again = Inventory().Slots.First(slot => slot.Item?.ItemInstanceId == id);
        await ActAsync(new InventoryEquipIntent(again.SlotIndex));
        while (ticks < Ticks)
        {
            await StepAsync(PlayerMoveIntent.None, attack: false);
        }

        // What the client itself would dress its player in, from the inventory the server told it.
        PlayerEquipmentVisuals held = PlayScene.ReadEquipment(client.Inventory, new EquipmentLoadout()).Visuals;
        Assert.True(held.MainHand == "held.tool.blade" && held.OffHand == "held.tool.torch",
            $"R013: after equipping, the client shows {held.MainHand} and {held.OffHand}, expected held.tool.blade and held.tool.torch");
        return held;
    }
}

// Eight figures in plate gear and the frame the client draws of them: the casters of last frame into the sun
// map and four fires' tiles (17 views), then the visible pass. Only the renderer's calls are measured.
internal sealed class GameCrowd
{
    private const int Fires = 4;

    private readonly PeopleStage _stage;
    private readonly ShadowCasterView[] _views = new ShadowCasterView[1 + (Fires * FireShadowAtlas.FaceCount)];

    public GameCrowd(PeopleStage stage)
    {
        _stage = stage;
        Actors = Enumerable.Range(0, 8).Select(i => new ActorKey(i == 0 ? ActorKind.LocalPlayer : ActorKind.RemotePlayer, i)).ToArray();
        Requests = Actors.Select(actor => PeopleStage.Request(actor, GameGear.Plate)).ToArray();
        Vector3 focus = Vector3.Zero;
        stage.Aim(focus);

        Vector4 sun = SkyModel.Evaluate(0.5f).Lighting.SunDirection;
        ShadowFrame frame = ShadowFrame.ForSun(focus, sun.Xyz, sun.Y, ShadowSettings.SunResolution, 1f);
        Matrix4 identity = Matrix4.Identity;
        ViewFrustum sunFrustum = ShadowCasterSelection.SunFrustum(in frame.SunLightViewProjection);
        _views[0] = new ShadowCasterView(in identity, in frame.SunLightViewProjection, in sunFrustum, focus);
        Matrix4 projection = FireShadowAtlas.FaceProjection(0.1f, 12f);
        for (int fire = 0; fire < Fires; fire++)
        {
            Vector3 flame = new(fire < 2 ? -3f : 3f, 1f, fire % 2 == 0 ? -3f : 3f);
            for (int face = 0; face < FireShadowAtlas.FaceCount; face++)
            {
                Matrix4 view = FireShadowAtlas.FaceView(flame, face);
                ViewFrustum frustum = ShadowCasterSelection.FireFaceFrustum(in view, in projection);
                _views[1 + (fire * FireShadowAtlas.FaceCount) + face] = new ShadowCasterView(in view, in projection, in frustum, focus);
            }
        }
    }

    public ActorKey[] Actors { get; }

    public FigureRequest[] Requests { get; }

    // Of the last frame.
    public long Ticks { get; private set; }

    public long Allocated { get; private set; }

    public int VisibleDraws { get; private set; }

    // Over all frames.
    public int Missed { get; private set; }

    // Two rows of four, all on screen.
    public static Vector3 Spot(int i) => new(((i % 4) * 1.2f) - 1.8f, 0f, ((i / 4) * 1.6f) - 0.8f);

    public void Draw()
    {
        Shader depth = _stage.Render.GetShader(Render.ShadowDepthShaderName);
        ShadowMapTargets targets = _stage.Render.ShadowTargets!;
        FigureRenderer figure = _stage.Figure;
        Ticks = 0;
        Allocated = 0;
        VisibleDraws = 0;

        for (int view = 0; view < _views.Length; view++)
        {
            if (view == 0)
            {
                targets.BeginSun();
            }
            else
            {
                targets.BeginFireTile((view - 1) / FireShadowAtlas.FaceCount, (view - 1) % FireShadowAtlas.FaceCount);
            }

            depth.Use();
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            long ticks = Stopwatch.GetTimestamp();
            figure.DrawCasters(depth, in _views[view]);
            Ticks += Stopwatch.GetTimestamp() - ticks;
            Allocated += GC.GetAllocatedBytesForCurrentThread() - bytes;
        }

        targets.End();
        _stage.BeginPicture();
        {
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            long ticks = Stopwatch.GetTimestamp();
            figure.ClearCasters();
            figure.BeginFrame();
            for (int i = 0; i < Requests.Length; i++)
            {
                if (_stage.DrawOne(figure, in Requests[i]))
                {
                    VisibleDraws += figure.LastDrawCalls;
                }
                else
                {
                    Missed++;
                }
            }

            Ticks += Stopwatch.GetTimestamp() - ticks;
            Allocated += GC.GetAllocatedBytesForCurrentThread() - bytes;
        }
    }
}

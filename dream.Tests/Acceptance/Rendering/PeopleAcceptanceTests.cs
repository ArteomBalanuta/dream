using Dream.Assets;
using Dream.Rendering.Actors;
using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Dream.Simulation.Players;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

// Everyone alike: local players, remote players and villagers have one figure, rig and drawing (D-27).
[Collection(Dream.Tests.RenderThreadAffinityCollection.Name)]
public sealed class PeopleAcceptanceTests
{
    private const float Frame = 1f / 60f;

    // A walk or an attack that moves no joint by 2 px would not be seen.
    private const float SeenShift = 2f * PeopleJoints.Pixel;

    // Chosen: two solves of the same facts may differ only by float rounding.
    private const float SameValue = 1e-3f;

    // Chosen: breathing moves less than a pixel, so the idle only has to move the chest by more than rounding.
    private const float BreathingValue = 2e-3f;

    private const int JointCount = 58;

    private static readonly string[] Villagers = ["npc.smith", "npc.warden", "npc.vendor"];

    private static readonly PlayerEquipmentVisuals Geared = new(
        "held.weapon.sword", "held.shield.kite", "worn.head.greathelm", "worn.body.plate-cuirass",
        "worn.hands.plate-gauntlets", "worn.feet.plate-sabatons", "worn.legs.plate-greaves", "worn.back.grave-mantle",
        "worn.companion.ember-wisp");

    [AcceptanceFact("R076")]
    public void A_remote_player_moves_and_is_drawn_as_well_as_the_local_one()
    {
        ActorKey local = new(ActorKind.LocalPlayer, 0);
        ActorKey remote = new(ActorKind.RemotePlayer, 7);
        ActorKey bystander = new(ActorKind.RemotePlayer, 8);    // walks the same way and never attacks
        ActorMotionSystem motion = new();
        PeopleStage.Run(stage =>
        {
            stage.Poses.Motion = motion;
            float walked = 0f;
            float attacked = 0f;
            Matrix4[] first = [];
            ActorMotionInputs[] inputs = new ActorMotionInputs[3];
            for (int frame = 0; frame < 120; frame++)
            {
                Vector3 position = new(0f, 0f, frame * Frame * PlayerSimulationTuning.DefaultWalkSpeed);
                int attack = frame >= 60 ? 1 : 0;
                inputs[0] = Walking(local, position, attack);
                inputs[1] = Walking(remote, position, attack);
                inputs[2] = Walking(bystander, position, 0);
                motion.Advance(inputs, Frame);
                ActorPose one = Solved(motion, local);
                ActorPose other = Solved(motion, remote);
                float difference = PeopleJoints.LargestDifference(one.Joints, other.Joints);
                Assert.True(difference <= SameValue,
                    $"R076: at frame {frame} the joints of the local and the remote player differ by {difference:0.####}, limit {SameValue}");
                if (frame == 0)
                {
                    first = one.Joints.ToArray();
                }

                walked = Math.Max(walked, PeopleJoints.FarthestShift(first, one.Joints));
                attacked = Math.Max(attacked, PeopleJoints.FarthestShift(Solved(motion, bystander).Joints, other.Joints));
                if (frame is 30 or 75 or 119)
                {
                    stage.Aim(position);
                    int pixels = stage.Picture(PeopleStage.Request(local, Geared))
                        .DifferingFrom(stage.Picture(PeopleStage.Request(remote, Geared)));
                    Assert.True(pixels == 0, $"R076: at frame {frame} the remote player is drawn differently in {pixels} pixels");
                }
            }

            Assert.True(walked >= SeenShift, $"R076: walking moved no joint by {SeenShift} rig units, only {walked:0.###}");
            Assert.True(attacked >= SeenShift, $"R076: the attack moved no joint by {SeenShift} rig units, only {attacked:0.###}");
        });
    }

    [AcceptanceFact("R077")]
    public void Villagers_have_a_figure_and_an_idle_of_the_players_quality()
    {
        Dictionary<string, PeopleModel> models = VillagerModels("R077");
        List<string> failures = [];
        foreach ((string villager, PeopleModel model) in models)
        {
            if (model.Joints.Count != JointCount || model.Skins != 1 || model.SkinnedNodes != 1 || model.Primitives != 1)
            {
                failures.Add($"R077 {villager}: {model.Joints.Count} joints, {model.Skins} skins, {model.SkinnedNodes} skinned meshes, "
                    + $"{model.Primitives} primitives; expected {JointCount}, 1, 1, 1");
            }
        }

        PeopleReport.None(failures);
        PeopleStage.Run(stage =>
        {
            foreach (string villager in Villagers)
            {
                AssertDrawn(stage, "R077", villager);
                AssertIdleMovesTheChest("R077", villager);
            }
        });
    }

    [AcceptanceFact("R079")]
    public void Villagers_are_the_players_figure_and_skeleton_dressed_differently()
    {
        Dictionary<string, PeopleModel> models = VillagerModels("R079");
        List<string> failures = [];
        foreach ((string villager, PeopleModel model) in models)
        {
            string[] missing = HumanJoints.Names.Except(model.Joints, StringComparer.Ordinal).ToArray();
            if (model.Joints.Count != JointCount || missing.Length > 0)
            {
                failures.Add($"R079 {villager}: {model.Joints.Count} joints, {missing.Length} of the rig's missing; expected the rig's {JointCount}");
            }

            if (model.Texture.Length == 0)
            {
                failures.Add($"R079 {villager}: no base colour texture");
            }
        }

        int dresses = models.Values.Select(model => model.Texture).Distinct().Count();
        if (dresses != Villagers.Length)
        {
            failures.Add($"R079: {dresses} different textures among the villagers, expected {Villagers.Length}");
        }

        PeopleReport.None(failures);
        PeopleStage.Run(stage =>
        {
            Dictionary<string, PeoplePicture> pictures = Villagers.ToDictionary(villager => villager, villager => AssertDrawn(stage, "R079", villager));
            foreach ((string one, string other) in new[] { (Villagers[0], Villagers[1]), (Villagers[0], Villagers[2]), (Villagers[1], Villagers[2]) })
            {
                Assert.True(pictures[one].DifferingFrom(pictures[other]) > 0, $"R079: {one} and {other} are drawn the same");
            }

            foreach (string villager in Villagers)
            {
                AssertIdleMovesTheChest("R079", villager);
            }
        });
    }

    // The network carries the visual id of nine slots (PlayerEquipmentVisuals.Format). It does not carry the
    // neck and the two rings, which are never drawn; nor what only the local player's own screen shows: the
    // silhouette behind walls and a capture's gear preview.
    [AcceptanceFact("R078")]
    public void A_player_looks_the_same_to_others_as_to_themselves()
    {
        string? wire = PlayerEquipmentVisuals.Format(Geared);
        PlayerEquipmentVisuals received = PlayerEquipmentVisuals.Parse(wire);
        Assert.Equal(Geared, received);
        PeopleStage.Run(stage =>
        {
            ActorKey local = new(ActorKind.LocalPlayer, 0);
            ActorKey remote = new(ActorKind.RemotePlayer, 7);
            stage.Poses.Rest(local, Vector3.Zero);
            stage.Poses.Rest(remote, Vector3.Zero);
            PeoplePicture own = stage.Picture(PeopleStage.Request(local, Geared));
            PeoplePicture seen = stage.Picture(PeopleStage.Request(remote, received));
            int pixels = own.DifferingFrom(seen);
            Assert.True(pixels == 0, $"R078: {pixels} pixels differ between what the player sees and what others see");
            int worn = own.DifferingFrom(stage.Picture(PeopleStage.Request(local)));
            Assert.True(worn > 0, "R078: the equipment changes no pixel of the figure, so sameness proves nothing");
        });
    }

    private static ActorMotionInputs Walking(ActorKey actor, Vector3 position, int attack) => new(
        actor, "people", position, Vector3.UnitZ, Vector3.UnitZ * PlayerSimulationTuning.DefaultWalkSpeed,
        MoveIntent: true, Grounded: true, IsAlive: true, Discontinuity: false,
        AttackSerial: attack, AttackIntervalSeconds: 1f, MainHand: Geared.MainHand, OffHand: Geared.OffHand);

    private static ActorPose Solved(ActorMotionSystem motion, ActorKey actor)
    {
        Assert.True(motion.TryGet(actor, out ActorPose? pose),
            $"ActorMotionSystem.TryGet answered false for {actor.Kind} {actor.Id}: no pose is solved");
        return pose!;
    }

    private static Dictionary<string, PeopleModel> VillagerModels(string requirement)
    {
        string[] paths = Villagers.Select(HumanFigure.VillagerModelPath).Distinct().ToArray();
        string[] found = paths.Where(path => File.Exists(AssetPaths.Animation(path))).ToArray();
        Assert.True(found.Length == Villagers.Length,
            $"{requirement}: {Villagers.Length} villager models expected, {found.Length} found "
            + $"(dream/animations/{string.Join(", dream/animations/", paths.Except(found))} missing)");
        return Villagers.ToDictionary(villager => villager, villager =>
        {
            string path = AssetPaths.Animation(HumanFigure.VillagerModelPath(villager));
            return PeopleModel.Read(File.ReadAllBytes(path), Path.GetDirectoryName(path)!);
        });
    }

    private static PeoplePicture AssertDrawn(PeopleStage stage, string requirement, string villager)
    {
        ActorKey actor = new(ActorKind.Villager, 100);
        stage.Poses.Motion = null;
        stage.Poses.Rest(actor, Vector3.Zero);
        stage.Aim(Vector3.Zero);
        PeoplePicture picture = stage.Picture(PeopleStage.Request(actor, body: HumanFigure.VillagerModelPath(villager)));
        Assert.True(picture.Covered > 0, $"{requirement} {villager}: the villager covers no pixel");
        return picture;
    }

    private static void AssertIdleMovesTheChest(string requirement, string villager)
    {
        ActorKey actor = new(ActorKind.Villager, Array.IndexOf(Villagers, villager) + 1);
        ActorMotionSystem motion = new();
        ActorMotionInputs[] inputs =
        [
            new(actor, villager, Vector3.Zero, Vector3.UnitZ, Vector3.Zero,
                MoveIntent: false, Grounded: true, IsAlive: true, Discontinuity: false, InCombat: false),
        ];
        int chest = HumanJoints.IndexOf(HumanJoints.Spine2);
        Matrix4[] first = [];
        float moved = 0f;
        for (int frame = 0; frame < 4 * 60; frame++)
        {
            motion.Advance(inputs, Frame);
            ActorPose pose = Solved(motion, actor);
            if (frame == 0)
            {
                first = [pose.Joints[chest]];
            }

            moved = Math.Max(moved, PeopleJoints.LargestDifference(first, pose.Joints.Slice(chest, 1)));
        }

        Assert.True(moved > BreathingValue,
            $"{requirement} {villager}: the idle moved the chest by {moved:0.####} in 4 s, needs more than {BreathingValue}");
    }
}

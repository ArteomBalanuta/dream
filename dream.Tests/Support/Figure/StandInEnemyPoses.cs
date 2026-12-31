using Dream.Rendering.Contracts;
using Dream.Rendering.Models;
using OpenTK.Mathematics;
using SharpGLTF.Schema2;

namespace Dream.Tests.Support.Figure;

// Enemy poses a test lists by hand. Nothing is loaded from a file or drawn.
internal sealed class StandInEnemyPoses : IEnemyPoseSource
{
    private EnemyPose[] _enemies = [];

    public ReadOnlySpan<EnemyPose> Enemies => _enemies;

    // A new frame with these enemies and no others, the living before the corpses.
    public void Advance(params ReadOnlySpan<EnemyPose> enemies)
    {
        EnemyPose[] given = enemies.ToArray();
        _enemies = [.. given.Where(enemy => !enemy.IsCorpse), .. given.Where(enemy => enemy.IsCorpse)];
    }

    // An enemy at the origin with an instance of its own, over a skeleton of one node and no clips.
    public static EnemyPose Enemy(int actorId, bool corpse = false, string modelPath = "enemies/wolf.glb")
    {
        ModelRoot root = ModelRoot.CreateModel();
        root.UseScene("scene").CreateNode("node");
        AnimatedModelSkeleton skeleton = new(root, new Dictionary<string, SharpGLTF.Schema2.Animation>(), skinJoints: null);

        return new EnemyPose(actorId, modelPath, new AnimatedModelInstance(skeleton), Matrix4.Identity, Vector3.Zero, corpse);
    }
}

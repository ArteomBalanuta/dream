using System.Text.Json;
using Dream.Assets;
using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Dream.Tests.Acceptance.Figure;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.ActorAnimation;

// The game and the art tools' ClipPlayer pose the same moments alike. clip-moments.json holds the tools' poses;
// tools/ui-assets/tests/clips/check_play_parity.py writes it and proves it current.
public sealed class ClipPlayerParityTests
{
    private const float WalkSpeed = .64f;
    private const float DegreesApart = .5f;
    private const float UnitsApart = .005f;

    private static readonly ActorKey Actor = new(ActorKind.RemotePlayer, 3);

    [Theory]
    [InlineData("idle-to-walk")]
    [InlineData("walk-to-idle")]
    public void TheGameAgreesWithClipPlayer(string name)
    {
        using JsonDocument stored = JsonDocument.Parse(File.ReadAllText(Path.Combine(
            RigMeasure.RepositoryRoot(), "dream.Tests", "Rendering", "Animation", "clip-moments.json")));
        int perSecond = stored.RootElement.GetProperty("framesPerSecond").GetInt32();
        int switchFrame = (int)MathF.Round(stored.RootElement.GetProperty("switchAt").GetSingle() * perSecond);
        JsonElement change = stored.RootElement.GetProperty("changes").EnumerateArray()
            .Single(entry => entry.GetProperty("name").GetString() == name);
        bool walksFirst = change.GetProperty("first").GetString() == "forward-walk";
        Dictionary<int, JsonElement> moments = change.GetProperty("moments").EnumerateArray()
            .ToDictionary(moment => moment.GetProperty("frame").GetInt32(), moment => moment.GetProperty("joints"));

        ActorMotionSystem motion = new(Path.GetDirectoryName(AssetPaths.Animation("actions.json"))!, Assert.Fail);
        Assert.True(SpinWait.SpinUntil(() => motion.PendingClips == 0, TimeSpan.FromSeconds(30)), "clips still load");
        float seconds = 1f / perSecond, z = 0f;
        int compared = 0;
        List<string> apart = [];
        for (int frame = 0; frame <= moments.Keys.Max(); frame++)
        {
            // The first frame stands where it is; the change happens in the frame after the switch.
            bool walking = walksFirst == (frame <= switchFrame);
            z += walking && frame > 0 ? WalkSpeed * seconds : 0f;
            motion.Advance(
                [new ActorMotionInputs(Actor, "someone", new Vector3(0f, 0f, z), Vector3.UnitZ,
                    walking ? Vector3.UnitZ * WalkSpeed : Vector3.Zero, MoveIntent: walking, Grounded: true,
                    IsAlive: true, Discontinuity: false)],
                seconds);
            if (!moments.TryGetValue(frame, out JsonElement joints))
            {
                continue;
            }

            compared++;
            if (!Steady(name, frame))
            {
                continue;
            }

            Assert.True(motion.TryGet(Actor, out ActorPose? pose));
            Compare(pose, joints, frame, apart);
        }

        Assert.Equal(moments.Count, compared);
        Assert.True(apart.Count == 0, string.Join('\n', apart));
    }

    // ClipPlayer keeps the simple form: it has no foot lock, no start and no stop. Until it is brought level the two agree
    // where the game adds nothing: before a change, and in the stride a while after it. A stop leaves the feet where
    // they came to stand.
    private static bool Steady(string change, int frame) => frame <= 60 || (change == "idle-to-walk" && frame >= 108);

    // The furthest joint of a moment, if it is too far: its place, or the turn from one to the other.
    private static void Compare(ActorPose pose, JsonElement joints, int frame, List<string> apart)
    {
        float units = 0f, degrees = 0f;
        string farthest = string.Empty, turned = string.Empty;
        ReadOnlySpan<Matrix4> shown = pose.Joints;
        Assert.Equal(shown.Length, joints.GetArrayLength());
        for (int joint = 0; joint < shown.Length; joint++)
        {
            float[] v = [.. joints[joint].EnumerateArray().Select(value => value.GetSingle())];
            float distance = (shown[joint].Row3.Xyz - new Vector3(v[0], v[1], v[2])).Length;
            // The tools store rows of a column-vector turn; the game's matrix is its transpose.
            Matrix3 theirs = new(v[3], v[6], v[9], v[4], v[7], v[10], v[5], v[8], v[11]);
            Matrix3 between = new Matrix3(shown[joint]) * Matrix3.Transpose(theirs);
            float angle = MathHelper.RadiansToDegrees(MathF.Acos(Math.Clamp((between.Trace - 1f) / 2f, -1f, 1f)));
            if (distance > units)
            {
                (units, farthest) = (distance, HumanJoints.Names[joint]);
            }

            if (angle > degrees)
            {
                (degrees, turned) = (angle, HumanJoints.Names[joint]);
            }
        }

        if (units > UnitsApart || degrees > DegreesApart)
        {
            apart.Add($"frame {frame}: {farthest} {units:0.#####} units, {turned} {degrees:0.###} degrees");
        }
    }
}

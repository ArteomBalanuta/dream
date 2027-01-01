using Dream.Rendering.SkillEffects;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Rendering.SkillEffects.Support;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

public class SkillFxAllocationTests
{
    [Fact]
    public void A_Crowd_Allocates_Nothing()
    {
        DirectorRig rig = new(new LookTable());
        rig.Stage.Keep = false;
        rig.Aim = Crowd.Aim;
        string[] keys = Enumerable.Range(0, 64).Select(i => Crowd.Keys[i % 8]).ToArray();
        float[][] marks = keys.Select(key => SkillTiming.Of(key).MarkSeconds.ToArray()).ToArray();
        Vector3[] struck = Enumerable.Range(0, 64).Select(i => Crowd.Place(i, 64) * 1.2f).ToArray();
        Func<int, string> key = i => keys[i];

        // Bodies are set once; the casts and strengthenings are listed anew for each run through their lives.
        Crowd.Fill(rig, 64, key, marks);

        void Life()
        {
            rig.Casts.Clear();
            rig.Director.Clear();
            for (int i = 0; i < 64; i++)
            {
                Vector3 place = rig.World.Bodies[i + 1] - new Vector3(0f, 0.5f, 0f);
                Vector3 outwards = place.Normalized();
                rig.Casts.Add(
                    keys[i], actor: i + 1, local: i == 0, origin: place, direction: outwards,
                    target: place + (outwards * 3f), marks: marks[i]);
            }

            Crowd.Strengthen(rig, 64);
            rig.Draw();
            for (int step = 0; step < 20; step++)
            {
                rig.Step(4f / 64f);
                for (int target = 0; target < struck.Length; target += 4)
                {
                    rig.Director.OnDamage(1000, struck[target]);
                }
            }
        }

        AllocationAssert.AtMost(0, Life, iterations: 2);
        Assert.True(rig.Stage.Calls > 0);
        Assert.Empty(rig.Faults);
    }
}

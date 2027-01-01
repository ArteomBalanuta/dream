using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using Dream.Tests.Rendering.SkillEffects.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

// The limits of the held quads with all looks together, and who gets the cheaper forms.
public class SkillFxBudgetTests
{
    private const string Star = "skill.falling-star";
    private const int Impact = 56;

    // The tick after which a skill strikes no more.
    private static readonly Dictionary<string, int> LastStrike = new()
    {
        ["skill.whirlwind"] = 30,
        ["skill.leap-slam"] = 50,
        ["skill.ground-slam"] = 44,
        ["skill.dash-strike"] = 21,
        ["skill.multishot"] = 40,
        [Star] = Impact,
        ["skill.frost-nova"] = 22,
        ["skill.war-cry"] = 14
    };

    private static (DirectorRig Rig, RoomRecorder Looks) Rig()
    {
        RoomRecorder looks = new();
        return (new DirectorRig(looks), looks);
    }

    private static void Within(DirectorRig rig)
    {
        Assert.InRange(rig.End, 0, 512);
        Assert.InRange(LookRules.Area(rig.Quads.Take(rig.End)), 0f, 700.01f);
    }

    [Theory]
    [InlineData(25)]
    [InlineData(64)]
    public void A_Crowd_Stays_Within_The_Limits(int casts)
    {
        (DirectorRig rig, RoomRecorder looks) = Rig();
        Crowd.Fill(rig, casts, i => Crowd.Keys[i % 8]);
        Crowd.Strengthen(rig, 25);
        rig.Aim = Crowd.Aim;

        for (int tick = 0; tick <= 72; tick++)
        {
            looks.Cores.Clear();
            if (tick == 0)
            {
                rig.Draw();
            }
            else
            {
                rig.Step();
            }

            Within(rig);
            bool strikerShort = false;
            bool struckDrawn = false;
            foreach ((int serial, RoomRecorder.Core core) in looks.Cores)
            {
                string key = Crowd.Keys[(serial - 1) % 8];
                string at = $"{key}, serial {serial}, tick {tick}: {core}";
                bool strikes = core.Age * 64f < LastStrike[key];

                // The own cast, and the mark of every Falling Star, are whole in any crowd.
                if (serial == 1)
                {
                    Assert.True(core.Complete && core.Room == LookRoom.Enough, at);
                }

                if (casts == 25 || (key == Star && strikes))
                {
                    Assert.True(core.Complete, at);
                }

                strikerShort |= serial != 1 && strikes && !core.Complete;
                struckDrawn |= serial != 1 && !strikes && core.Wanted > 0 && core.Complete;
            }

            // Those that can still strike come first.
            Assert.False(strikerShort && struckDrawn, $"tick {tick}: a struck cast before one that can still strike");
        }

        Assert.Empty(rig.Faults);
    }

    [Theory]
    [InlineData("skill.whirlwind", 20)]
    [InlineData("skill.leap-slam", 56)]
    [InlineData("skill.frost-nova", 20)]
    [InlineData(Star, 30)]
    public void The_Farthest_Get_Beads_First(string key, int tick)
    {
        (DirectorRig rig, RoomRecorder looks) = Rig();
        Crowd.Fill(rig, 25, _ => key);
        rig.Draw();
        for (int at = 1; at <= tick; at++)
        {
            looks.Cores.Clear();
            rig.Step();
            Within(rig);
        }

        // Serials rise with the distance. Among the casts of one level of detail the whole forms come first, then
        // cheaper and cheaper ones, and all show their edge.
        RoomRecorder.Core[] cores = looks.Cores.OrderBy(core => core.Key).Select(core => core.Value).ToArray();
        Assert.Equal(25, cores.Length);
        foreach (IGrouping<LookDetail, RoomRecorder.Core> level in cores.GroupBy(core => core.Detail))
        {
            LookRoom[] rooms = level.Select(core => core.Room).ToArray();
            Assert.Equal(rooms.Order(), rooms);
        }

        Assert.Equal(LookRoom.Enough, cores[1].Room);
        Assert.Contains(cores, core => core.Room == LookRoom.Least);
        Assert.All(cores, core => Assert.True(core.Complete && core.Written > 0, core.ToString()));
    }

    [Fact]
    public void Those_That_Can_Still_Strike_Come_First()
    {
        (DirectorRig rig, RoomRecorder looks) = Rig();

        // The nearer half has struck and shows its ring; the farther half still warns with its mark.
        for (int i = 0; i < 64; i++)
        {
            Vector3 place = Crowd.Place(i, 64);
            rig.World.Bodies[i + 1] = place + new Vector3(0f, 0.5f, 0f);
            rig.Casts.Add(
                Star, actor: i + 1, age: (i < 32 ? 60f : 30f) / 64f, origin: place, target: place * 1.25f);
        }

        rig.Draw();

        Within(rig);
        Assert.All(looks.Cores.Where(core => core.Key > 32), core => Assert.True(core.Value.Complete));
        Assert.Contains(looks.Cores, core => core.Key <= 32 && !core.Value.Complete);
    }

    [Fact]
    public void Where_Not_All_Marks_Fit_The_Farthest_Are_Left_Out()
    {
        (DirectorRig rig, RoomRecorder looks) = Rig();
        Crowd.Fill(rig, 64, _ => Star);
        rig.Draw();

        Within(rig);
        RoomRecorder.Core[] cores = looks.Cores.OrderBy(core => core.Key).Select(core => core.Value).ToArray();
        int whole = cores.TakeWhile(core => core.Complete).Count();
        Assert.InRange(whole, 34, 36);

        // After the first that is cut short nothing is whole again.
        Assert.All(cores[whole..], core => Assert.False(core.Complete));
        Assert.All(cores[1..], core => Assert.Equal(LookRoom.Least, core.Room));
    }

    [Fact]
    public void A_Form_Does_Not_Blink()
    {
        FlashingLooks looks = new();
        DirectorRig rig = new(looks);
        Crowd.Fill(rig, 64, _ => "skill.leap-slam");
        rig.Draw();

        Dictionary<int, LookRoom> last = [];
        Dictionary<int, int> changes = [];
        for (int step = 0; step < 12; step++)
        {
            looks.Flash = step % 2 == 0;
            rig.Step();
            foreach ((int serial, LookRoom room) in looks.Rooms)
            {
                if (last.TryGetValue(serial, out LookRoom before) && before != room)
                {
                    changes[serial] = changes.GetValueOrDefault(serial) + 1;
                }

                last[serial] = room;
            }
        }

        Assert.Contains(LookRoom.Enough, last.Values);
        Assert.Contains(LookRoom.Least, last.Values);
        Assert.All(changes, change => Assert.True(change.Value <= 1, $"cast {change.Key} changed {change.Value} times"));
    }

    // Standing casts of twelve quads, or two at the least room; the own cast flashes twenty quads more in every
    // other frame.
    private sealed class FlashingLooks : ILooks
    {
        public bool Flash { get; set; }
        public Dictionary<int, LookRoom> Rooms { get; } = [];

        public int MarksNeeded(SkillLook look) => 2;

        public int CueCount(SkillLook look) => 0;

        public float CueSeconds(SkillLook look, int cue, in LookFrame frame) => float.PositiveInfinity;

        public void Cue(SkillLook look, int cue, in LookFrame frame, ISkillFxStage stage)
        {
        }

        public void WriteCore(SkillLook look, in LookFrame frame, HeldQuads into)
        {
            Rooms[frame.Cast.Serial] = frame.Room;
            Add(into, frame.Room == LookRoom.Least ? 2 : 12);
        }

        public void WriteExtras(SkillLook look, in LookFrame frame, HeldQuads into)
        {
            if (Flash && frame.Cast.IsLocal)
            {
                Add(into, 20);
            }
        }

        public bool TryLight(SkillLook look, in LookFrame frame, out LookLight light)
        {
            light = default;
            return false;
        }

        private static void Add(HeldQuads into, int count)
        {
            for (int i = 0; i < count; i++)
            {
                into.TryAdd(new FxInstance { Position = Vector3.Zero, HalfSize = 0.1f, Color = 1u });
            }
        }
    }
}

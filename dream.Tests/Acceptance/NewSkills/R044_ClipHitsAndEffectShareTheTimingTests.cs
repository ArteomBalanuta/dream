using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Covered;
using Dream.Tests.Support;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// ChangedContent exchanges the content of the whole process, so this runs alone.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R044_ClipHitsAndEffectShareTheTimingTests
{
    private const string Id = "R044";
    private const string Nova = "skill.frost-nova";

    // How much later every mark of the changed content is. Far enough to tell the two apart in a picture.
    private const int Later = 24;

    private static readonly Vector3 From = new(44.5f, 1.5f, 40f);

    [NewSkillsAcceptanceFact(Id)]
    public void WithLaterMarksTheHitsAndTheWayOfLeapAndDashComeThatMuchLater()
    {
        Assert.True(Follows(10, 10 + Later) && !Follows(10, 10) && !Follows(null, 34),
            $"{Id}: the measure does not tell a moved tick from a fixed one");

        // War Cry hits nothing; its effect's timing is that of the next test.
        SkillDefinition[] eight = Eight.Skills(Id);
        SkillDefinition[] hitting = [.. eight.Where(skill => skill.Kind != SkillKind.Shout)];
        List<string> refused = [];
        Dictionary<string, Seen> shipped = CastEach(hitting, refused);
        Dictionary<string, Seen> moved = [];
        ChangedContent.Run(Id,
            rows =>
            {
                foreach (SkillDefinition skill in eight)
                {
                    Eight.Later(rows[skill.Key], Later);
                }
            },
            () => moved = CastEach(hitting, refused));
        Assert.True(refused.Count == 0, $"{Id}: the server refused: {string.Join("; ", refused.Distinct())}");

        List<string> wrong = [];
        foreach (SkillDefinition skill in hitting)
        {
            Seen a = shipped[skill.Key];
            Seen b = moved[skill.Key];
            if (!Follows(a.Hit, b.Hit))
            {
                wrong.Add($"{skill.Key} first hit at tick {a.Hit?.ToString() ?? "none"}, then {b.Hit?.ToString() ?? "none"}");
            }

            if (skill.Kind is SkillKind.LeapStrike or SkillKind.DashStrike && !Follows(a.Move, b.Move))
            {
                wrong.Add($"{skill.Key} body first moved at tick {a.Move?.ToString() ?? "none"}, then {b.Move?.ToString() ?? "none"}");
            }
        }

        Assert.True(wrong.Count == 0, $"{Id}: marks {Later} ticks later did not move by as much: {string.Join("; ", wrong)}");
    }

    [NewSkillsAcceptanceFact(Id)]
    public void WithLaterMarksTheEffectOfFrostNovaComesThatMuchLater()
    {
        SkillTiming timing = Eight.Row(Id, Nova).Timing;
        int first = timing.TickOf(SkillMarkKind.Strike) + Later;
        int last = timing.TickOf(SkillMarkKind.RingFull) + Later;
        Assert.True(Within(first, first, last) && !Within(first - Later, first, last),
            $"{Id}: the measure does not tell the moved burst from the shipped one");

        ChangedContent.Run(Id, rows => Eight.Later(rows[Nova], Later), () => Stage.Run(Id, stage =>
        {
            stage.Place(From);
            stage.Bind(3, Nova);
            stage.Step(20);

            List<(ulong Tick, int Instances, float Change)> frames = [];
            Shot before = stage.WorldPicture();
            ulong start = 0;
            stage.Sounds.Clear();
            List<(ulong Tick, int Count)> sounds = [];
            stage.Keys = TestKeyboard.Down(Keys.D4);
            for (int frame = 0; frame < 64 && (frame < 30 || start > 0); frame++)
            {
                stage.Step();
                if (frame == 1)
                {
                    stage.Keys = TestKeyboard.Down();
                }

                Thread.Sleep(1);
                if (start == 0 && !(bool)stage.Late.Call(stage.Seat.Cooldowns, "IsReady", Nova, stage.Arena.Tick)!)
                {
                    start = stage.Arena.Tick;
                }

                Shot now = stage.WorldPicture();
                frames.Add((stage.Arena.Tick, stage.Effects.Length, Difference(before, now)));
                before = now;
                sounds.Add((stage.Arena.Tick, stage.Sounds.Count));
            }

            Assert.True(start > 0, $"{Id}: the key of Frost Nova cast nothing on the server");

            // Where the effect bursts: the frame with the most new particles, the frame in which the picture changed
            // most, and every sound.
            int burst = 0;
            int rise = 0;
            int change = 0;
            float most = 0f;
            List<int> heard = [];
            for (int i = 1; i < frames.Count; i++)
            {
                int age = (int)((long)frames[i].Tick - (long)start);
                if (frames[i].Instances - frames[i - 1].Instances > rise)
                {
                    rise = frames[i].Instances - frames[i - 1].Instances;
                    burst = age;
                }

                if (frames[i].Change > most)
                {
                    most = frames[i].Change;
                    change = age;
                }

                if (sounds[i].Count > sounds[i - 1].Count)
                {
                    heard.Add(age);
                }
            }

            bool follows = (rise > 0 && Within(burst, first, last))
                || (most > 0f && Within(change, first, last))
                || heard.Any(age => Within(age, first, last));
            Assert.True(follows,
                $"{Id}: with the strike at tick {first} the effect of Frost Nova burst at tick {(rise > 0 ? burst.ToString() : "none")}, "
                    + $"the picture changed most at {change}, sounds at [{string.Join(", ", heard)}]");
        }, width: 480, height: 320));
    }

    // One tick of room: both runs count from the tick on which the cooldown began (own reading).
    private static bool Follows(int? shipped, int? moved) =>
        shipped is int a && moved is int b && Math.Abs(b - a - Later) <= 1;

    // Four ticks of room on both sides for the way of the message and the first particles (own reading).
    private static bool Within(int age, int first, int last) => age >= first - 4 && age <= last + 4;

    private static float Difference(Shot a, Shot b)
    {
        float sum = 0f;
        for (int y = 0; y < a.Height; y += 2)
        {
            for (int x = 0; x < a.Width; x += 2)
            {
                sum += MathF.Abs(Shot.Luma(a[x, y]) - Shot.Luma(b[x, y]));
            }
        }

        return sum;
    }

    // Casts each at an enemy in its reach, on one server.
    private static Dictionary<string, Seen> CastEach(SkillDefinition[] skills, List<string> refused)
    {
        Dictionary<string, Seen> seen = [];
        Arena.Run(Id, arena =>
        {
            Fighter caster = arena.Join("caster", From);
            EnemyActor enemy = arena.Enemy(new Vector3(44.5f, 1f, 47f));
            foreach (SkillDefinition skill in skills)
            {
                // Metres ahead of the caster at which the enemy stands, well inside the row's reach.
                float ahead = skill.Kind switch
                {
                    SkillKind.MeleeSpin => 1.5f,
                    SkillKind.RingBurst => 2f,
                    SkillKind.DashStrike => 2.5f,
                    SkillKind.GroundWave => 3f,
                    _ => 5f
                };
                caster.Refresh();
                arena.Hold(enemy, new Vector3(From.X, 1f, From.Z + ahead));
                caster.Place(From);

                SkillDefinition now = Eight.Row(Id, skill.Key);
                Vector3 from = caster.Position;
                int? moved = null;
                List<(ulong Tick, Vector3 At)> way = [];
                arena.BeforeTick = () => way.Add((arena.Tick, caster.Position));
                Answer answer = caster.Cast(skill.Key, Vector3.UnitZ, new Vector3(From.X, 1f, From.Z + 4.5f));
                if (!answer.Accepted)
                {
                    refused.Add($"{skill.Key}: {(answer.Raw == null ? "no answer" : answer.Reason)}");
                    arena.BeforeTick = null;
                    continue;
                }

                arena.Step(now.Timing.EndTick + 4);
                arena.BeforeTick = null;
                foreach ((ulong tick, Vector3 at) in way)
                {
                    if (tick >= answer.Start && new Vector2(at.X - from.X, at.Z - from.Z).Length > 0.2f)
                    {
                        moved = (int)(tick - answer.Start);
                        break;
                    }
                }

                Hit[] hits = [.. arena.HitsOn(enemy).Where(hit => hit.Tick >= answer.Start)];
                seen[skill.Key] = new Seen(hits.Length > 0 ? (int)(hits[0].Tick - answer.Start) : null, moved);
            }
        });
        return seen;
    }

    private readonly record struct Seen(int? Hit, int? Move);
}

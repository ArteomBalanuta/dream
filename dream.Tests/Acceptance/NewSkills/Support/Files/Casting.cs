using System.Reflection;
using Dream.Client.Audio;
using Dream.Client.Scenes;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Files;

// One sound the scene asked for, and the server's tick when it did.
internal readonly record struct Heard(SoundId Id, ulong Tick);

// What one cast by key brought: the tick its cooldown began (0: nothing was cast), the sounds from the key press on, the
// ticks on which the enemy was hit, and what the player was told when nothing was cast.
internal sealed record Cast(ulong Start, IReadOnlyList<Heard> Sounds, IReadOnlyList<ulong> Hits, string? Refusal)
{
    public string Nothing(SkillDefinition row) => $"pressing the key of {row.Key} cast nothing{(Refusal == null ? "" : $" (\"{Refusal}\")")}";
}

// Casts a skill on a stage the way a player does: the skill on a slot, the cursor on the ground, the slot's key.
internal static class Casting
{
    // The fourth slot (key 4) is empty on a new character.
    private const int Slot = 3;

    // Flat ground on all sides in the shipped map (plan, "The terrain").
    private static readonly Vector3 Home = new(44.5f, 1.5f, 44.5f);

    // Where a finished enemy and the bystander go.
    private static readonly Vector3 Away = new(50f, 1f, 50f);
    private static readonly Vector3 Bystander = new(10f, 1.5f, 10f);

    // How far ahead the cursor stands: in range of both skills that take a place.
    private const float AimMetres = 5f;

    // Ticks after the last mark in which late sounds and hits are still taken (own reading).
    private const int TailTicks = 14;

    private const int StartFrames = 90;

    // Steps, a slot of its own and the sounds that no skill makes: walking, wolves, the player's pain and the interface.
    public static bool OfASkill(SoundId id) =>
        id is not (SoundId.Footstep or SoundId.PlayerHurt) && !id.ToString().StartsWith("Wolf", StringComparison.Ordinal)
        && SoundIds.BusOf(id) != AudioBus.Ui;

    // An enemy needs a player beside whom it is spawned.
    public static void AddBystander(Stage stage) => stage.Arena.Join("files-bystander", Bystander);

    // enemyAt: how many metres ahead an enemy stands while the skill is cast; null for none.
    public static Cast ByKey(Stage stage, SkillDefinition row, float? enemyAt = null)
    {
        stage.Refresh();
        stage.Place(Home);
        stage.Bind(Slot, row.Key);

        // Away from the corner where the arena keeps the other enemies.
        Vector3 ahead = -Vector3.UnitX;
        Vector3 ground = Home - new Vector3(0f, 0.5f, 0f);
        EnemyActor? enemy = enemyAt is float metres ? stage.Arena.Enemy(ground + (ahead * metres)) : null;
        Vector2 cursor = stage.ToPixel(ground + (ahead * AimMetres));
        stage.Point(cursor.X, cursor.Y);
        stage.Step(5);

        int heard = stage.Sounds.Count;
        List<Heard> sounds = [];
        ulong start = 0;
        ulong end = 0;
        Func<string?> refusal = Refusals(stage.Scene);
        string? refused = null;
        int last = row.Timing.Marks.Span.ToArray().Select(mark => mark.Tick).DefaultIfEmpty(0).Max();

        // A tap: the key is down for one frame, which casts the aimed skills at the cursor, too.
        stage.Keys = TestKeyboard.Down(Keys.D4);
        for (int frame = 0; start == 0 ? refused == null && frame < StartFrames : stage.Arena.Tick < end; frame++)
        {
            stage.Seat.ProtectedThroughTick = ulong.MaxValue;
            stage.Step();
            stage.Keys = TestKeyboard.Down();
            Thread.Sleep(1); // loopback delivers in its own time

            for (; heard < stage.Sounds.Count; heard++)
            {
                sounds.Add(new Heard(stage.Sounds[heard].Id, stage.Arena.Tick));
            }

            if (start == 0 && !(bool)stage.Late.Call(stage.Seat.Cooldowns, "IsReady", row.Key, stage.Arena.Tick)!)
            {
                start = stage.Arena.Tick;
                end = start + (ulong)(last + TailTicks);
            }

            refused = start == 0 ? refusal() : null;
        }

        List<ulong> hits = [];
        if (enemy != null)
        {
            hits.AddRange(stage.Arena.HitsOn(enemy).Select(hit => hit.Tick));
            stage.Arena.Hold(enemy, Away);
        }

        return new Cast(start, sounds, hits, refused);
    }

    // Reads the refusal text the scene holds, after clearing the one of an earlier press. It only saves waiting for a
    // cast that the server refused: where the scene keeps no such text, the wait runs its full length.
    private static Func<string?> Refusals(PlayScene scene)
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        object? feedback = typeof(PlayScene).GetField("_actionFeedback", Any)?.GetValue(scene);
        PropertyInfo? text = feedback?.GetType().GetProperty("CurrentRejectionMessage", Any);
        if (text?.SetMethod == null)
        {
            return () => null;
        }

        text.SetValue(feedback, null);
        return () => text.GetValue(feedback) as string;
    }

    // The tick of the first thing the skill does: its strike, release or departure.
    public static ulong FirstMark(string id, SkillDefinition row, Cast cast)
    {
        SkillMark[] marks = row.Timing.Marks.Span.ToArray();
        Assert.True(marks.Length > 0, $"{id}: {row.Key} has no marks in the content");
        return cast.Start + (ulong)marks[0].Tick;
    }
}

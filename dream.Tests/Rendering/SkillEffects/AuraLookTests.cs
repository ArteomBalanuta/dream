using Dream.Rendering.Effects;
using Dream.Rendering.SkillContracts;
using Dream.Rendering.SkillEffects;
using Dream.Tests.Rendering.SkillEffects.Support;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

// The aura of a strengthening: a ring of radius 0.45 at the feet and three embers, for every listed actor.
public class AuraLookTests
{
    private const float RingHalf = 0.45f / (21f / 32f);
    private const byte Full = 65;                    // red of the ring at rest: 0.325 x 0.78

    // The strengthenings as a test sets them.
    private sealed class Held : IRunningCasts
    {
        private readonly Strengthening[] _held = new Strengthening[RunningCast.MaxCasts];
        private readonly RunningCast[] _none = [];

        public int Count => 0;
        public ref readonly RunningCast this[int index] => ref _none[index];
        public int StrengtheningCount { get; private set; }
        public ref readonly Strengthening StrengtheningAt(int index) => ref _held[index];

        public bool TryGetNewest(int casterActorId, out RunningCast cast)
        {
            cast = default;
            return false;
        }

        public bool TryGetStrengthening(int actorId, out Strengthening strengthening)
        {
            strengthening = default;
            return false;
        }

        public void Set(int actor, float age, float remaining, float total = 10f, float endedFor = 0f, bool local = false)
        {
            int at = 0;
            while (at < StrengtheningCount && _held[at].ActorId != actor)
            {
                at++;
            }

            _held[at] = new Strengthening
            {
                ActorId = actor,
                IsLocal = local,
                AgeSeconds = age,
                RemainingSeconds = remaining,
                TotalSeconds = total,
                EndedForSeconds = endedFor
            };
            StrengtheningCount = Math.Max(StrengtheningCount, at + 1);
        }

        public void Forget() => StrengtheningCount = 0;
    }

    private sealed class Rig
    {
        public readonly DirectorRig Inner = new();
        public readonly Held Casts = new();
        private readonly FxInstance[] _quads = new FxInstance[SkillFxDirector.HeldBudget];
        private int _end;

        public bool Still { get; set; } = true;
        public double Clock { get; set; }
        public float Night { get; set; }
        public float Flashes { get; set; } = 1f;

        public FxInstance[] Quads => _quads[.._end];
        public FxInstance[] Rings => Quads.Where(quad => quad.Frame == (float)FxFrame.Ring).ToArray();

        public Rig(params int[] actors)
        {
            foreach (int actor in actors)
            {
                Inner.World.Bodies[actor] = new Vector3(actor, 0.9f, 0f);
            }
        }

        public void Draw(float seconds = 0f)
        {
            Inner.Stage.Lights.Clear();
            SkillFxFrame frame = new(seconds, Vector3.Zero, DirectorRig.Basis, Night, Flashes, Still, Clock);
            Inner.Director.Advance(Casts, in frame);
            _end = Inner.Director.WriteHeld(_quads, 0, AimPreview.None);
        }

        public byte Red() => Rings.Length == 0 ? (byte)0 : DirectorRig.Red(Assert.Single(Rings));
    }

    [Fact]
    public void The_Aura_Follows_The_Strengthening()
    {
        // From the shout it fades in during 0.2 s.
        Rig rig = new(1);
        rig.Casts.Set(1, 0f, 10f);
        rig.Draw();
        Assert.Empty(rig.Quads);
        rig.Casts.Set(1, 0.1f, 9.9f);
        rig.Draw(0.1f);
        Assert.InRange(rig.Red(), Full / 2 - 2, Full / 2 + 2);
        rig.Casts.Set(1, 0.2f, 9.8f);
        rig.Draw(0.1f);
        Assert.InRange(rig.Red(), Full - 1, Full + 1);

        // It fades during its last second, and is gone with its place in the list.
        rig.Casts.Set(1, 9.5f, 0.5f);
        rig.Draw(0.2f);
        Assert.InRange(rig.Red(), Full / 2 - 2, Full / 2 + 2);
        rig.Casts.Forget();
        rig.Draw(0.1f);
        Assert.Empty(rig.Quads);

        // First seen in the middle it is there at once, for another's and for one's own.
        foreach (bool local in new[] { false, true })
        {
            rig = new(1);
            rig.Casts.Set(1, 5f, 5f, local: local);
            rig.Draw();
            Assert.InRange(rig.Red(), Full - 1, Full + 1);

            FxInstance ring = Assert.Single(rig.Rings);
            Assert.InRange((ring.Position - new Vector3(1f, 0.44f, 0f)).Length, 0f, 0.001f);
            Assert.Equal(RingHalf, ring.HalfSize, 3);
            Assert.True(ring.Stretch < 0f);
            Assert.InRange((ring.Color >> 24) / 255f, 0.19f, 0.21f);

            FxInstance[] embers = rig.Quads.Where(quad => quad.Stretch >= 0f).ToArray();
            Assert.Equal(3, embers.Length);
            Assert.All(embers, ember =>
            {
                Assert.InRange(ember.Frame, (float)FxFrame.Ember0, (float)FxFrame.Ember0 + 3f);
                Assert.InRange(ember.HalfSize, 0.04f, 0.071f);
                Assert.InRange(ember.Position.Y, 0.5f, 1.56f);
                Assert.InRange(new Vector2(ember.Position.X - 1f, ember.Position.Z).Length, 0.29f, 0.37f);
            });

            (Vector3 place, float radius, Vector3 colour) = Assert.Single(rig.Inner.Stage.Lights);
            Assert.Equal(3.2f, radius);
            Assert.Equal(0.78f * 0.35f, colour.X, 3);
            Assert.Equal(1f, place.X);
        }

        // The light is no flash; at night the ring only adds light.
        rig.Flashes = 0f;
        rig.Night = 1f;
        rig.Draw();
        Assert.Single(rig.Inner.Stage.Lights);
        Assert.Equal(0u, Assert.Single(rig.Rings).Color >> 24);

        // Without a body, or with a value that is not finite, there is none.
        foreach ((float age, float remaining) in new[] { (float.NaN, 5f), (5f, float.NaN) })
        {
            rig = new(1);
            rig.Casts.Set(1, age, remaining);
            rig.Casts.Set(2, 5f, 5f);
            rig.Draw(0.1f);
            Assert.Empty(rig.Quads);
            Assert.Empty(rig.Inner.Stage.Lights);
        }
    }

    [Fact]
    public void It_Does_Not_Breathe_When_Still()
    {
        Rig rig = new(1);
        rig.Casts.Set(1, 5f, 5f);
        FxInstance[] At(double clock)
        {
            rig.Clock = clock;
            rig.Draw();
            return rig.Quads;
        }

        FxInstance[] still = At(0.3125);
        Assert.Equal(4, still.Length);
        Assert.Equal(still, At(0.9375));
        Assert.Equal(still, At(100.5));

        // Breathing at 0.8 Hz between 0.27 and 0.38, and the embers circle.
        rig.Still = false;
        FxInstance[] high = At(0.3125), low = At(0.9375);
        Assert.InRange(DirectorRig.Red(high[0]), 75, 77);
        Assert.InRange(DirectorRig.Red(low[0]), 53, 55);
        Assert.NotEqual(high[1].Position, low[1].Position);
    }

    [Fact]
    public void Death_Fades_It_And_A_Renewal_Keeps_It()
    {
        Rig rig = new(1);
        rig.Casts.Set(1, 3f, 7f);
        rig.Draw();

        // On a death the server ends it at once: the total shrinks to the age.
        rig.Casts.Set(1, 3.05f, 0f, total: 3f, endedFor: 0.05f);
        rig.Draw(0.05f);
        Assert.InRange(rig.Red(), Full * 3 / 4 - 2, Full * 3 / 4 + 2);
        rig.Casts.Set(1, 3.1f, 0f, total: 3f, endedFor: 0.1f);
        rig.Draw(0.05f);
        Assert.InRange(rig.Red(), Full / 2 - 2, Full / 2 + 2);
        rig.Casts.Set(1, 3.2f, 0f, total: 3f, endedFor: 0.2f);
        rig.Draw(0.1f);
        Assert.Empty(rig.Quads);

        // A join forgets what was shown: the same actor is then seen for the first time.
        rig.Casts.Set(1, 5f, 5f);
        rig.Draw();
        Assert.Empty(rig.Quads);
        rig.Inner.Director.Clear();
        rig.Draw();
        Assert.InRange(rig.Red(), Full - 1, Full + 1);

        // Renewed, its age runs past the total.
        rig = new(1);
        rig.Casts.Set(1, 9f, 1f);
        rig.Draw();
        rig.Casts.Set(1, 12f, 8f);
        rig.Draw(0.1f);
        Assert.InRange(rig.Red(), Full - 1, Full + 1);
    }

    [Fact]
    public void Only_The_Nearest_Are_Shown()
    {
        Rig rig = new(Enumerable.Range(1, 64).ToArray());

        // Actor n stands n metres away; the farthest are listed first, and the own one is the farthest in reach.
        for (int actor = 64; actor >= 1; actor--)
        {
            rig.Casts.Set(actor, 5f, 5f, local: actor == 29);
        }

        rig.Draw();

        int[] shown = rig.Rings.Select(ring => (int)MathF.Round(ring.Position.X)).ToArray();
        Assert.Equal(25, shown.Length);
        Assert.Equal(Enumerable.Range(1, 24).Append(29), shown.Order());
        Assert.Equal(100, rig.Quads.Length);
        Assert.Equal(4, rig.Inner.Stage.Lights.Count);
        Assert.Equal(29f, rig.Inner.Stage.Lights[0].Place.X);

        // 31 m is out of reach.
        rig = new(31);
        rig.Casts.Set(31, 5f, 5f);
        rig.Draw();
        Assert.Empty(rig.Quads);
        Assert.Empty(rig.Inner.Stage.Lights);

        rig = new(Enumerable.Range(1, 64).ToArray());
        for (int actor = 1; actor <= 64; actor++)
        {
            rig.Casts.Set(actor, 5f, 5f);
        }

        rig.Inner.Stage.Keep = false;
        rig.Draw();
        AllocationAssert.AtMost(0, () =>
        {
            SkillFxFrame frame = new(0.01f, Vector3.Zero, DirectorRig.Basis, 0f, 1f, false, 1d);
            rig.Inner.Director.Advance(rig.Casts, in frame);
        });
    }
}

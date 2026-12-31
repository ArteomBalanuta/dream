using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.WorldLook.Ambient;

// Made-up days, to show what the measures accept and what they refuse.
internal static class MadeDay
{
    // count: how many of a kind a frame holds at a place and hour. speed: how fast they move, in m/s; null for each
    // kind's own.
    public static List<Moment> Of(Func<Place, int, Sort, int> count, float? speed = null)
    {
        List<Moment> day = [];
        foreach (Place place in Enum.GetValues<Place>())
        {
            for (int hour = 0; hour < 24; hour++)
            {
                Frame[] frames = new Frame[3];
                for (int frame = 0; frame < frames.Length; frame++)
                {
                    List<Speck> specks = [];
                    foreach (Sort sort in Drift.Kinds)
                    {
                        Speck one = One(sort);
                        float step = (speed ?? 0.3f) * Drift.FrameSeconds * frame;
                        for (int i = 0; i < count(place, hour, sort); i++)
                        {
                            specks.Add(one with { Position = new Vector3((i % 50) + step, (int)sort * 2f, i / 50) });
                        }
                    }

                    // A fire well away from all of them.
                    frames[frame] = new Frame([.. specks], [new Vector3(-20f, 0f, -20f)]);
                }

                day.Add(new Moment(place, hour, frames));
            }
        }

        return day;
    }

    // Leaves among trees, embers most by the fire and at night, dust on bare ground, mist at night: one way of many.
    public static int Fitting(Place place, int hour, Sort sort)
    {
        bool night = hour is < 6 or >= 20;
        return sort switch
        {
            Sort.Ember => place == Place.Brazier ? 12 : night ? 4 : 2,
            Sort.Leaf => place == Place.Woods ? 14 : 2,
            Sort.Dust => place == Place.BareGround ? 60 : 24,
            Sort.Puff => night ? 8 : 2,
            _ => 0
        };
    }

    public static Speck One(Sort sort) => sort switch
    {
        Sort.Ember => new Speck(Vector3.Zero, 0.04f, new Vector4(0.9f, 0.4f, 0.1f, 0f), 4),
        Sort.Leaf => new Speck(Vector3.Zero, 0.08f, new Vector4(0.35f, 0.25f, 0.05f, 0.8f), 32),
        Sort.Dust => new Speck(Vector3.Zero, 0.04f, new Vector4(0.14f, 0.15f, 0.16f, 0f), 8),
        Sort.Puff => new Speck(Vector3.Zero, 0.8f, new Vector4(0.08f, 0.085f, 0.09f, 0.15f), 40),
        _ => default
    };
}

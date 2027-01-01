using System.Numerics;

namespace Dream.Tests.Acceptance.WorldLook.Models;

// A small house built in the test, to try the measures on: a 2 m wide, 1.8 m tall wall whose front is the plane z = 0.
internal static class MadeHouse
{
    // The front wall with a door and a window in it, each set back by the given depth (negative: standing proud).
    public static ModelSoup WithOpenings(float doorBack, float windowBack)
    {
        var house = new ModelSoup($"door {doorBack:0.###} m back, window {windowBack:0.###} m back");

        Back(house);

        // The wall around the openings: door x -0.6..-0.2, y 0..1.3; window x 0.3..0.7, y 0.8..1.2.
        Panel(house, -1f, -0.6f, 0f, 1.8f, 0f);
        Panel(house, -0.6f, -0.2f, 1.3f, 1.8f, 0f);
        Panel(house, -0.2f, 0.3f, 0f, 1.8f, 0f);
        Panel(house, 0.3f, 0.7f, 0f, 0.8f, 0f);
        Panel(house, 0.3f, 0.7f, 1.2f, 1.8f, 0f);
        Panel(house, 0.7f, 1f, 0f, 1.8f, 0f);
        Panel(house, -0.6f, -0.2f, 0f, 1.3f, -doorBack);
        Panel(house, 0.3f, 0.7f, 0.8f, 1.2f, -windowBack);
        return house;
    }

    // A plain wall with two posts and a rail that stand the given depth before it.
    public static ModelSoup WithBeams(float proud)
    {
        var house = new ModelSoup($"beams {proud:0.###} m proud");
        Back(house);
        Panel(house, -1f, 1f, 0f, 1.8f, 0f);
        Panel(house, -0.9f, -0.8f, 0.1f, 1.7f, proud);
        Panel(house, 0.8f, 0.9f, 0.1f, 1.7f, proud);
        Panel(house, -0.7f, 0.7f, 1.45f, 1.55f, proud);
        return house;
    }

    // A plain box of a house under a gable roof whose two slopes end the given distance beyond the front and back walls.
    public static ModelSoup WithEaves(float overhang)
    {
        var house = new ModelSoup($"eaves {overhang:0.###} m out").Box(new(-1f, 0f, -0.8f), new(1f, 1.6f, 0.8f));
        float edge = 0.8f + overhang;
        ModelSurface surface = ModelSurface.Flat();
        house.Side(new(-1f, 1.6f, edge), new(2f, 0f, 0f), new(0f, edge, -edge), surface);
        house.Side(new(1f, 1.6f, -edge), new(-2f, 0f, 0f), new(0f, edge, edge), surface);
        return house;
    }

    // The back wall, so that no front panel is also seen from behind.
    private static void Back(ModelSoup house) =>
        house.Side(new(1f, 0f, -0.6f), new(-2f, 0f, 0f), new(0f, 1.8f, 0f), ModelSurface.Flat());

    private static void Panel(ModelSoup house, float x0, float x1, float y0, float y1, float z) =>
        house.Side(new(x0, y0, z), new(x1 - x0, 0f, 0f), new(0f, y1 - y0, 0f), ModelSurface.Flat());
}

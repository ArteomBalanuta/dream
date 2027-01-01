using Dream.Rendering.Props;
using Dream.Simulation.World.Geometry;

namespace Dream.Tests.Acceptance.WorldLook.Places;

// The ground of the shipped map as a plain grid: per column the top of the highest solid cell and its material.
internal sealed class Map
{
    private readonly StaticGround.Column?[,] _columns;

    public Map(StaticGround.Column?[,] columns) => _columns = columns;

    public int Width => _columns.GetLength(0);

    public int Depth => _columns.GetLength(1);

    public static Map Read(Late late, StaticGround ground)
    {
        int width = ground.MaxX + 1;
        int depth = ground.MaxZ + 1;
        StaticGround.Column?[,] columns = new StaticGround.Column?[width, depth];
        for (int x = 0; x < width; x++)
        {
            for (int z = 0; z < depth; z++)
            {
                if ((bool)late.Call(ground, "TryGet", x, z)!)
                {
                    columns[x, z] = (StaticGround.Column)late.LastArguments[2]!;
                }
            }
        }

        return new Map(columns);
    }

    public StaticGround.Column? At(int x, int z) => x >= 0 && z >= 0 && x < Width && z < Depth ? _columns[x, z] : null;

    public IEnumerable<(int X, int Z)> Cells(int margin)
    {
        for (int x = margin; x < Width - margin; x++)
        {
            for (int z = margin; z < Depth - margin; z++)
            {
                yield return (x, z);
            }
        }
    }

    // Every column within radius is free, level with the middle one and of this material.
    public bool IsOpen(int x, int z, int radius, GeometryMaterialId material)
    {
        if (At(x, z) is not { } middle)
        {
            return false;
        }

        for (int dx = -radius; dx <= radius; dx++)
        {
            for (int dz = -radius; dz <= radius; dz++)
            {
                if (At(x + dx, z + dz) is not { Blocked: false } c || c.TopY != middle.TopY || c.Material != material)
                {
                    return false;
                }
            }
        }

        return true;
    }

    // A wall rises on the low side of the cell (towards -x, or -z), and the three cells out from it are level, free,
    // of one material and seen from the default camera, which looks from +x +z.
    public bool IsWallFoot(int x, int z, bool alongX)
    {
        if (At(x, z) is not { Blocked: false } here)
        {
            return false;
        }

        (int dx, int dz) = alongX ? (1, 0) : (0, 1);
        if (At(x - dx, z - dz) is not { } wall || wall.TopY <= here.TopY)
        {
            return false;
        }

        for (int step = 0; step <= 2; step++)
        {
            (int cx, int cz) = (x + (dx * step), z + (dz * step));
            if (At(cx, cz) is not { Blocked: false } c || c.TopY != here.TopY || c.Material != here.Material)
            {
                return false;
            }
        }

        return At(x + 1, z + 1) is { } near && near.TopY <= here.TopY && At(x + dz, z + dx) is { } side && side.TopY <= here.TopY;
    }
}

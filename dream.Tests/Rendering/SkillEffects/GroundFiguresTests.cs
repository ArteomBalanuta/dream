using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using Dream.Tests.Rendering.SkillEffects.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

public class GroundFiguresTests
{
    private const float Lift = 0.04f;
    private static readonly Vector3 Centre = new(3f, 1f, -2f);

    // The world place of a point of a flat quad, given in halves along its local axes (fxVertex.glsl).
    private static Vector3 Flat(in FxInstance quad, float x, float y)
    {
        (float sin, float cos) = MathF.SinCos(quad.Rotation);
        float localX = x * quad.HalfSize, localY = y * quad.HalfSize;
        return quad.Position + new Vector3((localX * cos) - (localY * sin), 0f, (localX * sin) + (localY * cos));
    }

    private static float Across(Vector3 point) => new Vector2(point.X - Centre.X, point.Z - Centre.Z).Length;

    [Theory]
    [InlineData(12, 1.06f)]
    [InlineData(8, 0.92f)]
    [InlineData(8, 0.96f)]
    [InlineData(6, 0.80f)]
    public void The_Bright_Line_Lies_On_The_Radius(int count, float fill)
    {
        FxInstance[] quads = new FxInstance[12];
        foreach (float radius in new[] { 0.7f, 2.5f, 3f, 5f })
        {
            Assert.Equal(count, GroundFigures.CutRing(Centre, radius, count, 0.3f, fill, quads));
            for (int i = 0; i < count; i++)
            {
                FxInstance quad = quads[i];
                Assert.Equal((FxInstance.GroundAligned, 29f, 0u), (quad.Stretch, quad.Frame, quad.Color));
                Assert.Equal(Centre.Y + Lift, quad.Position.Y, 4);

                // Tips and middle of the bow as the cell is painted, and the bow outwards.
                foreach (Vector3 point in new[]
                {
                    Flat(in quad, -0.75f, -0.5f / 32f), Flat(in quad, 0f, -3.5f / 32f), Flat(in quad, 0.75f, -0.5f / 32f)
                })
                {
                    Assert.InRange(Across(point), radius * 0.94f, radius * 1.06f);
                }

                Assert.True(Across(Flat(in quad, 0f, -3.5f / 32f)) > Across(quad.Position));

                float angle = 0.3f + (i * MathF.Tau / count);
                Assert.Equal(
                    Centre.X + (MathF.Cos(angle) * Across(quad.Position)), quad.Position.X, 3);
                Assert.Equal(
                    Centre.Z + (MathF.Sin(angle) * Across(quad.Position)), quad.Position.Z, 3);
            }
        }

        // In the colour of a ring each cut keeps 62 to 100 percent of it, and adds light only.
        HeldQuads held = new();
        FxInstance[] written = new FxInstance[12];
        held.Begin(written, 0);
        GroundFigures.AddCutRing(held, Centre, 3f, count, 0.3f, fill, new Vector3(1f, 0.5f, 0f));
        Assert.Equal(count, held.Count);
        for (int i = 0; i < count; i++)
        {
            float shade = GroundFigures.Shade(i);
            Assert.InRange(shade, 0.62f, 1f);
            Assert.Equal(FxInstance.PackColor(shade, shade * 0.5f, 0f, 0f), written[i].Color);
        }

        Assert.NotEqual(GroundFigures.Shade(0), GroundFigures.Shade(1));
    }

    [Fact]
    public void Nonsense_Writes_Nothing()
    {
        FxInstance[] quads = new FxInstance[12];
        Assert.Equal(12, GroundFigures.CutRing(Centre, 3f, 12, 0f, 1.06f, quads));
        Array.Clear(quads);

        Assert.Equal(0, GroundFigures.CutRing(Centre, 3f, 12, 0f, 1.06f, quads.AsSpan(0, 11)));
        foreach (float radius in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, 1e30f })
        {
            Assert.Equal(0, GroundFigures.CutRing(Centre, radius, 12, 0f, 1.06f, quads));
        }

        Assert.Equal(0, GroundFigures.CutRing(new Vector3(float.NaN, 0f, 0f), 3f, 12, 0f, 1.06f, quads));
        Assert.Equal(0, GroundFigures.CutRing(new Vector3(0f, 1e30f, 0f), 3f, 12, 0f, 1.06f, quads));
        Assert.Equal(0, GroundFigures.CutRing(Centre, 3f, 12, float.NaN, 1.06f, quads));
        Assert.Equal(0, GroundFigures.CutRing(Centre, 3f, 12, 0f, float.PositiveInfinity, quads));
        Assert.Equal(0, GroundFigures.CutRing(Centre, 3f, 0, 0f, 1.06f, quads));
        Assert.All(quads, quad => Assert.Equal(default, quad));

        HeldQuads held = new();
        held.Begin(quads, 0);
        Vector3 broken = new(float.NaN, 0f, 0f);
        GroundFigures.AddCutRing(held, Centre, float.NaN, 12, 0f, 1.06f, Vector3.One);
        GroundFigures.AddRing(held, broken, 2f, Vector3.One, 0f);
        GroundFigures.AddRing(held, Centre, 0f, Vector3.One, 0f);
        GroundFigures.AddBeads(held, Centre, float.NaN, 8, 0f, Vector3.One);
        GroundFigures.AddCut(held, broken, Centre, false, Vector3.One);
        GroundFigures.AddCut(held, Centre, Centre, false, Vector3.One);
        GroundFigures.AddLine(held, broken, Centre, 0.1f, 31f, Vector3.One, in DirectorRig.Basis);
        GroundFigures.AddLine(held, Centre, Centre + (Vector3.UnitX * 1e30f), 0.1f, 31f, Vector3.One, in DirectorRig.Basis);
        GroundFigures.AddLine(held, Centre, Centre + Vector3.UnitX, 0f, 31f, Vector3.One, in DirectorRig.Basis);
        Assert.Equal(0, held.Count);
    }

    [Fact]
    public void Rings_Beads_And_Cuts_Lie_Where_They_Are_Put()
    {
        HeldQuads held = new();
        FxInstance[] quads = new FxInstance[16];
        held.Begin(quads, 0);

        GroundFigures.AddRing(held, Centre, 2.1f, new Vector3(1f, 0f, 0f), 0.24f);
        Assert.Equal((1, 26f, FxInstance.GroundAligned), (held.Count, quads[0].Frame, quads[0].Stretch));
        Assert.Equal(3.2f, quads[0].HalfSize, 3);
        Assert.Equal(FxInstance.PackColor(1f, 0f, 0f, 0.24f), quads[0].Color);

        GroundFigures.AddBeads(held, Centre, 3f, 8, 0.5f, Vector3.One);
        Assert.Equal(9, held.Count);
        Assert.All(quads[1..9], bead =>
        {
            Assert.Equal((17f, 0.25f, FxInstance.GroundAligned), (bead.Frame, bead.HalfSize, bead.Stretch));
            Assert.Equal(3f, Across(bead.Position), 3);
        });

        Vector3 from = Centre + new Vector3(-1f, 0f, 0f), to = Centre + new Vector3(2f, 0f, 0f);
        GroundFigures.AddCut(held, from, to, false, Vector3.One);
        GroundFigures.AddCut(held, from, to, true, Vector3.One);
        Assert.Equal((2f, 29f, 0f), (quads[9].HalfSize, quads[9].Frame, quads[9].Rotation));
        Assert.Equal(Centre.X + 0.5f, quads[9].Position.X, 4);
        Assert.Equal(MathF.PI, quads[10].Rotation, 4);
    }

    [Fact]
    public void A_Long_Line_Is_Cut_Into_Pieces()
    {
        // Along the screen, up the screen, into the screen.
        foreach (Vector3 direction in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
        {
            HeldQuads held = new();
            FxInstance[] quads = new FxInstance[8];
            held.Begin(quads, 0);
            GroundFigures.AddLine(held, Centre, Centre + (direction * 12f), 0.1f, 31f, Vector3.One, in DirectorRig.Basis);

            Assert.Equal(3, held.Count);
            for (int i = 0; i < 3; i++)
            {
                // Joined pieces of 4 m each, laid along the line as the camera sees it.
                FxInstance quad = quads[i];
                Assert.Equal((31f, 0.1f), (quad.Frame, quad.HalfSize));
                Assert.Equal(Centre + (direction * (2f + (4f * i))), quad.Position);
                Assert.True(quad.Stretch >= 1f);
                Assert.True(quad.DepthBias > 0f);
                if (direction != Vector3.UnitZ)
                {
                    // The plateau of the trail cell, 0.625 of the quad, spans the piece and overlaps the next.
                    Assert.InRange(quad.Stretch * quad.HalfSize * 2f * 0.625f, 4f, 4f * 1.5f);
                    Assert.Equal(direction == Vector3.UnitY ? MathF.PI / 2f : 0f, quad.Rotation, 4);
                }
            }
        }

        HeldQuads one = new();
        one.Begin(new FxInstance[8], 0);
        GroundFigures.AddLine(one, Centre, Centre + (Vector3.UnitX * 4.6f), 0.1f, 31f, Vector3.One, in DirectorRig.Basis);
        Assert.Equal(1, one.Count);
    }

    [Fact]
    public void Particles_Are_What_The_Design_Throws()
    {
        FxParticle crack = GroundFigures.Crack(Centre, MathF.PI / 2f, 1f, 6f, 1, 0f);
        Assert.Equal((FxParticleKind.Ring, 6f, 0.62f, 0.62f), (crack.Kind, crack.Life, crack.StartHalfSize, crack.EndHalfSize));
        Assert.Equal(0.6f, crack.Age, 4);
        Assert.Equal(Centre.Z + 0.62f, crack.Position.Z, 4);
        Assert.Equal(Centre.Y + Lift, crack.Position.Y, 4);
        Assert.Equal(MathF.PI / 2f, crack.Rotation, 4);
        Assert.Equal(0.6f - 0.7f, crack.Color.W, 4);
        Assert.Equal(new Vector3(0.25f, 0.22f, 0.20f), crack.Color.Xyz);

        FxParticle puff = GroundFigures.Puff(Centre, Vector3.UnitX, 0.3f, 0.6f, 0f, 2);
        Assert.Equal((FxParticleKind.Ash, 0.3f, 0.6f, Vector3.UnitX), (puff.Kind, puff.StartHalfSize, puff.Life, puff.Velocity));
        Assert.InRange(puff.EndHalfSize, 0.3f, 0.345f);
        Assert.Equal(0.55f, puff.Color.W, 4);
        Assert.InRange(puff.Frame, 12f, 15f);

        FxParticle clod = GroundFigures.Clod(Centre, Vector3.UnitY, 0.1f, 0.5f, 1f, 1);
        Assert.Equal(FxParticleKind.Ash, clod.Kind);
        Assert.True(clod.Gravity < -1f);
        Assert.Equal(0.95f, clod.Color.W, 4);
        Assert.Equal(0.9f * 0.56f, clod.Color.X, 4);

        FxParticle spark = GroundFigures.Spark(Centre, Vector3.UnitY, 0.08f, 0.3f, SkillColours.Dawn);
        Assert.Equal((FxParticleKind.Spark, true, SkillColours.Dawn, 0f), (spark.Kind, spark.Plain, spark.Color.Xyz, spark.Color.W));

        FxParticle ember = GroundFigures.Ember(Centre, Vector3.UnitY, 0.05f, 0.8f, SkillColours.Star, 2f);
        Assert.Equal((FxParticleKind.Ember, true, 2f, SkillColours.Star), (ember.Kind, ember.Plain, ember.Phase, ember.Color.Xyz));
    }

    [Fact]
    public void The_Cells_Of_The_Five_Families_Are_Those_Of_Today()
    {
        for (int variant = -1; variant < 6; variant++)
        {
            Assert.InRange(SkillCells.Puff(variant, 0f).Frame, 12f, 15f);
            Assert.InRange(SkillCells.Crack(variant, 0f).Frame, 12f, 15f);
            Assert.InRange(SkillCells.Clod(variant, 0f).Frame, 12f, 15f);
            Assert.InRange(SkillCells.Shard(variant, 0f).Frame, 24f, 25f);
        }

        Assert.Equal((SkillColours.EarthByNight, 0.34f), (SkillCells.Puff(0, 1f).Colour, MathF.Round(SkillCells.Puff(0, 1f).Cover, 4)));
        SkillCell shard = SkillCells.Shard(0, 1f);
        Assert.Equal((MathF.PI / 2f, 0.62f), (shard.Turn, shard.Cover));
        Assert.Equal(SkillColours.Frost * 0.74f, shard.Colour);
        SkillCell film = SkillCells.Film(0, 0f);
        Assert.Equal((16f, 0f, SkillColours.Frost * 0.12f), (film.Frame, film.Cover, film.Colour));
        Assert.Equal(new FilmPiece(1f, 0f, 0f, 5f), Assert.Single(SkillCells.FilmPieces.ToArray()));
        Assert.Equal(0.25f, SkillCells.FlatCover(0.6f, 0.5f), 4);
    }
}

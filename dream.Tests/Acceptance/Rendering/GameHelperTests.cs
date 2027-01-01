using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

// Proves each measure of the game tests on a made-up input it must accept and one it must refuse.
public sealed class GameHelperTests
{
    private static byte[]? _kept;

    [Fact]
    public void Allocation_is_seen_and_a_step_without_one_counts_nothing()
    {
        Action idle = () => { };
        Action allocating = () => _kept = new byte[1024];
        GameMeasure.Allocated(idle);
        Assert.Equal(0, GameMeasure.Allocated(idle));
        Assert.True(GameMeasure.Allocated(allocating) >= 1024);
        Assert.NotNull(_kept);
    }

    [Fact]
    public void The_median_ignores_one_slow_frame()
    {
        Assert.Equal(2.0, GameMeasure.Median([1.0, 2.0, 900.0]));
        Assert.Equal(2.5, GameMeasure.Median([4.0, 1.0, 3.0, 2.0]));
    }

    [Fact]
    public void A_shader_version_is_read_and_an_include_is_put_in_place()
    {
        Assert.Equal("330", GameMeasure.ShaderVersion("// sky\n#version 330 core\nvoid main() {}\n"));
        Assert.Equal("420", GameMeasure.ShaderVersion("\uFEFF#version 420\n"));
        Assert.Null(GameMeasure.ShaderVersion("float f() { return 1.0; }\n"));
        Assert.Equal("a\nfloat b;\nc", GameMeasure.Included("a\n#include \"b.glsl\"\nc", name => "float b;"));
        Assert.Throws<InvalidOperationException>(() => GameMeasure.Included("#include \"a\"", _ => "#include \"a\""));
    }

    [Fact]
    public void Every_set_of_the_gear_table_fills_eight_slots_with_its_own_pieces()
    {
        Assert.All(GameGear.Sets, set => Assert.Equal(8, GameGear.Ids(set.Gear).Length));
        Assert.Equal(26, GameGear.Sets.SelectMany(set => GameGear.Ids(set.Gear)).Distinct().Count());
    }
}

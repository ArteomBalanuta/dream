using System.Buffers.Binary;
using System.Text;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

// Proves each measure of the people tests on a made-up shape it must accept and one it must refuse.
public sealed class PeopleHelperTests
{
    [Fact]
    public void Pictures_that_match_differ_in_no_pixel_and_a_changed_one_is_counted()
    {
        PeoplePicture picture = new([10, 10, 10, 0, 0, 0], [0.5f, 1f]);
        Assert.Equal(0, picture.DifferingFrom(new([12, 10, 10, 0, 0, 0], [0.5f, 1f])));
        Assert.Equal(1, picture.DifferingFrom(new([13, 10, 10, 0, 0, 0], [0.5f, 1f])));
        Assert.Equal(1, picture.DifferingFrom(new([10, 10, 10, 0, 0, 0], [0.5f, 0.5f])));
        Assert.Equal(1, picture.Covered);
    }

    [Fact]
    public void A_moved_joint_is_measured_and_a_still_one_is_not()
    {
        Matrix4[] rest = [Matrix4.Identity, Matrix4.CreateTranslation(0f, 1f, 0f)];
        Matrix4[] moved = [Matrix4.Identity, Matrix4.CreateTranslation(0f, 1.1f, 0f)];
        Assert.Equal(0f, PeopleJoints.FarthestShift(rest, rest));
        Assert.Equal(0.1f, PeopleJoints.FarthestShift(rest, moved), 3);
        Matrix4[] turned = [Matrix4.CreateRotationY(0.1f), rest[1]];
        Assert.Equal(0f, PeopleJoints.FarthestShift(rest, turned));
        Assert.True(PeopleJoints.LargestDifference(rest, turned) > 0.09f);
    }

    [Fact]
    public void A_skinned_file_is_read_and_a_rigid_one_shows_no_skin()
    {
        const string Json = """
            {"nodes":[{"name":"root"},{"name":"pelvis"},{"mesh":0,"skin":0}],"skins":[{"joints":[0,1]}],
             "meshes":[{"primitives":[{"material":0}]}],"materials":[{"pbrMetallicRoughness":{"baseColorTexture":{"index":0}}}],
             "textures":[{"source":0}],"images":[{"uri":"data:image/png;base64,AAAA"}]}
            """;
        PeopleModel figure = PeopleModel.Read(Glb(Json), "");
        Assert.Equal(["root", "pelvis"], figure.Joints);
        Assert.Equal((1, 1, 1), (figure.Skins, figure.SkinnedNodes, figure.Primitives));
        Assert.NotEqual("", figure.Texture);

        PeopleModel rigid = PeopleModel.Read(Glb("""{"nodes":[{"mesh":0}],"meshes":[{"primitives":[{}]}]}"""), "");
        Assert.Equal((0, 0, 0, ""), (rigid.Skins, rigid.SkinnedNodes, rigid.Primitives, rigid.Texture));
        Assert.Throws<InvalidDataException>(() => PeopleModel.Read(new byte[32], ""));
    }

    private static byte[] Glb(string json)
    {
        byte[] text = Encoding.UTF8.GetBytes(json.PadRight((json.Length + 3) / 4 * 4));
        byte[] file = new byte[20 + text.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(file, 0x46546C67);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(8), (uint)file.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(12), (uint)text.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(16), 0x4E4F534A);
        text.CopyTo(file, 20);
        return file;
    }
}

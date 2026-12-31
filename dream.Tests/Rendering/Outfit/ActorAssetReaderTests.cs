using System.Text.Json.Nodes;
using Dream.Rendering.Contracts;
using Dream.Rendering.Outfit;
using OpenTK.Mathematics;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

public sealed class ActorAssetReaderTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("dream-actor-asset-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Write(byte[] file)
    {
        string path = Path.Combine(_folder, "made-up.glb");
        File.WriteAllBytes(path, file);
        return path;
    }

    private ActorMeshData Read(MadeUpGlb glb) => ActorAssetReader.Read(Write(glb.File()));

    public static TheoryData<string> BadFiles => [.. MadeUpGlb.Bad.Keys];

    [Theory]
    [MemberData(nameof(BadFiles))]
    public void ABadFile_IsRefusedUnderItsRule(string name)
    {
        (ActorAssetRule rule, Func<byte[]> file) = MadeUpGlb.Bad[name];
        string path = Write(file());

        ActorAssetException refused = Assert.Throws<ActorAssetException>(() => ActorAssetReader.Read(path));

        Assert.Equal(rule, refused.Rule);
        Assert.Equal(path, refused.Path);
        Assert.NotEmpty(refused.Detail);
        Assert.Equal($"{rule}: {refused.Detail}", refused.Message);
    }

    [Fact]
    public void AMissingFile_IsUnreadable()
    {
        ActorAssetException refused = Assert.Throws<ActorAssetException>(
            () => ActorAssetReader.Read(Path.Combine(_folder, "none.glb")));

        Assert.Equal(ActorAssetRule.Unreadable, refused.Rule);
    }

    [Theory]
    [InlineData("body")]
    [InlineData("worn")]
    [InlineData("held")]
    [InlineData("drop")]
    public void AGoodFile_ReadsBack(string kind)
    {
        ActorMeshData mesh = Read(MadeUpGlb.Of(kind));

        Assert.Equal(kind, mesh.Kind);
        Assert.Equal([0, 1, 2, 0, 2, 3], mesh.Indices);
        Assert.Equal(4, mesh.Vertices.Length);
        Assert.Equal(new Vector3(0f, 1f, .5f), mesh.Vertices[3].Position);
        Assert.All(mesh.Vertices, vertex => Assert.Equal(Vector3.UnitZ, vertex.Normal));
        Assert.All(mesh.Vertices, vertex => Assert.Equal(Vector3.Zero, vertex.Tangent));
        Assert.Equal(new Vector2(1f, .25f), mesh.Vertices[2].TexCoord0);
        Assert.Null(mesh.Glow);
        Assert.Equal(
            kind == "body" ? [("chest", 0, 3), ("belly", 3, 3)] : Array.Empty<(string, int, int)>(),
            mesh.Regions);
        if (kind is "held" or "drop")
        {
            Assert.All(mesh.Vertices, vertex => Assert.Equal(Vector4.Zero, vertex.Joints));
            Assert.All(mesh.Vertices, vertex => Assert.Equal(Vector4.Zero, vertex.Weights));
        }
    }

    [Fact]
    public void Textures_AreRgbaWithTheRowsFlipped()
    {
        ActorMeshData mesh = Read(MadeUpGlb.Of("held"));

        Assert.Equal((4, 4), (mesh.BaseColour.Width, mesh.BaseColour.Height));
        Assert.Equal([0, 0, 0, 255], mesh.BaseColour.Rgba[..4]);
        Assert.Equal([10, 20, 30, 255], mesh.BaseColour.Rgba[^4..]);
        Assert.Equal((2, 2), (mesh.Surface.Width, mesh.Surface.Height));
        Assert.Equal([255, 90, 40, 7], mesh.Surface.Rgba[^4..]);
    }

    [Fact]
    public void AGlowMap_IsReadWhenItsFactorIsOne()
    {
        MadeUpGlb glb = MadeUpGlb.Of("held");
        glb.AddTexture(MadeUpGlb.Png(4, new Rgba32(200, 100, 50, 255), PngColorType.Rgb));
        glb.Material["emissiveTexture"] = new JsonObject { ["index"] = 2 };
        glb.Material["emissiveFactor"] = new JsonArray(1, 1, 1);

        ActorMeshData mesh = Read(glb);

        Assert.NotNull(mesh.Glow);
        Assert.Equal([200, 100, 50, 255], mesh.Glow.Rgba[^4..]);
    }

    [Fact]
    public void JointNumbers_AreThoseOfTheRig_WhateverTheOrderOfTheSkin()
    {
        ActorMeshData mesh = Read(MadeUpGlb.Of("worn"));

        float spine2 = HumanJoints.IndexOf(HumanJoints.Spine2);
        float spine1 = HumanJoints.IndexOf(HumanJoints.Spine1);
        float pelvis = HumanJoints.IndexOf(HumanJoints.Pelvis);
        Assert.Equal(spine2, mesh.Vertices[0].Joints.X);
        Assert.Equal(spine1, mesh.Vertices[1].Joints.X);
        Assert.Equal((pelvis, spine1), (mesh.Vertices[2].Joints.X, mesh.Vertices[2].Joints.Y));
        Assert.Equal(new Vector4(.75f, .25f, 0f, 0f), mesh.Vertices[2].Weights);
        // A joint without weight may name anything; it must not leave the palette.
        Assert.Equal(0f, mesh.Vertices[3].Joints.W);
    }

    [Fact]
    public void JointNumbersOfShorts_AndWeightsOfBytes_ReadTheSame()
    {
        MadeUpGlb glb = MadeUpGlb.Of("worn");
        glb.Set("JOINTS_0", MadeUpGlb.Shorts(0, 0, 0, 0, 1, 0, 0, 0, 2, 1, 0, 0, 0, 2, 0, 0), MadeUpGlb.UShort, "VEC4", 4);
        glb.Set("WEIGHTS_0", [255, 0, 0, 0, 255, 0, 0, 0, 191, 64, 0, 0, 128, 127, 0, 0], MadeUpGlb.UByte, "VEC4", 4, normalized: true);

        ActorMeshData mesh = Read(glb);

        Assert.Equal(HumanJoints.IndexOf(HumanJoints.Pelvis), mesh.Vertices[2].Joints.X);
        Assert.Equal(new Vector4(191 / 255f, 64 / 255f, 0f, 0f), mesh.Vertices[2].Weights);
    }

    [Fact]
    public void IndicesOfInts_AreAccepted()
    {
        MadeUpGlb glb = MadeUpGlb.Of("held");
        byte[] indices = [0, 0, 0, 0, 1, 0, 0, 0, 2, 0, 0, 0];

        ActorMeshData mesh = Read(glb.Set("indices", indices, MadeUpGlb.UInt, "SCALAR", 3));

        Assert.Equal([0, 1, 2], mesh.Indices);
    }

    [Fact]
    public void TwoDraws_BecomeOneMesh()
    {
        MadeUpGlb glb = MadeUpGlb.Of("worn");
        glb.Doc["meshes"]![0]!["primitives"]!.AsArray().Add(glb.Primitive.DeepClone());

        ActorMeshData mesh = Read(glb);

        Assert.Equal(8, mesh.Vertices.Length);
        Assert.Equal([0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7], mesh.Indices);
    }
}

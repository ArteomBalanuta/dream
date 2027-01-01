using Dream.Rendering.Core;
using Dream.Tests.Integration;

namespace Dream.Tests.Rendering.Outfit;

// Draws a figure's steel with red 1 and everything else with red 0, told by the files alone: metal, the roughness of
// steel and a base colour with more blue than red, which leaves gold out. Handed to FigureRenderer.Draw in
// place of the actor program, so no shading decides what counts as steel. Green and blue carry roughness and metal,
// which tell the other materials apart.
internal static class FigureEyeSteelMask
{
    private const string Fragment = """
        #version 330 core
        in vec2 texCoord0;
        out vec4 FragColor;
        struct Material { sampler2D baseColorTexture; };
        uniform Material material;
        uniform sampler2D uSurfaceMap;
        void main()
        {
            vec3 base = texture(material.baseColorTexture, texCoord0).rgb;
            vec4 maps = texture(uSurfaceMap, texCoord0);
            bool steel = maps.b > 0.9 && maps.g > 0.18 && maps.g < 0.46 && base.b > base.r;
            FragColor = vec4(steel ? 1.0 : 0.0, maps.g, maps.b, 1.0);
        }
        """;

    public static Shader Load()
    {
        string path = Path.Combine(Path.GetTempPath(), $"dream-steel-mask-{Guid.NewGuid():N}.glsl");
        File.WriteAllText(path, Fragment);
        try
        {
            return new Shader(Path.Combine(RepoRoot.Find(), "dream", "shaders", "cubeVertex.glsl"), path);
        }
        finally
        {
            File.Delete(path);
        }
    }
}

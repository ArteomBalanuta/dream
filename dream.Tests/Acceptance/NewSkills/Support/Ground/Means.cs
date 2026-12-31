using System.Text.RegularExpressions;

namespace Dream.Tests.Acceptance.NewSkills.Support.Ground;

// Which drawing means a source file builds of its own: GL calls, a particle pool, a decal or ribbon renderer, a light
// list. What the game had when the system began is listed here, so an edit of it is no new means.
internal static class Means
{
    private static readonly HashSet<string> BaseGlFiles = new(StringComparer.Ordinal)
    {
        "dream/Application/Game.cs", "dream/Client/Menu/MainMenuScene.cs", "dream/Client/Scenes/PlayScene.Render.cs",
        "dream/Client/Scenes/PlayScene.Warmup.cs", "dream/Client/Scenes/PlayScene.cs", "dream/Client/Startup/StartupConnectionScene.cs",
        "dream/Client/Startup/StartupMenuRenderer.cs", "dream/Rendering/Actors/HeldWeaponRenderer.cs",
        "dream/Rendering/Actors/LocalPlayerRenderer.cs", "dream/Rendering/Actors/WornArmourRenderer.cs", "dream/Rendering/Core/GLUtils.cs",
        "dream/Rendering/Core/GpuDebug.cs", "dream/Rendering/Core/GpuFrameTimer.cs", "dream/Rendering/Core/InstanceMatrixBuffer.cs",
        "dream/Rendering/Core/Render.Debug.cs", "dream/Rendering/Core/Render.Hud.cs", "dream/Rendering/Core/Render.ImGui.cs",
        "dream/Rendering/Core/Render.Lifetime.cs", "dream/Rendering/Core/Render.Terrain.cs", "dream/Rendering/Core/Render.Warmup.cs",
        "dream/Rendering/Core/Shader.cs", "dream/Rendering/Core/ShaderWarmup.cs", "dream/Rendering/Core/StaticMeshBuffer.cs",
        "dream/Rendering/Core/StaticTerrainTextureCache.cs", "dream/Rendering/Core/StaticTerrainTileArray.cs",
        "dream/Rendering/Core/TerrainMaterialMapTexture.cs", "dream/Rendering/Core/TextureAnisotropy.cs", "dream/Rendering/Core/TextureDecoder.cs",
        "dream/Rendering/Effects/FxInstanceBuffer.cs", "dream/Rendering/Effects/FxRenderer.cs", "dream/Rendering/Lighting/FrameLightingBuffer.cs",
        "dream/Rendering/Lighting/LightListBuffer.cs", "dream/Rendering/Mist/BoundaryMistBuffer.cs",
        "dream/Rendering/Mist/BoundaryMistVoidRenderer.cs", "dream/Rendering/Mist/ExplorationTexture.cs",
        "dream/Rendering/Mist/WarMistNoiseTexture.cs", "dream/Rendering/Mist/WarMistRenderer.cs", "dream/Rendering/Models/AnimatedModel.cs",
        "dream/Rendering/Post/PostChain.cs", "dream/Rendering/Post/SceneTarget.cs", "dream/Rendering/Shadows/FireShadowListBuffer.cs",
        "dream/Rendering/Shadows/ShadowMapTargets.cs", "dream/Rendering/Sky/SkyRenderer.cs", "dream/Rendering/Ui/Gl/UiFramebufferCapture.cs",
        "dream/Rendering/Ui/Gl/UiGlFontTexture.cs", "dream/Rendering/Ui/Gl/UiGlRenderer.cs", "dream/Rendering/Ui/Gl/UiGlTextureUploader.cs",
        "dream/Rendering/ViewModels/ViewModelRenderer.cs",
    };

    private static readonly HashSet<string> BaseTypes = new(StringComparer.Ordinal)
    {
        "ConsumablePool", "FrameLightingBuffer", "FxFlashList", "FxParticlePool", "LampLightIndex", "LightCollector", "LightList",
        "LightListBuffer", "LightSelection", "PlacedLightIndex",
    };

    private static readonly Regex Comments = new(@"//[^\n]*|/\*.*?\*/", RegexOptions.Singleline);
    private static readonly Regex GlCall = new(@"\bGL\.[A-Z]\w*\s*[(<]");
    private static readonly Regex Declared = new(@"\b(?:class|struct|record(?:\s+(?:struct|class))?|interface)\s+([A-Z]\w*)");
    private static readonly Regex MeansName = new(
        @"Pool$|(Decal|Ribbon|Particle|Trail)\w*(Renderer|Pool|System|Buffer|Simulation|Layer)$|Light\w*(List|Buffer|Collector|Selection|Renderer|System|Index)$|FlashList$");
    private static readonly Regex NewPool = new(@"\bnew\s+FxParticlePool\s*\(");

    // path: from the repository's root, with forward slashes.
    public static IEnumerable<string> OwnMeans(string path, string source)
    {
        string code = Comments.Replace(source, "");
        if (!BaseGlFiles.Contains(path))
        {
            if (GlCall.IsMatch(code))
            {
                yield return $"{path} makes GL calls";
            }

            if (NewPool.IsMatch(code) && !path.EndsWith("/FxSimulation.cs", StringComparison.Ordinal))
            {
                yield return $"{path} holds a particle pool of its own";
            }
        }

        foreach (Match type in Declared.Matches(code))
        {
            string name = type.Groups[1].Value;
            if (MeansName.IsMatch(name) && !BaseTypes.Contains(name))
            {
                yield return $"{path} declares {name}";
            }
        }
    }

    // Whether the measure refuses a made-up renderer of its own and accepts an effect that uses the shared means.
    public static bool Judges() =>
        OwnMeans("dream/Rendering/SkillEffects/CrackDecalRenderer.cs", "class CrackDecalRenderer { void Draw() => GL.DrawArrays(0, 0, 4); }").Count() == 2
        && !OwnMeans("dream/Rendering/SkillEffects/NovaLook.cs", "// no GL.DrawArrays( here\nclass NovaLook { void Draw(FxSimulation fx) { } }").Any();
}

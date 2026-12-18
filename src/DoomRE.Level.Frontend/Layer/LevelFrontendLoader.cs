namespace DoomRE;

/// <summary>Initializes both classic software BSP and modern Vulkan level renderers so switching is instantaneous.</summary>
[LevelLoader]
public class LevelFrontendLoader(LevelBspRenderer bspRenderer, LevelVulkanRenderer vulkanRenderer)
{
    /// <summary>Initializes classic projection tables and uploads static Vulkan geometry for the loaded map.</summary>
    public void Run()
    {
        bspRenderer.Initialize();
        vulkanRenderer.Initialize();
    }
}

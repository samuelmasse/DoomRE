namespace DoomRE;

/// <summary>Orchestrates one complete native-resolution modern gameplay frame (3D world, automap, HUD, and GPU wipe).</summary>
[Level]
public class LevelModernFrame(
    VulkanFrameContext frameContext,
    AppUserSettings settings,
    AppScreenWipe screenWipe,
    AppModern2DRenderer modern2D,
    AppModernWipe modernWipe,
    LevelVulkanRenderer vulkanRenderer,
    LevelAutomap automap,
    LevelModernAutomap modernAutomap,
    LevelModernHud modernHud)
{
    /// <summary>Renders the active level frame at native swapchain resolution with smooth interpolation.</summary>
    public void Render(
        WorldPlayerSession player,
        int displayPlayerIndex,
        float interpAlpha,
        bool allowSubTicYaw,
        string? chatInput)
    {
        var blocks = settings.ScreenBlocks;
        var paletteIdx = LevelHudOverlay.ComputePaletteIndex(player);
        modern2D.Begin();

        if (automap.IsActive)
            modernAutomap.Draw(player, interpAlpha);
        else
        {
            vulkanRenderer.SetGammaLevel(settings.GammaLevel);
            var (vpRect, _, _, _) = vulkanRenderer.ComputeViewport(frameContext.Extent, blocks);
            vulkanRenderer.RenderPlayerView(player, displayPlayerIndex, blocks, interpAlpha, allowSubTicYaw);
            modernHud.DrawViewportBorder(blocks, vpRect);
        }

        if (blocks <= 10)
            modernHud.DrawStatusBar(player);

        modernHud.DrawOverlay(automap.IsActive, chatInput);
        modern2D.Flush(paletteIdx, settings.GammaLevel, automap.IsActive);

        if (screenWipe.IsActive)
            modernWipe.DrawOverlay(interpAlpha);
        else modernWipe.CaptureCurrentFrame();
    }
}

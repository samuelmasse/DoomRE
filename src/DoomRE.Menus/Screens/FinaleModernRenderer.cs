namespace DoomRE;

/// <summary>Native-resolution Vulkan 2D renderer for episode and DOOM II finale screens.</summary>
[World]
public class FinaleModernRenderer(
    AppWadContent wadContent,
    AppUserSettings settings,
    AppScreenWipe screenWipe,
    AppVulkanAssets vulkanAssets,
    AppModern2DRenderer modern2D,
    AppModernWipe modernWipe,
    AppDoomMenuHost doomMenuHost,
    WorldSession session,
    WorldFinaleRunner runner)
{
    /// <summary>Draws the active finale stage (story typewriter, episode ending, or DOOM II cast call) at native resolution.</summary>
    public void Render(float wipeFraction)
    {
        modern2D.Begin();
        var (origin, scale) = modern2D.ComputeClassicLayout();

        if (runner.Stage == 0)
        {
            modern2D.DrawTiledFlat(runner.FlatName, Vec2.Zero, modern2D.ScreenSize, modern2D.ComputeHudScale());
            var chars = Math.Max(0, (runner.Count - 10) / 3);
            modern2D.DrawMultilineText((10f, 10f), runner.StoryText, chars, 11f, origin, scale);
        }
        else if (runner.Stage == 1)
            DrawDoom1Ending(origin, scale);
        else DrawCastCall(origin, scale);

        modern2D.Flush(0, settings.GammaLevel, true);

        if (screenWipe.IsActive)
            modernWipe.DrawOverlay(wipeFraction);
        else modernWipe.CaptureCurrentFrame();

        doomMenuHost.Sync(true);
    }

    private void DrawDoom1Ending(Vec2 origin, Vec2 scale)
    {
        if (session.State.Episode == 3)
        {
            var scroll = Math.Clamp(320 - Math.Max(0, runner.Count - 230) / 2, 0, 320);
            modern2D.DrawPatch("PFUB2", (-scroll, 0f), origin, scale);
            modern2D.DrawPatch("PFUB1", (320 - scroll, 0f), origin, scale);

            if (runner.Count >= 1130)
            {
                var stampIdx = runner.Count < 1180 ? 0 : Math.Clamp((runner.Count - 1180) / 5, 0, 6);
                modern2D.DrawPatch($"END{stampIdx}", (108f, 68f), origin, scale);
            }

            return;
        }

        var name = session.State.Episode switch
        {
            1 => wadContent.Identity.Mode == DoomGameMode.Retail ? "CREDIT" : "HELP2",
            2 => "VICTORY2",
            _ => "ENDPIC",
        };
        modern2D.DrawFullScreenPatch(modern2D.TryGetPatchSize(name, out _) ? name : "CREDIT", origin, scale);
    }

    private void DrawCastCall(Vec2 origin, Vec2 scale)
    {
        modern2D.DrawFullScreenPatch("BOSSBACK", origin, scale);
        var st = DoomInfoCatalog.GetState(runner.CastState);
        var def = wadContent.Sprites.FindSprite(DoomInfoCatalog.GetSpriteName(st.Sprite));

        if (def != null)
        {
            var frameIdx = st.Frame & DoomStateDef.FrameMask;

            if ((uint)frameIdx < (uint)def.FrameCount)
            {
                var frame = def.GetFrame(frameIdx);
                var patchIdx = frame.GetPatch(0);

                if (patchIdx >= 0)
                {
                    var patch = wadContent.Sprites.GetPatch(patchIdx);
                    modern2D.DrawPatchDirect(patch, vulkanAssets.SpriteBaseId + (uint)patchIdx,
                        (160f, 170f), origin, scale, 0, 0, frame.IsFlipped(0));
                }
            }
        }

        modern2D.DrawCenteredText(180f, runner.CastName, origin, scale);
    }
}

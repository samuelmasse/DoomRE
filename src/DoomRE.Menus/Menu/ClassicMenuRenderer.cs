namespace DoomRE;

/// <summary>Renders classic WAD-patch DOOM menus, thermometers, save/load borders, keybinds, and dialogs (<c>m_menu.c</c>).</summary>
[App]
public class ClassicMenuRenderer(
    RootScreen screen,
    AppWadContent wadContent,
    AppRemasterAssets remaster,
    AppUserSettings settings,
    AppControlsMenuAdapter controlsMenu,
    AppPatchCache patches,
    AppDoomText doomText,
    AppFrameBuffer frameBuffer)
{
    private const int SkullXOffset = -32;
    private const int LineHeight = 16;

    private readonly List<MonitorInfo> monitorScratch = [];

    private static readonly int[] OptionRowY = [28, 44, 60, 92, 124, 144, 155];

    private static readonly string[] QuitMessages =
    [
        "please don't leave, there's more\ndemons to toast!",
        "let's beat it -- this is turning\ninto a bloodbath!",
        "i wouldn't leave if i were you.\ndos is much worse.",
        "don't leave yet -- there's a\ndemon around that corner!",
        "ya know, next time you come in here\ni'm gonna toast ya.",
        "go ahead and leave. see if i care.",
    ];

    /// <summary>Draws the active menu page onto <see cref="AppFrameBuffer"/>.</summary>
    public void Draw(
        in ClassicMenuState state,
        Func<int, string>? getSlotLabel,
        string saveEditText,
        string fpsEditText)
    {
        if (!state.Open)
            return;

        switch (state.Page)
        {
            case ClassicMenuKind.Main: DrawMain(state); break;
            case ClassicMenuKind.Episode: DrawEpisode(state); break;
            case ClassicMenuKind.Skill: DrawSkill(state); break;
            case ClassicMenuKind.Options: DrawOptions(state); break;
            case ClassicMenuKind.Sound: DrawSound(state); break;
            case ClassicMenuKind.VideoGameplay: DrawVideoGameplay(state, fpsEditText); break;
            case ClassicMenuKind.Controls: DrawControls(state); break;
            case ClassicMenuKind.Load: DrawSlots(state, "M_LOADG", getSlotLabel, saveEditText); break;
            case ClassicMenuKind.Save: DrawSlots(state, "M_SAVEG", getSlotLabel, saveEditText); break;
            case ClassicMenuKind.ReadThis: DrawReadThis(state); break;
            case ClassicMenuKind.ConfirmQuit:
                DrawConfirmDialog(QuitMessages[state.Selection.QuitIndex % QuitMessages.Length], "TO QUIT");
                break;
            case ClassicMenuKind.ConfirmEndGame:
                DrawConfirmDialog("are you sure you want to end the game?", "TO CONFIRM");
                break;
            case ClassicMenuKind.ConfirmNightmare:
                DrawConfirmDialog("are you sure? this skill level\nisn't even remotely fair.", "TO CONFIRM");
                break;
        }
    }

    private void DrawMain(in ClassicMenuState state)
    {
        DrawPatch("M_DOOM", 94, 2);
        ReadOnlySpan<string> items = ["M_NGAME", "M_OPTION", "M_LOADG", "M_SAVEG", "M_RDTHIS", "M_QUITG"];

        for (var i = 0; i < items.Length; i++)
            DrawPatch(items[i], 97, 64 + i * LineHeight);

        DrawSkull(state.SkullTics, 97, 64 + state.Cursor * LineHeight);
    }

    private void DrawEpisode(in ClassicMenuState state)
    {
        DrawPatch("M_EPISOD", 54, 38);
        var count = wadContent.Identity.Mode == DoomGameMode.Retail ? 4 : 3;

        for (var i = 0; i < count; i++)
            DrawPatch($"M_EPI{i + 1}", 48, 63 + i * LineHeight);

        DrawSkull(state.SkullTics, 48, 63 + state.Cursor * LineHeight);
    }

    private void DrawSkill(in ClassicMenuState state)
    {
        DrawPatch("M_NEWG", 96, 14);
        DrawPatch("M_SKILL", 54, 38);
        ReadOnlySpan<string> items = ["M_JKILL", "M_ROUGH", "M_HURT", "M_ULTRA", "M_NMARE"];

        for (var i = 0; i < items.Length; i++)
            DrawPatch(items[i], 48, 63 + i * LineHeight);

        DrawSkull(state.SkullTics, 48, 63 + state.Cursor * LineHeight);
    }

    private void DrawOptions(in ClassicMenuState state)
    {
        const int x = 60;
        DrawPatch("M_OPTTTL", 108, 6);
        DrawPatch("M_ENDGAM", x, OptionRowY[0]);
        DrawPatch("M_MESSG", x, OptionRowY[1]);
        DrawPatch(settings.ShowMessages ? "M_MSGON" : "M_MSGOFF", x + 120, OptionRowY[1]);
        DrawPatch("M_SCRNSZ", x, OptionRowY[2]);
        DrawThermo(x, OptionRowY[2] + 16, AppUserSettings.MaxScreenBlocks - AppUserSettings.MinScreenBlocks + 1,
            settings.ScreenBlocks - AppUserSettings.MinScreenBlocks);
        DrawPatch("M_MSENS", x, OptionRowY[3]);
        DrawThermo(x, OptionRowY[3] + 16, AppUserSettings.MaxMouseSensitivity + 1, settings.MouseSensitivity);
        DrawPatch("M_SVOL", x, OptionRowY[4]);
        doomText.DrawText(x, OptionRowY[5], "VIDEO & GAMEPLAY...");
        doomText.DrawText(x, OptionRowY[6], "CONTROLS...");

        var row = Math.Clamp(state.Cursor, 0, OptionRowY.Length - 1);
        var skullY = row >= 5 ? OptionRowY[row] - 1 : OptionRowY[row];
        DrawSkull(state.SkullTics, x, skullY);
    }

    private void DrawVideoGameplay(in ClassicMenuState state, string fpsEditText)
    {
        var controls = controlsMenu.Controls;
        doomText.DrawCenteredText(VideoMenuOptions.HeaderY, "VIDEO & GAMEPLAY");

        for (var i = 0; i < VideoMenuOptions.RowCount; i++)
        {
            var y = VideoMenuOptions.StartY + i * VideoMenuOptions.RowPitch;
            doomText.DrawText(VideoMenuOptions.LeftX, y, VideoMenuOptions.GetRowLabel(i, controls));
            var editingFps = state.InputMode == ClassicMenuInputMode.EditingFps && state.Cursor == i;
            var value = editingFps
                ? $"{fpsEditText}_"
                : VideoMenuOptions.GetRowValue(i, settings, screen, monitorScratch);

            if (value.Length > 0)
                doomText.DrawText(VideoMenuOptions.RightX, y, value);
        }

        var hint = VideoMenuOptions.GetFooterHint(state, controls);

        if (hint.Length > 0)
            doomText.DrawCenteredText(VideoMenuOptions.HintY, hint);

        var cursor = Math.Clamp(state.Cursor, 0, VideoMenuOptions.RowCount - 1);
        DrawSkull(state.SkullTics, VideoMenuOptions.LeftX, VideoMenuOptions.StartY + cursor * VideoMenuOptions.RowPitch - 1);
    }

    /// <summary>Formats the live soundtrack source row label shown in the Sound Volume menu.</summary>
    public static string FormatMusicModeLabel(AppUserSettings settings, AppRemasterAssets remaster) => settings.MusicMode switch
    {
        DoomMusicMode.Remix => remaster.HasExtrasMusic ? "MUSIC: IDKFA REMIX" : "MUSIC: IDKFA (NO EXTRAS)",
        DoomMusicMode.Midi => remaster.HasExtrasMusic ? "MUSIC: SC-55 MIDI" : "MUSIC: SC-55 (NO EXTRAS)",
        DoomMusicMode.Opl2 => "MUSIC: OPL2 FM",
        _ => settings.RenderMode == DoomRenderMode.Modern && remaster.HasExtrasMusic
            ? "MUSIC: AUTO (IDKFA)"
            : "MUSIC: AUTO (OPL2)",
    };

    private void DrawSound(in ClassicMenuState state)
    {
        DrawPatch("M_SVOL", 60, 34);
        DrawPatch("M_SFXVOL", 80, 58);
        DrawThermo(80, 74, AppUserSettings.MaxVolume + 1, settings.SfxVolume);
        DrawPatch("M_MUSVOL", 80, 92);
        DrawThermo(80, 108, AppUserSettings.MaxVolume + 1, settings.MusicVolume);
        doomText.DrawText(80, 132, FormatMusicModeLabel(settings, remaster));
        var skullY = state.Cursor switch { 0 => 58, 1 => 92, _ => 131 };
        DrawSkull(state.SkullTics, 80, skullY);
    }

    private void DrawControls(in ClassicMenuState state)
    {
        doomText.DrawCenteredText(8, "CONTROLS");

        for (var i = 0; i < AppControlsMenuAdapter.RowCount; i++)
        {
            var y = 22 + i * 10;
            doomText.DrawText(56, y, controlsMenu.GetLabel(i));
            var right = state.InputMode == ClassicMenuInputMode.CapturingKey && state.Cursor == i
                ? "PRESS INPUT..."
                : controlsMenu.FormatValue(i);
            doomText.DrawText(196, y, right);
        }

        const int resetY = 136;
        doomText.DrawText(56, resetY, "RESET DEFAULTS");
        doomText.DrawCenteredText(154, controlsMenu.FormatFooterHint());
        doomText.DrawCenteredText(166, "EDIT CONTROLS.TOML FOR ALL");

        var skullY = state.Cursor < AppControlsMenuAdapter.RowCount
            ? 22 + state.Cursor * 10 - 1
            : resetY - 1;
        DrawSkull(state.SkullTics, 56, skullY);
    }

    private void DrawSlots(
        in ClassicMenuState state,
        string titlePatch,
        Func<int, string>? getSlotLabel,
        string saveEditText)
    {
        const int x = 80;
        DrawPatch(titlePatch, 72, 28);

        for (var i = 0; i < AppSavePaths.SlotCount; i++)
        {
            var y = 54 + i * 18;
            DrawSaveLoadBorder(x, y);
            var isEditingRow = state.InputMode == ClassicMenuInputMode.EditingSave && i == state.Cursor;
            var label = isEditingRow
                ? $"{saveEditText}_"
                : (getSlotLabel != null ? getSlotLabel(i) : "EMPTY SLOT");
            doomText.DrawText(x, y, label);
        }

        DrawSkull(state.SkullTics, x, 54 + state.Cursor * 18);
    }

    private void DrawSaveLoadBorder(int x, int y)
    {
        DrawPatch("M_LSLEFT", x - 8, y + 7);
        var cx = x;

        for (var i = 0; i < 24; i++)
        {
            DrawPatch("M_LSCNTR", cx, y + 7);
            cx += 8;
        }

        DrawPatch("M_LSRGHT", cx, y + 7);
    }

    private void DrawReadThis(in ClassicMenuState state)
    {
        var name = state.Selection.ReadThisPage == 0
            ? (patches.TryGet("HELP") != null ? "HELP" : "HELP1")
            : "HELP2";
        DrawPatch(name, 0, 0);
    }

    private void DrawConfirmDialog(string message, string actionSuffix)
    {
        var controls = controlsMenu.Controls;
        var yes = controls.FormatUpperPrompt(
            controls.IsGamepadActive ? controls.MenuConfirm.Id : controls.MenuConfirmYes.Id, "Y");
        var no = controls.FormatUpperPrompt(
            controls.IsGamepadActive ? controls.MenuBack.Id : controls.MenuConfirmNo.Id, "N");
        frameBuffer.FillRect((20, 66), (280, 68), 0);
        doomText.DrawMultilineText(32, 76, message, message.Length, 10);
        doomText.DrawCenteredText(116, $"({yes} {actionSuffix} / {no} TO CANCEL)");
    }

    private void DrawThermo(int x, int y, int width, int dot)
    {
        DrawPatch("M_THERML", x, y);
        var xx = x + 8;

        for (var i = 0; i < width; i++)
        {
            DrawPatch("M_THERMM", xx, y);
            xx += 8;
        }

        DrawPatch("M_THERMR", xx, y);
        DrawPatch("M_THERMO", x + 8 + Math.Clamp(dot, 0, width - 1) * 8, y);
    }

    private void DrawSkull(int skullTics, int itemX, int itemY)
    {
        var name = ((skullTics >> 3) & 1) == 0 ? "M_SKULL1" : "M_SKULL2";
        DrawPatch(name, itemX + SkullXOffset, itemY - 5);
    }

    private void DrawPatch(string name, int x, int y)
    {
        var patch = patches.TryGet(name);

        if (patch != null)
            frameBuffer.DrawPatch(patch, (x, y));
    }
}

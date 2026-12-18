namespace DoomRE;

/// <summary>Custom DOOM-styled AlvorKit.UI menu tree built directly from active WAD patches and STCFN bitmap glyphs (no Blend).</summary>
[App]
public class AppDoomMenu(
    RootScreen screen,
    AppWadContent wadContent,
    AppRemasterAssets remaster,
    AppUserSettings settings,
    AppControlsMenuAdapter controlsMenu,
    AppDoomUiTextures textures,
    AppDoomMenuWidgets widgets,
    ClassicMenuOverlay menu,
    AppDoomConfirmMenu confirmMenu)
{
    private readonly List<MonitorInfo> monitorScratch = [];
    private static readonly string[] QuitMessages =
    [
        "please don't leave, there's more\ndemons to toast!",
        "let's beat it -- this is turning\ninto a bloodbath!",
        "i wouldn't leave if i were you.\ndos is much worse.",
        "don't leave yet -- there's a\ndemon around that corner!",
        "ya know, next time you come in here\ni'm gonna toast ya.",
        "go ahead and leave. see if i care.",
    ];

    private static readonly int[] OptionRowY = [28, 44, 60, 92, 124, 144, 155];

    /// <summary>Mounts the full interactive DOOM menu subtree onto <paramref name="root"/> for <paramref name="page"/>.</summary>
    public EntMut Create(EntMut root, ClassicMenuKind page)
    {
        widgets.BeginPage();

        Node(root, out var backdrop)
            .SizeRelativeV(Vec2.One)
            .ColorV(page == ClassicMenuKind.ReadThis ? (0f, 0f, 0f, 1f) : (0f, 0f, 0f, 0.45f));
        {
            Node(backdrop, out var stage)
                .SizeRelativeV(Vec2.Zero)
                .OffsetF(widgets.StageOrigin)
                .SizeF(() => (320f * widgets.StageScale().X, 200f * widgets.StageScale().Y))
                .OnUpdateF(widgets.UpdatePointer);
            {
                if (page == ClassicMenuKind.Main)
                {
                    widgets.MountPatch(stage, "M_DOOM", (94f, 2f));
                    string[] items = ["M_NGAME", "M_OPTION", "M_LOADG", "M_SAVEG", "M_RDTHIS", "M_QUITG"];

                    for (var i = 0; i < items.Length; i++)
                        widgets.MountPatchRow(stage, items[i], (97f, 64f + i * 16f), i, 128f);

                    widgets.MountSkull(stage, () => (97f, 64f + menu.State.Cursor * 16f));
                }
                else if (page == ClassicMenuKind.Episode)
                {
                    widgets.MountPatch(stage, "M_EPISOD", (54f, 38f));
                    var count = wadContent.Identity.Mode == DoomGameMode.Retail ? 4 : 3;

                    for (var i = 0; i < count; i++)
                        widgets.MountPatchRow(stage, $"M_EPI{i + 1}", (48f, 63f + i * 16f), i, 160f);

                    widgets.MountSkull(stage, () => (48f, 63f + menu.State.Cursor * 16f));
                }
                else if (page == ClassicMenuKind.Skill)
                {
                    widgets.MountPatch(stage, "M_NEWG", (96f, 14f));
                    widgets.MountPatch(stage, "M_SKILL", (54f, 38f));
                    string[] skills = ["M_JKILL", "M_ROUGH", "M_HURT", "M_ULTRA", "M_NMARE"];

                    for (var i = 0; i < skills.Length; i++)
                        widgets.MountPatchRow(stage, skills[i], (48f, 63f + i * 16f), i, 160f);

                    widgets.MountSkull(stage, () => (48f, 63f + menu.State.Cursor * 16f));
                }
                else if (page == ClassicMenuKind.Options)
                {
                    widgets.MountPatch(stage, "M_OPTTTL", (108f, 6f));
                    widgets.MountPatchRow(stage, "M_ENDGAM", (60f, OptionRowY[0]), 0, 140f);
                    widgets.MountPatchRow(stage, "M_MESSG", (60f, OptionRowY[1]), 1, 168f);

                    Node(stage)
                        .SizeRelativeV(Vec2.Zero)
                        .OffsetF(() =>
                        {
                            var sc = widgets.StageScale();
                            var name = settings.ShowMessages ? "M_MSGON" : "M_MSGOFF";
                            var (_, ofs) = textures.GetPatchMetrics(name);
                            return ((180f - ofs.X) * sc.X, (OptionRowY[1] - ofs.Y) * sc.Y);
                        })
                        .SizeF(() =>
                        {
                            var sc = widgets.StageScale();
                            var (sz, _) = textures.GetPatchMetrics(settings.ShowMessages ? "M_MSGON" : "M_MSGOFF");
                            return (sz.X * sc.X, sz.Y * sc.Y);
                        })
                        .TextureF(() => textures.GetPatchTexture(settings.ShowMessages ? "M_MSGON" : "M_MSGOFF"));

                    widgets.MountPatchRow(stage, "M_SCRNSZ", (60f, OptionRowY[2]), 2, 140f);
                    widgets.MountThermo(stage, (60f, OptionRowY[2] + 16f),
                        AppUserSettings.MaxScreenBlocks - AppUserSettings.MinScreenBlocks + 1, 2,
                        () => settings.ScreenBlocks - AppUserSettings.MinScreenBlocks);

                    widgets.MountPatchRow(stage, "M_MSENS", (60f, OptionRowY[3]), 3, 180f);
                    widgets.MountThermo(stage, (60f, OptionRowY[3] + 16f),
                        AppUserSettings.MaxMouseSensitivity + 1, 3, () => settings.MouseSensitivity);

                    widgets.MountPatchRow(stage, "M_SVOL", (60f, OptionRowY[4]), 4, 150f);
                    widgets.MountTextRow(stage, (60f, OptionRowY[5]), 220f, 5, () => "VIDEO & GAMEPLAY...");
                    widgets.MountTextRow(stage, (60f, OptionRowY[6]), 220f, 6, () => "CONTROLS...");

                    widgets.MountSkull(stage, () =>
                    {
                        var r = Math.Clamp(menu.State.Cursor, 0, OptionRowY.Length - 1);
                        return (60f, r >= 5 ? OptionRowY[r] - 1f : OptionRowY[r]);
                    });
                }
                else if (page == ClassicMenuKind.VideoGameplay)
                {
                    var controls = controlsMenu.Controls;
                    widgets.MountCenteredHeader(stage, VideoMenuOptions.HeaderY, "VIDEO & GAMEPLAY");
                    const float rightOffset = VideoMenuOptions.RightX - VideoMenuOptions.LeftX;

                    for (var i = 0; i < VideoMenuOptions.RowCount - 1; i++)
                    {
                        var row = i;
                        var y = VideoMenuOptions.StartY + i * VideoMenuOptions.RowPitch;
                        widgets.MountTwoColumnTextRow(
                            stage,
                            (VideoMenuOptions.LeftX, y),
                            rightOffset,
                            256f,
                            row,
                            () => VideoMenuOptions.GetRowLabel(row, controls),
                            () => menu.State.InputMode == ClassicMenuInputMode.EditingFps && menu.State.Cursor == row
                                ? $"{menu.FpsEditText}_"
                                : VideoMenuOptions.GetRowValue(row, settings, screen, monitorScratch));
                    }

                    var lastRow = VideoMenuOptions.RowCount - 1;
                    widgets.MountTextRow(
                        stage,
                        (VideoMenuOptions.LeftX, VideoMenuOptions.StartY + lastRow * VideoMenuOptions.RowPitch),
                        256f,
                        lastRow,
                        () => VideoMenuOptions.GetRowLabel(lastRow, controls));
                    Node(stage, out var hintNode)
                        .SizeRelativeV(Vec2.Zero)
                        .OffsetF(() => (0f, VideoMenuOptions.HintY * widgets.StageScale().Y))
                        .SizeF(() => (320f * widgets.StageScale().X, 11f * widgets.StageScale().Y))
                        .OnDrawF(() =>
                        {
                            var hint = VideoMenuOptions.GetFooterHint(menu.State, controls);

                            if (hint.Length == 0)
                                return;

                            var sc = widgets.StageScale();
                            var x = hintNode.PositionR.X + (320f - textures.MeasureTextWidth(hint)) * 0.5f * sc.X;
                            textures.DrawBitmapText((x, hintNode.PositionR.Y), hint, sc, new(0.85f, 0.85f, 0.85f, 1f));
                        });
                    widgets.MountSkull(stage, () =>
                    {
                        var c = Math.Clamp(menu.State.Cursor, 0, VideoMenuOptions.RowCount - 1);
                        return (VideoMenuOptions.LeftX, VideoMenuOptions.StartY + c * VideoMenuOptions.RowPitch - 1f);
                    });
                }
                else if (page == ClassicMenuKind.Sound)
                {
                    widgets.MountPatch(stage, "M_SVOL", (60f, 34f));
                    widgets.MountPatchRow(stage, "M_SFXVOL", (80f, 58f), 0, 140f);
                    widgets.MountThermo(stage, (80f, 74f), AppUserSettings.MaxVolume + 1, 0, () => settings.SfxVolume);
                    widgets.MountPatchRow(stage, "M_MUSVOL", (80f, 92f), 1, 140f);
                    widgets.MountThermo(stage, (80f, 108f), AppUserSettings.MaxVolume + 1, 1, () => settings.MusicVolume);
                    widgets.MountTextRow(stage, (80f, 132f), 210f, 2, () => ClassicMenuRenderer.FormatMusicModeLabel(settings, remaster));
                    widgets.MountSkull(stage, () => (80f, menu.State.Cursor switch { 0 => 58f, 1 => 92f, _ => 131f }));
                }
                else if (page == ClassicMenuKind.Controls)
                {
                    widgets.MountCenteredHeader(stage, 8f, "CONTROLS");

                    for (var i = 0; i < AppControlsMenuAdapter.RowCount; i++)
                    {
                        var idx = i;
                        widgets.MountTwoColumnTextRow(
                            stage,
                            (56f, 22f + i * 10f),
                            140f,
                            220f,
                            idx,
                            () => controlsMenu.GetLabel(idx),
                            () => menu.State.InputMode == ClassicMenuInputMode.CapturingKey && menu.State.Cursor == idx
                                ? "PRESS INPUT..."
                                : controlsMenu.FormatValue(idx));
                    }

                    widgets.MountTextRow(stage, (56f, 136f), 200f, AppControlsMenuAdapter.RowCount, () => "RESET DEFAULTS");
                    Node(stage, out var footerHint)
                        .SizeRelativeV(Vec2.Zero)
                        .OffsetF(() => (0f, 154f * widgets.StageScale().Y))
                        .SizeF(() => (320f * widgets.StageScale().X, 24f * widgets.StageScale().Y))
                        .OnDrawF(() =>
                        {
                            var sc = widgets.StageScale();
                            var hint = controlsMenu.FormatFooterHint();
                            var x1 = footerHint.PositionR.X + (320f - textures.MeasureTextWidth(hint)) * 0.5f * sc.X;
                            textures.DrawBitmapText((x1, footerHint.PositionR.Y), hint, sc, new(0.85f, 0.85f, 0.85f, 1f));
                            const string sub = "EDIT CONTROLS.TOML FOR ALL";
                            var x2 = footerHint.PositionR.X + (320f - textures.MeasureTextWidth(sub)) * 0.5f * sc.X;
                            textures.DrawBitmapText((x2, footerHint.PositionR.Y + 12f * sc.Y), sub, sc, new(0.65f, 0.65f, 0.65f, 1f));
                        });
                    widgets.MountSkull(stage, () =>
                    {
                        var c = menu.State.Cursor;
                        return (56f, c < AppControlsMenuAdapter.RowCount ? 22f + c * 10f - 1f : 135f);
                    });
                }
                else if (page is ClassicMenuKind.Load or ClassicMenuKind.Save)
                {
                    widgets.MountPatch(stage, page == ClassicMenuKind.Load ? "M_LOADG" : "M_SAVEG", (72f, 28f));

                    for (var i = 0; i < AppSavePaths.SlotCount; i++)
                    {
                        var slot = i;
                        var y = 54f + i * 18f;
                        widgets.MountPatch(stage, "M_LSLEFT", (72f, y + 7f));

                        for (var k = 0; k < 24; k++)
                            widgets.MountPatch(stage, "M_LSCNTR", (80f + k * 8f, y + 7f));

                        widgets.MountPatch(stage, "M_LSRGHT", (272f, y + 7f));
                        widgets.MountTextRow(stage, (80f, y), 196f, slot, () =>
                        {
                            var editing = menu.State.InputMode == ClassicMenuInputMode.EditingSave && menu.State.Cursor == slot;
                            return editing ? $"{menu.SaveEditText}_" : menu.GetSlotLabel(slot);
                        });
                    }

                    widgets.MountSkull(stage, () => (80f, 54f + menu.State.Cursor * 18f));
                }
                else if (page == ClassicMenuKind.ConfirmQuit)
                    confirmMenu.Create(stage, () => QuitMessages[menu.State.Selection.QuitIndex % QuitMessages.Length]);
                else if (page == ClassicMenuKind.ConfirmEndGame)
                    confirmMenu.Create(stage, () => "are you sure you want to end the game?");
                else if (page == ClassicMenuKind.ConfirmNightmare)
                    confirmMenu.Create(stage, () => "are you sure? this skill level\nisn't even remotely fair.");
            }

            if (page == ClassicMenuKind.ReadThis)
            {
                string ResolveHelp() => menu.State.Selection.ReadThisPage == 0
                    ? (textures.GetPatchTexture("HELP") != null ? "HELP" : "HELP1")
                    : "HELP2";

                Node(backdrop)
                    .SizeRelativeV(Vec2.Zero)
                    .IsSelectableV(true)
                    .CursorV(CursorShape.Hand)
                    .OffsetF(() =>
                    {
                        var origin = widgets.StageOrigin();
                        var sc = widgets.StageScale();
                        var (sz, _) = textures.GetPatchMetrics(ResolveHelp());
                        return (origin.X + (320f - sz.X) * 0.5f * sc.X, origin.Y);
                    })
                    .SizeF(() =>
                    {
                        var sc = widgets.StageScale();
                        var (sz, _) = textures.GetPatchMetrics(ResolveHelp());
                        return (sz.X * sc.X, sz.Y * sc.Y);
                    })
                    .TextureF(() => textures.GetPatchTexture(ResolveHelp()))
                    .OnClickF(() => menu.ClickRow(0));
            }
        }

        return backdrop;
    }
}

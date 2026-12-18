namespace DoomRE;

/// <summary>Live handles returned by <see cref="AppDisplaySettingsMenu.Create"/> for focus and popup coordination.</summary>
public record AppDisplaySettingsHandle(
    EntMut Root,
    BlendDropdownHandle Popup,
    EntMut[] EditableFields);

/// <summary>Native Blend UI Display &amp; Video Settings panel embedded inside the Boot / Game Picker screen.</summary>
[App]
public class AppDisplaySettingsMenu(
    RootBlendUi bl,
    RootScreen screen,
    AppUserSettings settings,
    AppSettingsStore settingsStore)
{
    private const float ModalSnapUnit = 2f;
    private const float ScreenInset = 32f;
    private const float PreferredWidth = 560f;
    private const float MinimumWidth = 340f;
    private const float PreferredHeight = 560f;

    private static readonly BlendDropdownItem[] DisplayModeItems =
    [
        new("Windowed"),
        new("Borderless Fullscreen"),
    ];

    private static readonly BlendDropdownItem[] RendererItems =
    [
        new("Modern (Vulkan 3D)"),
        new("Classic (320x200 Software)"),
    ];

    private static readonly BlendDropdownItem[] VSyncItems =
    [
        new("Off (Immediate)"),
        new("On (FIFO)"),
    ];

    /// <summary>Mounts the Display &amp; Video Settings modal under <paramref name="root"/>.</summary>
    public AppDisplaySettingsHandle Create(EntMut root, Action onBack)
    {
        var monitors = new List<MonitorInfo>(4);
        screen.GetMonitors(monitors);
        var monitorItems = BuildMonitorItems(monitors);
        var refreshRate = VideoMenuOptions.GetActiveRefreshRate(screen, monitors);
        var optimalCap = VideoMenuOptions.GetOptimalRefreshCap(refreshRate);

        EntMut fpsField;
        EntMut bgFpsField;
        EntMut scaleField;
        BlendDropdownHandle popup;

        Node(root, out var backdrop)
            .Mutate(bl.S.Board)
            .ColorV(bl.S.Palette.AppBackground)
            .IsSelectableV(true)
            .IsSilentFocusableV(true);
        {
            Node(backdrop, out var modal)
                .Mutate(bl.S.ModalPanel)
                .SizeAlignmentSnapV(ModalSnapUnit)
                .SizeF(() => ModalSize(backdrop));
            {
                BuildTitle(modal);

                Node(modal, out var content)
                    .Mutate(bl.S.ModalContent)
                    .InnerSizingV(InnerSizing.VerticalWeight)
                    .InnerSpacingV(bl.S.Metrics.LooseSpacing);
                {
                    popup = bl.Dropdown.Create(backdrop);
                    bl.ScrollView.Create(content, out var viewport, out var form, 36f);
                    viewport.Mutate()
                        .SizeRelativeV((1f, 1f));
                    form.Mutate()
                        .InnerSpacingV(bl.S.Metrics.CompactSpacing)
                        .PaddingV((0f, 2f, 4f, 2f));
                    {
                        BuildSectionLabel(form, "Display");
                        MountDropdown(form, popup, "Display Mode", DisplayModeItems,
                            () => screen.IsFullscreen ? 1 : 0,
                            idx => screen.IsFullscreen = idx == 1);
                        MountDropdown(form, popup, "Monitor", monitorItems,
                            () => Math.Clamp(screen.MonitorIndex, 0, Math.Max(0, monitorItems.Length - 1)),
                            idx => screen.MonitorIndex = idx);
                        MountDropdown(form, popup, "VSync", VSyncItems,
                            () => screen.VSyncMode == VSyncMode.On ? 1 : 0,
                            idx => screen.VSyncMode = idx == 1 ? VSyncMode.On : VSyncMode.Off);

                        BuildSectionLabel(form, "Frame Pacing");
                        fpsField = bl.Fields.IntField(form, new()
                        {
                            Label = "FPS Limit (0 = Uncapped, min 30)",
                            Get = () => screen.MaxFps,
                            Set = v => screen.MaxFps = ApplyFieldFpsFloor(screen.MaxFps, v, WindowScreen.MinMaxFps, VideoMenuOptions.MaxFpsCap),
                            Min = 0,
                            Max = VideoMenuOptions.MaxFpsCap,
                        });
                        fpsField.Mutate().SizeWeightTypeV(SizeWeightType.Self);
                        BuildFpsChips(form, optimalCap, refreshRate);

                        bgFpsField = bl.Fields.IntField(form, new()
                        {
                            Label = "Background FPS Limit (0 = Match, min 15)",
                            Get = () => screen.BackgroundMaxFps,
                            Set = v => screen.BackgroundMaxFps = ApplyFieldFpsFloor(screen.BackgroundMaxFps, v, WindowScreen.MinBackgroundMaxFps, 240),
                            Min = 0,
                            Max = 240,
                        });
                        bgFpsField.Mutate().SizeWeightTypeV(SizeWeightType.Self);
                        BuildBgFpsChips(form);

                        BuildSectionLabel(form, "Renderer & Gameplay");
                        MountDropdown(form, popup, "Renderer", RendererItems,
                            () => settings.RenderMode == DoomRenderMode.Modern ? 0 : 1,
                            idx =>
                            {
                                settings.RenderMode = idx == 0 ? DoomRenderMode.Modern : DoomRenderMode.Classic;
                                settingsStore.Save();
                            });

                        scaleField = bl.Fields.SliderField(form, new()
                        {
                            Label = "Internal Render Scale (%)",
                            Get = () => settings.RenderScale,
                            Set = v =>
                            {
                                settings.RenderScale = (int)MathF.Round(v);
                                settingsStore.Save();
                            },
                            Step = 5f,
                            Min = AppUserSettings.MinRenderScale,
                            Max = AppUserSettings.MaxRenderScale,
                            Format = "0",
                        });
                        scaleField.Mutate().SizeWeightTypeV(SizeWeightType.Self);
                        BuildScaleChips(form);

                        bl.Fields.Checkbox(form, "Always Run", () => settings.AlwaysRun, () =>
                        {
                            settings.AlwaysRun = !settings.AlwaysRun;
                            settingsStore.Save();
                        });
                    }

                    BuildFooter(content, onBack);
                }
            }
        }

        return new(backdrop, popup, [fpsField, bgFpsField, scaleField]);
    }

    private void BuildTitle(EntMut modal)
    {
        Node(modal, out var title)
            .Mutate(bl.S.PanelTitle)
            .InnerLayoutV(InnerLayout.HorizontalList)
            .InnerSizingV(InnerSizing.HorizontalWeight)
            .PaddingV(bl.S.Metrics.PanelTitlePadding);
        {
            Node(title)
                .Mutate(bl.S.EmphasisText)
                .SizeWeightTypeV(SizeWeightType.Self)
                .SizeRelativeV((0f, 1f))
                .SizeTextRelativeV((1f, 0f))
                .TextV("Display & Video Settings");
        }
    }

    private void BuildSectionLabel(EntMut parent, string text)
    {
        Node(parent)
            .Mutate(bl.S.MutedText)
            .SizeWeightTypeV(SizeWeightType.Self)
            .SizeRelativeV((1f, 0f))
            .SizeV((0f, bl.S.Metrics.MetricRowHeight + 2f))
            .TextV(text);
    }

    private void MountDropdown(
        EntMut parent,
        BlendDropdownHandle popup,
        string label,
        BlendDropdownItem[] items,
        Func<int> get,
        Action<int> pick)
    {
        var field = bl.Fields.DropdownField(parent, popup, label, items, get, pick);
        field.Mutate().SizeWeightTypeV(SizeWeightType.Self);
    }

    private void BuildFpsChips(EntMut parent, int optimalCap, int refreshRate)
    {
        var row = CreateChipRow(parent);
        AddChip(row, "Uncapped", () => screen.MaxFps = 0);

        if (optimalCap > 0)
            AddChip(row, $"{optimalCap} ({refreshRate}Hz - 3)", () => screen.MaxFps = optimalCap);

        AddChip(row, "60", () => screen.MaxFps = 60);
        AddChip(row, "120", () => screen.MaxFps = 120);
        AddChip(row, "144", () => screen.MaxFps = 144);
        AddChip(row, "240", () => screen.MaxFps = 240);
        AddChip(row, "360", () => screen.MaxFps = 360);
    }

    private void BuildBgFpsChips(EntMut parent)
    {
        var row = CreateChipRow(parent);
        AddChip(row, "15", () => screen.BackgroundMaxFps = 15);
        AddChip(row, "30", () => screen.BackgroundMaxFps = 30);
        AddChip(row, "60", () => screen.BackgroundMaxFps = 60);
        AddChip(row, "Match", () => screen.BackgroundMaxFps = 0);
    }

    private void BuildScaleChips(EntMut parent)
    {
        var row = CreateChipRow(parent);
        ReadOnlySpan<int> scales = [25, 50, 75, 100, 150, 200];

        foreach (var pct in scales)
        {
            var value = pct;
            AddChip(row, $"{value}%", () =>
            {
                settings.RenderScale = value;
                settingsStore.Save();
            });
        }
    }

    private EntMut CreateChipRow(EntMut parent)
    {
        Node(parent, out var row)
            .Mutate(bl.S.HorizontalRow)
            .SizeWeightTypeV(SizeWeightType.Self)
            .SizeV((0f, bl.S.Metrics.ChipHeight + 2f))
            .InnerSpacingV(bl.S.Metrics.CompactSpacing);
        return row;
    }

    private void AddChip(EntMut row, string label, Action onClick)
    {
        Node(row)
            .Mutate(bl.S.Chip)
            .SizeWeightTypeV(SizeWeightType.Self)
            .TextV(label)
            .OnClickF(onClick);
    }

    private void BuildFooter(EntMut content, Action onBack)
    {
        Node(content, out var footer)
            .Mutate(bl.S.HorizontalRow)
            .SizeWeightTypeV(SizeWeightType.Self)
            .SizeV((0f, bl.S.Metrics.ButtonHeight))
            .InnerSpacingV(bl.S.Metrics.LooseSpacing);
        {
            Node(footer)
                .Mutate(bl.S.Button)
                .SizeWeightTypeV(SizeWeightType.Self)
                .TextV("Reset Defaults")
                .OnClickF(ApplyOptimalDefaults);

            Node(footer)
                .ColorV(default);

            Node(footer)
                .Mutate(bl.S.Button)
                .SizeWeightTypeV(SizeWeightType.Self)
                .TextV("Back")
                .OnClickF(() =>
                {
                    settingsStore.Save();
                    onBack();
                });
        }
    }

    private void ApplyOptimalDefaults()
    {
        screen.ApplyOptimalDefaults();
        settings.RenderMode = DoomRenderMode.Modern;
        settings.RenderScale = 100;
        settings.AlwaysRun = true;
        settingsStore.Save();
    }

    private static BlendDropdownItem[] BuildMonitorItems(List<MonitorInfo> monitors)
    {
        if (monitors.Count == 0)
            return [new("Display 1")];

        var items = new BlendDropdownItem[monitors.Count];

        for (var i = 0; i < monitors.Count; i++)
        {
            var m = monitors[i];
            var hz = m.RefreshRate > 0 ? $" @ {m.RefreshRate}Hz" : string.Empty;
            items[i] = new($"{i + 1}: {m.Name} ({m.Size.X}x{m.Size.Y}{hz})");
        }

        return items;
    }

    private static Vec2 ModalSize(EntMut backdrop)
    {
        var availableWidth = MathF.Max(MinimumWidth, backdrop.SizeR.X - (ScreenInset * 2f));
        var availableHeight = MathF.Max(260f, backdrop.SizeR.Y - (ScreenInset * 2f));
        var width = MathF.Min(availableWidth, PreferredWidth);
        var height = MathF.Min(availableHeight, PreferredHeight);
        return (SnapFloor(width), SnapFloor(height));
    }

    private static int ApplyFieldFpsFloor(int current, int next, int minPositive, int max)
    {
        if (next <= 0)
            return 0;

        if (next < minPositive)
            return current >= minPositive ? 0 : minPositive;

        return Math.Clamp(next, minPositive, max);
    }

    private static float SnapFloor(float value) =>
        MathF.Floor(MathF.Max(0f, value) / ModalSnapUnit) * ModalSnapUnit;
}

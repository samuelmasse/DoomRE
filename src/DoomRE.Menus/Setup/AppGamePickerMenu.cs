namespace DoomRE;

/// <summary>Minimal, scrollable <see cref="AlvorKit"/> Blend UI game picker grouped by WAD installation source.</summary>
[App]
public class AppGamePickerMenu(RootBlendUi bl)
{
    /// <summary>Height in logical pixels of each source group header inside the scroll view.</summary>
    public const float GroupHeaderHeight = 26f;

    /// <summary>Height in logical pixels of each game row inside the scroll view.</summary>
    public const float RowHeight = 32f;

    /// <summary>Vertical border clearance in logical pixels inside the scroll view content container.</summary>
    public const float ListPaddingY = 1f;

    private const float ModalSnapUnit = 2f;
    private const float ScreenInset = 32f;
    private const float PreferredWidth = 560f;
    private const float MinimumWidth = 320f;
    private const float MaxModalHeight = 600f;
    private const int MaxVisiblePwads = 4;

    /// <summary>Mounts the game picker dialog under <paramref name="root"/> and returns its live handles.</summary>
    public AppGamePickerHandle Create(EntMut root, AppGamePickerProps props)
    {
        var showFilter = props.Games.Count > props.FilterThreshold;
        var hasMods = props.Mods.Count > 0;
        var pwadListHeight = hasMods
            ? (Math.Min(props.Mods.Count, MaxVisiblePwads) * bl.S.Metrics.FieldHeight) + 8f
            : 0f;

        EntMut filterField = default;
        EntMut listViewport;
        BlendScrollHandle listScroll;

        Node(root, out var backdrop)
            .Mutate(bl.S.Board)
            .ColorV(bl.S.Palette.AppBackground)
            .IsSelectableV(true)
            .IsSilentFocusableV(true);
        {
            Node(backdrop, out var modal)
                .Mutate(bl.S.ModalPanel)
                .SizeAlignmentSnapV(ModalSnapUnit)
                .SizeF(() => ModalSize(backdrop, props.Groups.Count, props.Games.Count, showFilter, pwadListHeight));
            {
                BuildTitle(modal);

                Node(modal, out var content)
                    .Mutate(bl.S.ModalContent)
                    .InnerSizingV(InnerSizing.VerticalWeight)
                    .InnerSpacingV(bl.S.Metrics.LooseSpacing);
                {
                    if (showFilter)
                        filterField = BuildFilter(content, props);

                    listScroll = BuildGameList(content, props, out listViewport);

                    if (hasMods)
                        BuildModsSection(content, props, pwadListHeight);

                    BuildFolderSection(content, props);
                    BuildFooter(content, props);
                }
            }
        }

        return new(backdrop, listViewport, listScroll, filterField);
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
                .TextV("Select Game");
        }
    }

    private EntMut BuildFilter(EntMut content, AppGamePickerProps props)
    {
        var field = bl.Fields.TextField(content, new()
        {
            Placeholder = "Filter...",
            Get = props.GetFilter,
            Set = props.SetFilter,
            OnChanged = props.SetFilter,
            RevertOnEscape = false,
        });
        field.Mutate().SizeWeightTypeV(SizeWeightType.Self);
        return field;
    }

    private BlendScrollHandle BuildGameList(EntMut content, AppGamePickerProps props, out EntMut viewport)
    {
        var scroll = bl.ScrollView.Create(content, out viewport, out var listContent, RowHeight * 2f);
        viewport.Mutate()
            .SizeRelativeV((1f, 1f))
            .ColorV(bl.S.Palette.AppBackground)
            .Mutate(bl.S.Border);
        listContent.Mutate()
            .PaddingV((1f, ListPaddingY, 1f, ListPaddingY));

        for (var g = 0; g < props.Groups.Count; g++)
        {
            var groupIndex = g;
            var header = BuildHeaderBar(listContent, props.Groups[g].Label, props.Groups[g].Location, g > 0);
            header.Mutate().IsDisabledF(() => !props.HasVisibleInGroup(groupIndex));

            for (var i = 0; i < props.Games.Count; i++)
            {
                if (props.Games[i].GroupIndex == g)
                    BuildGameRow(listContent, props, i, props.Games[i]);
            }
        }

        return scroll;
    }

    private EntMut BuildHeaderBar(EntMut parent, string label, string location, bool topRule)
    {
        Node(parent, out var header)
            .SizeRelativeV((1f, 0f))
            .SizeV((0f, GroupHeaderHeight))
            .InnerLayoutV(InnerLayout.HorizontalList)
            .InnerSizingV(InnerSizing.HorizontalWeight)
            .InnerSpacingV(bl.S.Metrics.LooseSpacing)
            .PaddingV((12f, 0f, 12f, 0f))
            .ColorV(bl.S.Palette.Raised)
            .Mutate(bl.S.BottomRule);

        if (topRule)
            bl.S.TopRule(header);

        Node(header)
            .Mutate(bl.S.EmphasisText)
            .FontSizeV(bl.S.Metrics.MutedFontSize)
            .SizeWeightTypeV(SizeWeightType.Self)
            .SizeRelativeV((0f, 1f))
            .SizeTextRelativeV((1f, 0f))
            .TextV(label);

        Node(header)
            .Mutate(bl.S.MutedText)
            .SizeWeightV(1f)
            .SizeRelativeV((1f, 1f))
            .TextAlignmentV(Alignment.Right | Alignment.Vertical)
            .TextPaddingV((0f, 0f, bl.S.Metrics.RightGlyphPadding, 0f))
            .TextV(location);

        return header;
    }

    private void BuildGameRow(EntMut parent, AppGamePickerProps props, int index, AppGamePickerRow item)
    {
        var wasHovered = false;
        var wad = item.Wad;

        Node(parent, out var row)
            .SizeRelativeV((1f, 0f))
            .SizeV((0f, RowHeight))
            .InnerLayoutV(InnerLayout.HorizontalList)
            .InnerSizingV(InnerSizing.HorizontalWeight)
            .InnerSpacingV(bl.S.Metrics.LooseSpacing)
            .PaddingV((12f, 0f, 12f, 0f))
            .IsSelectableV(true)
            .IsFocusableV(true)
            .CursorF(() => CursorShape.Hand)
            .IsDisabledF(() => !props.IsVisible(item))
            .ColorF(() => RowColor(row, props, index))
            .OnClickF(() => props.LaunchGame(wad))
            .OnUpdateF(() =>
            {
                var hovered = row.IsHoveredR;

                if (hovered && !wasHovered)
                    props.ClearKeyboardSelection();

                wasHovered = hovered;
            })
            .Mutate(bl.S.ActivateOnEnter);
        {
            Node(row)
                .Mutate(bl.S.Text)
                .SizeWeightV(1f)
                .SizeRelativeV((1f, 1f))
                .TextV(item.Title);

            Node(row)
                .Mutate(bl.S.MutedText)
                .SizeWeightTypeV(SizeWeightType.Self)
                .SizeRelativeV((0f, 1f))
                .SizeTextRelativeV((1f, 0f))
                .TextAlignmentV(Alignment.Right | Alignment.Vertical)
                .TextPaddingV((0f, 0f, bl.S.Metrics.RightGlyphPadding, 0f))
                .TextV(wad.FileName);
        }
    }

    private void BuildModsSection(EntMut content, AppGamePickerProps props, float pwadListHeight)
    {
        Node(content, out var box)
            .SizeWeightTypeV(SizeWeightType.Self)
            .SizeRelativeV((1f, 0f))
            .SizeInnerSumRelativeV((0f, 1f))
            .InnerLayoutV(InnerLayout.VerticalList)
            .PaddingV((1f, ListPaddingY, 1f, ListPaddingY))
            .ColorV(bl.S.Palette.AppBackground)
            .Mutate(bl.S.Border);
        {
            BuildHeaderBar(box, "Mods", props.ModsLocation, false);

            bl.ScrollView.Create(box, out var viewport, out var listContent);
            viewport.Mutate()
                .SizeRelativeV((1f, 0f))
                .SizeV((0f, pwadListHeight));
            listContent.Mutate()
                .PaddingV((11f, 4f, 11f, 4f));

            foreach (var item in props.Mods)
                BuildModRow(listContent, props, item);
        }
    }

    private void BuildModRow(EntMut parent, AppGamePickerProps props, AppGamePickerMod item)
    {
        var wad = item.Wad;
        var row = bl.Fields.Checkbox(parent, wad.FileName, () => props.IsPwadEnabled(wad), () => props.TogglePwad(wad));

        if (string.IsNullOrEmpty(item.TargetHint))
            return;

        Node(row)
            .Mutate(bl.S.MutedText)
            .IsFloatingV(true)
            .SizeRelativeV((1f, 1f))
            .TextAlignmentV(Alignment.Right | Alignment.Vertical)
            .TextPaddingV((0f, 0f, bl.S.Metrics.RightGlyphPadding, 0f))
            .TextV(item.TargetHint);
    }

    private void BuildFolderSection(EntMut content, AppGamePickerProps props)
    {
        Node(content, out var section)
            .SizeWeightTypeV(SizeWeightType.Self)
            .SizeRelativeV((1f, 0f))
            .SizeInnerSumRelativeV((0f, 1f))
            .InnerLayoutV(InnerLayout.VerticalList)
            .InnerSpacingV(bl.S.Metrics.CompactSpacing);
        {
            Node(section)
                .Mutate(bl.S.MutedText)
                .SizeRelativeV((1f, 0f))
                .SizeV((0f, bl.S.Metrics.MetricRowHeight))
                .TextV("Drop additional WADs or mods here");

            Node(section, out var row)
                .Mutate(bl.S.HorizontalRow)
                .SizeV((0f, bl.S.Metrics.ButtonHeight))
                .InnerSpacingV(bl.S.Metrics.LooseSpacing);
            {
                Node(row)
                    .Mutate(bl.S.Field)
                    .SizeWeightV(1f)
                    .SizeV((0f, bl.S.Metrics.ButtonHeight))
                    .TextColorV(bl.S.Palette.Text)
                    .TextV(props.GameDataDirectory);

                Node(row)
                    .Mutate(bl.S.Button)
                    .SizeWeightTypeV(SizeWeightType.Self)
                    .TextV("Open Folder")
                    .OnClickF(props.OpenGameDataFolder);
            }
        }
    }

    private void BuildFooter(EntMut content, AppGamePickerProps props)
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
                .TextV("Display Settings")
                .OnClickF(props.OpenSettings);

            Node(footer)
                .ColorV(default);

            Node(footer)
                .Mutate(bl.S.Button)
                .SizeWeightTypeV(SizeWeightType.Self)
                .TextV(props.CancelLabel)
                .OnClickF(props.Cancel);
        }
    }

    private Vec4 RowColor(EntMut row, AppGamePickerProps props, int index)
    {
        if (row.IsPressedR)
            return bl.S.Palette.Selection;

        if (row.IsHoveredR || row.IsFocusedR || props.GetKeyboardIndex() == index)
            return bl.S.Palette.Hover;

        return default;
    }

    private Vec2 ModalSize(EntMut backdrop, int groupCount, int gameCount, bool showFilter, float pwadListHeight)
    {
        var pad = bl.S.Metrics.ModalContentPadding;
        var spacing = bl.S.Metrics.LooseSpacing;
        var desiredListHeight = (Math.Max(1, gameCount) * RowHeight)
            + (groupCount * GroupHeaderHeight)
            + (ListPaddingY * 2f);
        var modsHeight = pwadListHeight > 0f
            ? spacing + GroupHeaderHeight + pwadListHeight + (ListPaddingY * 2f)
            : 0f;
        var folderHeight = spacing + bl.S.Metrics.MetricRowHeight + bl.S.Metrics.CompactSpacing + bl.S.Metrics.ButtonHeight;
        var desiredHeight = bl.S.Metrics.PanelTitleHeight
            + pad.Y + pad.W
            + (showFilter ? bl.S.Metrics.FieldHeight + spacing : 0f)
            + desiredListHeight
            + modsHeight
            + folderHeight
            + spacing + bl.S.Metrics.ButtonHeight;

        var availableWidth = MathF.Max(MinimumWidth, backdrop.SizeR.X - (ScreenInset * 2f));
        var availableHeight = MathF.Max(220f, backdrop.SizeR.Y - (ScreenInset * 2f));
        var width = MathF.Min(availableWidth, PreferredWidth);
        var height = MathF.Min(MathF.Min(availableHeight, MaxModalHeight), desiredHeight);
        return (SnapFloor(width), SnapFloor(height));
    }

    private static float SnapFloor(float value) =>
        MathF.Floor(MathF.Max(0f, value) / ModalSnapUnit) * ModalSnapUnit;
}

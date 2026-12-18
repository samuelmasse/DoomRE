namespace DoomRE;

/// <summary>Interactive <see cref="AlvorKit"/> Blend UI screen for choosing and launching full-game DOOM TAS demos.</summary>
[App]
public class TasWatchMenu(RootBlendUi bl)
{
    private static readonly float[] PickerSpeeds = [1f, 2f, 4f, 8f, 16f, 64f];

    /// <summary>Mounts the TAS picker card under <paramref name="root"/> and returns its root container.</summary>
    public EntMut Create(EntMut root, TasWatchProps props)
    {
        var accent = new Vec4(0.82f, 0.24f, 0.16f, 1f);

        Node(root, out var backdrop)
            .Mutate(bl.S.Board)
            .ColorV(bl.S.Palette.AppBackground)
            .IsSelectableV(true)
            .IsSilentFocusableV(true);
        {
            Node(backdrop, out var card)
                .Mutate(bl.S.ModalPanel)
                .InnerSizingV(InnerSizing.None)
                .SizeV((680f, 0f))
                .SizeInnerSumRelativeV((0f, 1f));
            {
                Node(card)
                    .SizeRelativeV((1f, 0f))
                    .SizeV((0f, 2f))
                    .ColorV(accent);

                Node(card, out var titleBar)
                    .Mutate(bl.S.HeaderStrip)
                    .SizeV((0f, 36f))
                    .PaddingV((16f, 0f, 16f, 0f));
                {
                    Node(titleBar)
                        .Mutate(bl.S.EmphasisText)
                        .SizeWeightV(1f)
                        .SizeRelativeV((1f, 1f))
                        .FontSizeV(14)
                        .TextV("DoomRE — TAS Watcher");

                    Node(titleBar)
                        .Mutate(bl.S.MutedLabel)
                        .SizeWeightTypeV(SizeWeightType.Self)
                        .AlignmentV(Alignment.Vertical)
                        .TextV("Vanilla DOOM v1.9 Demos");
                }

                Node(card, out var body)
                    .SizeRelativeV((1f, 0f))
                    .SizeInnerSumRelativeV((0f, 1f))
                    .InnerLayoutV(InnerLayout.VerticalList)
                    .PaddingV((20f, 16f, 20f, 16f))
                    .InnerSpacingV(12f);
                {
                    Node(body, out var bannerBox)
                        .SizeRelativeV((1f, 0f))
                        .SizeInnerSumRelativeV((0f, 1f))
                        .InnerLayoutV(InnerLayout.VerticalList)
                        .PaddingV((12f, 9f, 12f, 9f))
                        .ColorV(props.HighlightBanner ? bl.S.Palette.ActiveSurface : bl.S.Palette.AppBackground)
                        .Mutate(bl.S.Border);
                    {
                        Node(bannerBox)
                            .Mutate(props.HighlightBanner ? bl.S.EmphasisText : bl.S.Text)
                            .FontSizeV(12)
                            .SizeRelativeV((1f, 0f))
                            .SizeTextRelativeV((0f, 1f))
                            .TextWrapV(true)
                            .TextF(() => props.GetBanner());
                    }

                    Node(body, out var speedRow)
                        .Mutate(bl.S.HorizontalRow)
                        .SizeV((0f, bl.S.Metrics.ButtonHeight))
                        .InnerSpacingV(6f);
                    {
                        Node(speedRow)
                            .Mutate(bl.S.MutedLabel)
                            .SizeWeightTypeV(SizeWeightType.Self)
                            .AlignmentV(Alignment.Vertical)
                            .TextV("SPEED");

                        foreach (var speed in PickerSpeeds)
                        {
                            var captured = speed;
                            var active = MathF.Abs(props.SelectedSpeed - captured) < 0.01f;
                            Node(speedRow)
                                .Mutate(active ? bl.S.ActiveButton : bl.S.Button)
                                .SizeWeightTypeV(SizeWeightType.Self)
                                .TextV($"{captured:0}x")
                                .OnClickF(() => props.SelectSpeed(captured));
                        }

                        Node(speedRow)
                            .Mutate(bl.S.MutedText)
                            .SizeWeightV(1f)
                            .SizeRelativeV((1f, 1f))
                            .TextAlignmentV(Alignment.Right | Alignment.Vertical)
                            .TextV("In-game: [ / ] speed | Backspace picker");
                    }

                    Node(body)
                        .Mutate(bl.S.MutedLabel)
                        .TextV("SELECT A TAS TO WATCH TO COMPLETION (CLICK OR PRESS 1-9)");

                    Node(body, out var list)
                        .SizeRelativeV((1f, 0f))
                        .SizeInnerSumRelativeV((0f, 1f))
                        .InnerLayoutV(InnerLayout.VerticalList)
                        .InnerSpacingV(6f);
                    {
                        foreach (var row in props.Rows)
                        {
                            var entry = row.Entry;
                            var statusText = !row.HasIwad
                                ? $"Missing {entry.IwadFileName}"
                                : row.IsCached ? "Ready" : "Download";
                            var actionText = !row.HasIwad
                                ? "No WAD"
                                : row.IsCached ? "Watch" : "Fetch & Watch";

                            Node(list, out var item)
                                .Mutate(bl.S.HorizontalRow)
                                .SizeV((0f, 52f))
                                .PaddingV((12f, 6f, 10f, 6f))
                                .InnerSpacingV(10f)
                                .ColorV(bl.S.Palette.AppBackground)
                                .Mutate(bl.S.Border);
                            {
                                Node(item, out var meta)
                                    .SizeWeightV(1f)
                                    .SizeRelativeV((1f, 1f))
                                    .InnerLayoutV(InnerLayout.VerticalList)
                                    .InnerSpacingV(2f);
                                {
                                    Node(meta)
                                        .Mutate(bl.S.EmphasisText)
                                        .FontSizeV(13)
                                        .SizeRelativeV((1f, 0f))
                                        .SizeV((0f, 18f))
                                        .TextV($"{row.Index}. {entry.Title}");

                                    Node(meta)
                                        .Mutate(bl.S.MutedText)
                                        .FontSizeV(11)
                                        .SizeRelativeV((1f, 0f))
                                        .SizeV((0f, 16f))
                                        .TextV($"{entry.Details} | {statusText}");
                                }

                                Node(item)
                                    .Mutate(row.HasIwad && row.IsCached ? bl.S.ActiveButton : bl.S.Button)
                                    .SizeWeightTypeV(SizeWeightType.Self)
                                    .AlignmentV(Alignment.Vertical)
                                    .TextV(actionText)
                                    .OnClickF(() => props.WatchTas(entry));
                            }
                        }
                    }

                    Node(body)
                        .SizeRelativeV((1f, 0f))
                        .SizeV((0f, bl.S.Metrics.Hairline))
                        .ColorV(bl.S.Palette.Border);

                    Node(body, out var footer)
                        .Mutate(bl.S.HorizontalRow)
                        .SizeV((0f, bl.S.Metrics.ButtonHeight))
                        .InnerSpacingV(8f);
                    {
                        Node(footer)
                            .Mutate(bl.S.MutedText)
                            .SizeWeightV(1f)
                            .SizeRelativeV((1f, 1f))
                            .TextV($"Cache: {props.TasDirectory}");

                        if (props.HasMissingDownloads)
                        {
                            Node(footer)
                                .Mutate(bl.S.Button)
                                .SizeWeightTypeV(SizeWeightType.Self)
                                .TextV("Download Missing")
                                .OnClickF(props.DownloadMissing);
                        }

                        Node(footer)
                            .Mutate(bl.S.Button)
                            .SizeWeightTypeV(SizeWeightType.Self)
                            .TextV("Quit")
                            .OnClickF(props.Quit);
                    }
                }
            }
        }

        return backdrop;
    }
}

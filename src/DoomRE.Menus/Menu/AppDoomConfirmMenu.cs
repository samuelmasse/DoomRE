namespace DoomRE;

/// <summary>Custom DOOM AlvorKit.UI confirmation dialog with clickable YES/NO bitmap buttons.</summary>
[App]
public class AppDoomConfirmMenu(RootUi ui, AppControls controls, AppDoomUiTextures textures, ClassicMenuOverlay menu)
{
    /// <summary>Mounts a centered DOOM confirmation dialog onto <paramref name="stage"/>.</summary>
    public void Create(EntMut stage, Func<string> getMessage)
    {
        Vec2 StageScale() => AppDoomUiTextures.GetStageLayout(ui.Default.Size).Scale;

        void MountActionButton(EntMut parent, float logicalX, Func<string> getLabel, bool confirm, Vec4 idleBg, Vec4 hoverBg)
        {
            Node(parent, out var btn)
                .SizeRelativeV(Vec2.Zero)
                .IsSelectableV(true)
                .CursorV(CursorShape.Hand)
                .ColorF(() => btn.IsHoveredR ? hoverBg : idleBg)
                .OffsetF(() =>
                {
                    var sc = StageScale();
                    return (logicalX * sc.X, 58f * sc.Y);
                })
                .SizeF(() =>
                {
                    var sc = StageScale();
                    return (84f * sc.X, 16f * sc.Y);
                })
                .OnClickF(() => menu.ResolveConfirm(confirm))
                .OnDrawF(() =>
                {
                    var sc = StageScale();
                    var label = getLabel();
                    var tw = textures.MeasureTextWidth(label) * sc.X;
                    var px = btn.PositionR.X + (btn.SizeR.X - tw) * 0.5f;
                    var py = btn.PositionR.Y + 4f * sc.Y;
                    textures.DrawBitmapText((px, py), label, sc, Vec4.One);
                });
        }

        Node(stage, out var frame)
            .SizeRelativeV(Vec2.Zero)
            .ColorV((0.55f, 0.12f, 0.08f, 0.95f))
            .OffsetF(() =>
            {
                var sc = StageScale();
                return (20f * sc.X, 54f * sc.Y);
            })
            .SizeF(() =>
            {
                var sc = StageScale();
                return (280f * sc.X, 88f * sc.Y);
            });
        {
            Node(frame, out var box)
                .SizeRelativeV(Vec2.Zero)
                .ColorV((0.06f, 0.02f, 0.02f, 0.96f))
                .OffsetF(() => (2f * StageScale().X, 2f * StageScale().Y))
                .SizeF(() => (276f * StageScale().X, 84f * StageScale().Y));
            {
                Node(box, out var msgNode)
                    .SizeRelativeV(Vec2.Zero)
                    .OffsetF(() => (12f * StageScale().X, 12f * StageScale().Y))
                    .SizeF(() => (252f * StageScale().X, 42f * StageScale().Y))
                    .OnDrawF(() => textures.DrawMultilineBitmapText(msgNode.PositionR, getMessage(), 10f, StageScale(), Vec4.One));

                MountActionButton(
                    box,
                    42f,
                    () => controls.FormatLabeledShortcut("YES", controls.IsGamepadActive ? controls.MenuConfirm.Id : controls.MenuConfirmYes.Id),
                    true,
                    (0.26f, 0.06f, 0.05f, 0.94f),
                    (0.52f, 0.11f, 0.08f, 1f));
                MountActionButton(
                    box,
                    150f,
                    () => controls.FormatLabeledShortcut("NO", controls.IsGamepadActive ? controls.MenuBack.Id : controls.MenuConfirmNo.Id),
                    false,
                    (0.16f, 0.14f, 0.13f, 0.94f),
                    (0.34f, 0.30f, 0.27f, 1f));
            }
        }
    }
}

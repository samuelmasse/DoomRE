namespace DoomRE;

/// <summary>Custom DOOM AlvorKit.UI widget builders backed by WAD patches, thermometers, and STCFN bitmap text.</summary>
[App]
public class AppDoomMenuWidgets(RootUi ui, AppDoomUiTextures textures, ClassicMenuOverlay menu)
{
    private Vec2 lastPointer;
    private bool pointerMoved;

    /// <summary>Gets the active logical 320x200 stage scale inside the default UI surface.</summary>
    public Vec2 StageScale() => AppDoomUiTextures.GetStageLayout(ui.Default.Size).Scale;

    /// <summary>Gets the centered 4:3 stage top-left origin inside the default UI surface.</summary>
    public Vec2 StageOrigin() => AppDoomUiTextures.GetStageLayout(ui.Default.Size).Origin;

    /// <summary>Snapshots current pointer coordinates when mounting a menu page so stationary cursors do not hijack focus.</summary>
    public void BeginPage()
    {
        lastPointer = ui.Mouse.Position;
        pointerMoved = false;
    }

    /// <summary>Refreshes whether the mouse moved during the current UI frame.</summary>
    public void UpdatePointer()
    {
        var cur = ui.Mouse.Position;
        pointerMoved = cur != lastPointer;
        lastPointer = cur;
    }

    /// <summary>Mounts a static WAD patch node positioned in 320x200 logical stage coordinates.</summary>
    public void MountPatch(EntMut parent, string lumpName, Vec2 pos)
    {
        Node(parent)
            .SizeRelativeV(Vec2.Zero)
            .OffsetF(() =>
            {
                var sc = StageScale();
                var (_, ofs) = textures.GetPatchMetrics(lumpName);
                return ((pos.X - ofs.X) * sc.X, (pos.Y - ofs.Y) * sc.Y);
            })
            .SizeF(() =>
            {
                var sc = StageScale();
                var (sz, _) = textures.GetPatchMetrics(lumpName);
                return (sz.X * sc.X, sz.Y * sc.Y);
            })
            .TextureF(() => textures.GetPatchTexture(lumpName));
    }

    /// <summary>Mounts a clickable WAD patch menu row that highlights on pointer motion without overriding keyboard navigation.</summary>
    public void MountPatchRow(EntMut parent, string lumpName, Vec2 pos, int rowIndex, float minWidth)
    {
        Node(parent, out var row)
            .SizeRelativeV(Vec2.Zero)
            .IsSelectableV(true)
            .CursorV(CursorShape.Hand)
            .OffsetF(() =>
            {
                var sc = StageScale();
                var (_, ofs) = textures.GetPatchMetrics(lumpName);
                return ((pos.X - ofs.X) * sc.X, (pos.Y - ofs.Y) * sc.Y);
            })
            .SizeF(() =>
            {
                var sc = StageScale();
                var (sz, _) = textures.GetPatchMetrics(lumpName);
                return (MathF.Max(sz.X, minWidth) * sc.X, MathF.Max(sz.Y, 14f) * sc.Y);
            })
            .OnUpdateF(() =>
            {
                if (row.IsHoveredR && pointerMoved)
                    menu.HoverRow(rowIndex);
            })
            .OnClickF(() => menu.ClickRow(rowIndex));
        {
            Node(row)
                .SizeRelativeV(Vec2.Zero)
                .SizeF(() =>
                {
                    var sc = StageScale();
                    var (sz, _) = textures.GetPatchMetrics(lumpName);
                    return (sz.X * sc.X, sz.Y * sc.Y);
                })
                .TextureF(() => textures.GetPatchTexture(lumpName));
        }
    }

    /// <summary>Mounts a clickable <c>STCFN</c> bitmap text row in 320x200 logical stage coordinates.</summary>
    public void MountTextRow(EntMut parent, Vec2 pos, float width, int rowIndex, Func<string> getText)
    {
        Node(parent, out var row)
            .SizeRelativeV(Vec2.Zero)
            .IsSelectableV(true)
            .CursorV(CursorShape.Hand)
            .OffsetF(() =>
            {
                var sc = StageScale();
                return (pos.X * sc.X, (pos.Y - 1f) * sc.Y);
            })
            .SizeF(() =>
            {
                var sc = StageScale();
                return (width * sc.X, 11f * sc.Y);
            })
            .OnUpdateF(() =>
            {
                if (row.IsHoveredR && pointerMoved)
                    menu.HoverRow(rowIndex);
            })
            .OnClickF(() => menu.ClickRow(rowIndex))
            .OnDrawF(() =>
            {
                var sc = StageScale();
                var tint = menu.State.Cursor == rowIndex ? new Vec4(1f, 0.96f, 0.72f, 1f) : Vec4.One;
                textures.DrawBitmapText((row.PositionR.X, row.PositionR.Y + sc.Y), getText(), sc, tint);
            });
    }

    /// <summary>Mounts a centered <c>STCFN</c> bitmap header at logical row <paramref name="logicalY"/>.</summary>
    public void MountCenteredHeader(EntMut parent, float logicalY, string text)
    {
        Node(parent, out var header)
            .SizeRelativeV(Vec2.Zero)
            .OffsetF(() => (0f, logicalY * StageScale().Y))
            .SizeF(() => (320f * StageScale().X, 11f * StageScale().Y))
            .OnDrawF(() =>
            {
                var sc = StageScale();
                var x = header.PositionR.X + (320f - textures.MeasureTextWidth(text)) * 0.5f * sc.X;
                textures.DrawBitmapText((x, header.PositionR.Y), text, sc, Vec4.One);
            });
    }

    /// <summary>Mounts a clickable two-column <c>STCFN</c> row with crisp left and right aligned columns.</summary>
    public void MountTwoColumnTextRow(
        EntMut parent,
        Vec2 pos,
        float rightColumnOffset,
        float width,
        int rowIndex,
        Func<string> getLeft,
        Func<string> getRight)
    {
        Node(parent, out var row)
            .SizeRelativeV(Vec2.Zero)
            .IsSelectableV(true)
            .CursorV(CursorShape.Hand)
            .OffsetF(() =>
            {
                var sc = StageScale();
                return (pos.X * sc.X, (pos.Y - 1f) * sc.Y);
            })
            .SizeF(() =>
            {
                var sc = StageScale();
                return (width * sc.X, 11f * sc.Y);
            })
            .OnUpdateF(() =>
            {
                if (row.IsHoveredR && pointerMoved)
                    menu.HoverRow(rowIndex);
            })
            .OnClickF(() => menu.ClickRow(rowIndex))
            .OnDrawF(() =>
            {
                var sc = StageScale();
                var tint = menu.State.Cursor == rowIndex ? new Vec4(1f, 0.96f, 0.72f, 1f) : Vec4.One;
                var py = row.PositionR.Y + sc.Y;
                textures.DrawBitmapText((row.PositionR.X, py), getLeft(), sc, tint);
                textures.DrawBitmapText((row.PositionR.X + rightColumnOffset * sc.X, py), getRight(), sc, tint);
            });
    }

    /// <summary>Mounts an interactive DOOM thermometer slider supporting click and drag adjustment.</summary>
    public void MountThermo(EntMut parent, Vec2 pos, int steps, int rowIndex, Func<int> getValue)
    {
        var trackW = (steps + 2) * 8f;

        void ApplyPointer(EntMut bar)
        {
            var sc = StageScale();
            var localX = ui.Mouse.Position.X - bar.PositionR.X - 10f * sc.X;
            var next = Math.Clamp((int)MathF.Floor(localX / MathF.Max(1f, 8f * sc.X)), 0, steps - 1);

            if (next != getValue())
                menu.SetSliderFromUi(rowIndex, next);
        }

        Node(parent, out var bar)
            .SizeRelativeV(Vec2.Zero)
            .IsSelectableV(true)
            .CursorV(CursorShape.Hand)
            .OffsetF(() =>
            {
                var sc = StageScale();
                return ((pos.X - 2f) * sc.X, (pos.Y - 2f) * sc.Y);
            })
            .SizeF(() =>
            {
                var sc = StageScale();
                return ((trackW + 4f) * sc.X, 17f * sc.Y);
            })
            .OnPressF(() => ApplyPointer(bar))
            .OnUpdateF(() =>
            {
                if (bar.IsHoveredR && pointerMoved)
                    menu.HoverRow(rowIndex);

                if (bar.IsPressedR)
                    ApplyPointer(bar);
            });
        {
            MountPatch(bar, "M_THERML", (2f, 2f));

            for (var s = 0; s < steps; s++)
                MountPatch(bar, "M_THERMM", (10f + s * 8f, 2f));

            MountPatch(bar, "M_THERMR", (10f + steps * 8f, 2f));

            Node(bar)
                .SizeRelativeV(Vec2.Zero)
                .OffsetF(() =>
                {
                    var sc = StageScale();
                    var (_, ofs) = textures.GetPatchMetrics("M_THERMO");
                    var dot = Math.Clamp(getValue(), 0, steps - 1);
                    return ((10f + dot * 8f - ofs.X) * sc.X, (2f - ofs.Y) * sc.Y);
                })
                .SizeF(() =>
                {
                    var sc = StageScale();
                    var (sz, _) = textures.GetPatchMetrics("M_THERMO");
                    return (sz.X * sc.X, sz.Y * sc.Y);
                })
                .TextureF(() => textures.GetPatchTexture("M_THERMO"));
        }
    }

    /// <summary>Mounts the animated blinking DOOM skull selector next to the active row.</summary>
    public void MountSkull(EntMut parent, Func<Vec2> getLogicalPos)
    {
        Node(parent)
            .SizeRelativeV(Vec2.Zero)
            .OffsetF(() =>
            {
                var sc = StageScale();
                var name = ((menu.State.SkullTics >> 3) & 1) == 0 ? "M_SKULL1" : "M_SKULL2";
                var (_, ofs) = textures.GetPatchMetrics(name);
                var p = getLogicalPos();
                return ((p.X - 32f - ofs.X) * sc.X, (p.Y - 5f - ofs.Y) * sc.Y);
            })
            .SizeF(() =>
            {
                var sc = StageScale();
                var name = ((menu.State.SkullTics >> 3) & 1) == 0 ? "M_SKULL1" : "M_SKULL2";
                var (sz, _) = textures.GetPatchMetrics(name);
                return (sz.X * sc.X, sz.Y * sc.Y);
            })
            .TextureF(() => textures.GetPatchTexture(((menu.State.SkullTics >> 3) & 1) == 0 ? "M_SKULL1" : "M_SKULL2"));
    }
}

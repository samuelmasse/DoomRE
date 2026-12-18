namespace DoomRE;

/// <summary>Native-resolution indexed 2D quad and vector line batcher for modern HUD, screens, and automap.</summary>
[App]
public unsafe class AppModern2DRenderer(
    VulkanFrameContext frameContext,
    AppVk vk,
    AppVulkanAssets assets,
    AppModernPipelines pipelines,
    AppWadContent wadContent,
    AppDoomText doomText)
{
    private const int InitialQuadCapacity = 4096;
    private const int InitialLineCapacity = 8192;
    private const int SpaceWidth = 4;

    private readonly VulkanBuffer[] quadBuffers = new VulkanBuffer[VulkanGraphicsSession.FramesInFlight];
    private readonly VulkanBuffer[] lineBuffers = new VulkanBuffer[VulkanGraphicsSession.FramesInFlight];
    private readonly int[] quadCapacities = new int[VulkanGraphicsSession.FramesInFlight];
    private readonly int[] lineCapacities = new int[VulkanGraphicsSession.FramesInFlight];
    private Gpu2DVertex[] quadCpu = new Gpu2DVertex[InitialQuadCapacity];
    private Gpu2DVertex[] lineCpu = new Gpu2DVertex[InitialLineCapacity];
    private int quadCount;
    private int lineCount;

    /// <summary>Gets the active swapchain viewport size in physical pixels.</summary>
    public Vec2 ScreenSize => (Math.Max(1u, frameContext.Extent.Width), Math.Max(1u, frameContext.Extent.Height));

    /// <summary>Computes aspect-corrected 4:3 (320x200 stretched 1.2x vertically) placement inside the current swapchain.</summary>
    public (Vec2 Origin, Vec2 Scale) ComputeClassicLayout()
    {
        var size = ScreenSize;
        var aspect = AppVulkanPresenter.ClassicDisplayAspect;
        var drawW = size.X / size.Y > aspect ? size.Y * aspect : size.X;
        var drawH = drawW / aspect;
        return (((size.X - drawW) * 0.5f, (size.Y - drawH) * 0.5f), (drawW / AppFrameBuffer.DefaultWidth, drawH / AppFrameBuffer.DefaultHeight));
    }

    /// <summary>Computes scale where vertical 200 logical units fill full screen height with 1.2x DOOM pixel aspect.</summary>
    public Vec2 ComputeHudScale()
    {
        var sy = ScreenSize.Y / AppFrameBuffer.DefaultHeight;
        return (sy / 1.2f, sy);
    }

    /// <summary>Clears queued quads and lines for a new 2D pass.</summary>
    public void Begin()
    {
        quadCount = 0;
        lineCount = 0;
    }

    /// <summary>Queues a solid palette-indexed rectangle in physical pixel coordinates.</summary>
    public void DrawSolidRect(Vec2 posPx, Vec2 sizePx, byte paletteIndex, int colormapIndex)
    {
        var flags = ((uint)colormapIndex & 255u) | (((uint)paletteIndex & 255u) << 8);
        AddQuad(posPx, sizePx, Vec2.Zero, Vec2.Zero, Gpu2DVertex.SolidTexId, flags);
    }

    /// <summary>Queues a crisp single-pixel vector line in physical pixel coordinates for the modern automap.</summary>
    public void DrawLine(Vec2 p0, Vec2 p1, byte paletteIndex)
    {
        EnsureCpu(ref lineCpu, lineCount, lineCount + 2);
        var flags = ((uint)paletteIndex & 255u) << 8;
        lineCpu[lineCount++] = new(p0, Vec2.Zero, Gpu2DVertex.SolidTexId, flags);
        lineCpu[lineCount++] = new(p1, Vec2.Zero, Gpu2DVertex.SolidTexId, flags);
    }

    /// <summary>Queues a seamlessly tiled 64x64 WAD flat covering the given physical pixel rectangle.</summary>
    public void DrawTiledFlat(string flatName, Vec2 posPx, Vec2 sizePx, Vec2 pixelScale)
    {
        if (!assets.IsReady || !wadContent.IsLoaded || wadContent.Textures.FlatCount == 0)
            return;

        var flatIdx = wadContent.Textures.FindFlat(flatName);
        var texId = assets.FlatBaseId + (uint)flatIdx;
        var uvMax = new Vec2(sizePx.X / MathF.Max(0.1f, pixelScale.X), sizePx.Y / MathF.Max(0.1f, pixelScale.Y));
        AddQuad(posPx, sizePx, Vec2.Zero, uvMax, texId, Gpu2DVertex.FlagTiled);
    }

    /// <summary>Returns the pixel dimensions of a packed Modern patch (including widescreen remaster overrides).</summary>
    public bool TryGetPatchSize(string lumpName, out Vec2i size)
    {
        if (assets.TryGetPatchId(lumpName, out _, out var patch))
        {
            size = patch.Size;
            return true;
        }

        size = Vec2i.Zero;
        return false;
    }

    /// <summary>Queues a full-screen 320x200 or widescreen 560x200 patch centered over the 4:3 virtual stage.</summary>
    public void DrawFullScreenPatch(string lumpName, Vec2 origin43, Vec2 scale43)
    {
        if (!assets.TryGetPatchId(lumpName, out var texId, out var patch))
            return;

        var offsetX = (AppFrameBuffer.DefaultWidth - patch.Width) * 0.5f;
        DrawPatchDirect(patch, texId, (offsetX, 0f), origin43, scale43, 0, 0, false);
    }

    /// <summary>Queues a named WAD patch at logical 320x200 coordinates mapped by <paramref name="originPx"/> and <paramref name="scale"/>.</summary>
    public void DrawPatch(string lumpName, Vec2 logicalPos, Vec2 originPx, Vec2 scale) =>
        DrawPatch(lumpName, logicalPos, originPx, scale, 0, 0, false);

    /// <summary>Queues a named WAD patch with explicit colormap, player color translation, and horizontal flip.</summary>
    public void DrawPatch(
        string lumpName,
        Vec2 logicalPos,
        Vec2 originPx,
        Vec2 scale,
        int colormapIndex,
        int translationSlot,
        bool flipped)
    {
        if (!assets.TryGetPatchId(lumpName, out var texId, out var patch))
            return;

        DrawPatchDirect(patch, texId, logicalPos, originPx, scale, colormapIndex, translationSlot, flipped);
    }

    /// <summary>Queues a pre-resolved WAD patch or sprite texture at logical coordinates.</summary>
    public void DrawPatchDirect(
        WadPatch patch,
        uint texId,
        Vec2 logicalPos,
        Vec2 originPx,
        Vec2 scale,
        int colormapIndex,
        int translationSlot,
        bool flipped)
    {
        var px = originPx.X + (logicalPos.X - patch.Offset.X) * scale.X;
        var py = originPx.Y + (logicalPos.Y - patch.Offset.Y) * scale.Y;
        var pw = patch.Width * scale.X;
        var ph = patch.Height * scale.Y;
        var u0 = flipped ? patch.Width : 0f;
        var u1 = flipped ? 0f : patch.Width;
        var flags = ((uint)colormapIndex & 255u) | (((uint)translationSlot & 3u) << Gpu2DVertex.TranslationShift);
        AddQuad((px, py), (pw, ph), (u0, 0f), (u1, patch.Height), texId, flags);
    }

    /// <summary>Queues single-line <c>STCFN</c> DOOM bitmap text at logical coordinates.</summary>
    public void DrawText(Vec2 logicalPos, ReadOnlySpan<char> text, Vec2 originPx, Vec2 scale)
    {
        var cx = logicalPos.X;

        foreach (var ch in text)
        {
            if (ch == '\n')
                break;

            if (ch == ' ')
            {
                cx += SpaceWidth;
                continue;
            }

            if (!assets.TryGetFontGlyph(ch, out var texId, out var glyph))
            {
                cx += SpaceWidth;
                continue;
            }

            DrawPatchDirect(glyph, texId, (cx, logicalPos.Y), originPx, scale, 0, 0, false);
            cx += glyph.Width;
        }
    }

    /// <summary>Queues horizontally centered <c>STCFN</c> DOOM bitmap text within a 320-unit virtual canvas.</summary>
    public void DrawCenteredText(float logicalY, ReadOnlySpan<char> text, Vec2 originPx, Vec2 scale)
    {
        var x = (AppFrameBuffer.DefaultWidth - doomText.MeasureWidth(text)) * 0.5f;
        DrawText((MathF.Max(0f, x), logicalY), text, originPx, scale);
    }

    /// <summary>Queues multiline <c>STCFN</c> bitmap text up to <paramref name="maxChars"/> characters.</summary>
    public void DrawMultilineText(
        Vec2 logicalPos,
        ReadOnlySpan<char> text,
        int maxChars,
        float lineHeight,
        Vec2 originPx,
        Vec2 scale)
    {
        var cx = logicalPos.X;
        var cy = logicalPos.Y;
        var limit = Math.Min(text.Length, maxChars);

        for (var i = 0; i < limit; i++)
        {
            var ch = text[i];

            if (ch == '\n')
            {
                cx = logicalPos.X;
                cy += lineHeight;
                continue;
            }

            if (ch == ' ' || !assets.TryGetFontGlyph(ch, out var texId, out var glyph))
            {
                cx += SpaceWidth;
                continue;
            }

            DrawPatchDirect(glyph, texId, (cx, cy), originPx, scale, 0, 0, false);
            cx += glyph.Width;
        }
    }

    /// <summary>Uploads queued quads/lines and records a native-resolution dynamic rendering pass.</summary>
    public void Flush(int paletteIndex, int gammaLevel, bool clearTarget)
    {
        if (!frameContext.IsFrameActive || (!clearTarget && quadCount == 0 && lineCount == 0))
            return;

        if (!pipelines.IsLoaded)
            pipelines.Load();

        var slot = frameContext.FrameIndex;
        UploadBuffer(quadBuffers, quadCapacities, slot, quadCpu.AsSpan(0, quadCount));
        UploadBuffer(lineBuffers, lineCapacities, slot, lineCpu.AsSpan(0, lineCount));
        RecordPass(slot, paletteIndex, gammaLevel, clearTarget);
    }

    private void RecordPass(int slot, int paletteIndex, int gammaLevel, bool clearTarget)
    {
        frameContext.EnsureColorAttachmentLayout();
        var extent = frameContext.Extent;
        var cmd = frameContext.CommandBuffer;
        var api = vk.Vk;
        var clear = new VkClearValue();
        clear.Color.Float32[3] = 1f;
        var colorAttach = new VkRenderingAttachmentInfo
        {
            ImageView = frameContext.ColorImageView,
            ImageLayout = VkImageLayout.ColorAttachmentOptimal,
            LoadOp = clearTarget ? VkAttachmentLoadOp.Clear : VkAttachmentLoadOp.Load,
            StoreOp = VkAttachmentStoreOp.Store,
            ClearValue = clear,
        };
        var renderInfo = new VkRenderingInfo
        {
            RenderArea = new() { Offset = default, Extent = extent },
            LayerCount = 1,
            ColorAttachmentCount = 1,
            PColorAttachments = &colorAttach,
        };

        api.CmdBeginRendering(cmd, &renderInfo);
        BindViewportAndScissor(api, cmd, extent);

        var h = pipelines.Handles;
        var set = assets.DescriptorSet;
        var pal = Math.Clamp(paletteIndex, 0, (int)AppVulkanPresenter.PaletteSetCount - 1);
        var gam = Math.Clamp(gammaLevel, 0, (int)AppVulkanPresenter.GammaLevelCount - 1);
        var push = new Doom2DPushConstants
        {
            ScreenSize = (Math.Max(1u, extent.Width), Math.Max(1u, extent.Height)),
            PaletteRow = (uint)(pal + gam * (int)AppVulkanPresenter.PaletteSetCount),
            Pad = 0u,
        };
        var stages = VkShaderStageFlags.Vertex | VkShaderStageFlags.Fragment;
        api.CmdBindDescriptorSets(cmd, VkPipelineBindPoint.Graphics, h.Layout2D, 0, 1, &set, 0, null);
        api.CmdPushConstants(cmd, h.Layout2D, stages, 0, (uint)sizeof(Doom2DPushConstants), &push);

        DrawVertexBatch(api, cmd, h.Quad2D, quadBuffers[slot].Buffer, quadCount);
        DrawVertexBatch(api, cmd, h.Line2D, lineBuffers[slot].Buffer, lineCount);

        api.CmdEndRendering(cmd);
        frameContext.MarkRendered();
    }

    private static void DrawVertexBatch(Vk api, VkCommandBuffer cmd, VkPipeline pipeline, VkBuffer buffer, int count)
    {
        if (count <= 0)
            return;

        ulong offset = 0;
        api.CmdBindPipeline(cmd, VkPipelineBindPoint.Graphics, pipeline);
        api.CmdBindVertexBuffers(cmd, 0, 1, &buffer, &offset);
        api.CmdDraw(cmd, (uint)count, 1, 0, 0);
    }

    private static void BindViewportAndScissor(Vk api, VkCommandBuffer cmd, VkExtent2D extent)
    {
        var vp = new VkViewport { X = 0f, Y = extent.Height, Width = extent.Width, Height = -(float)extent.Height, MinDepth = 0f, MaxDepth = 1f };
        var scissor = new VkRect2D { Offset = default, Extent = extent };
        api.CmdSetViewport(cmd, 0, 1, &vp);
        api.CmdSetScissor(cmd, 0, 1, &scissor);
    }

    private void UploadBuffer(VulkanBuffer[] buffers, int[] caps, int slot, ReadOnlySpan<Gpu2DVertex> data)
    {
        if (data.Length == 0)
            return;

        if (caps[slot] < data.Length)
        {
            if (!buffers[slot].Buffer.IsNull)
                vk.Retire(buffers[slot]);

            var nextCap = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(data.Length, 1024));
            buffers[slot] = vk.CreateBuffer(
                (ulong)(nextCap * sizeof(Gpu2DVertex)),
                VkBufferUsageFlags.VertexBuffer,
                VulkanMemoryUsage.CpuToGpu);
            caps[slot] = nextCap;
        }

        var bytes = MemoryMarshal.AsBytes(data);
        bytes.CopyTo(new Span<byte>((void*)buffers[slot].MappedPointer, bytes.Length));
    }

    private void AddQuad(Vec2 pos, Vec2 size, Vec2 uv0, Vec2 uv1, uint texId, uint flags)
    {
        EnsureCpu(ref quadCpu, quadCount, quadCount + 6);
        var x0 = pos.X;
        var y0 = pos.Y;
        var x1 = pos.X + size.X;
        var y1 = pos.Y + size.Y;

        quadCpu[quadCount++] = new((x0, y0), (uv0.X, uv0.Y), texId, flags);
        quadCpu[quadCount++] = new((x0, y1), (uv0.X, uv1.Y), texId, flags);
        quadCpu[quadCount++] = new((x1, y1), (uv1.X, uv1.Y), texId, flags);
        quadCpu[quadCount++] = new((x0, y0), (uv0.X, uv0.Y), texId, flags);
        quadCpu[quadCount++] = new((x1, y1), (uv1.X, uv1.Y), texId, flags);
        quadCpu[quadCount++] = new((x1, y0), (uv1.X, uv0.Y), texId, flags);
    }

    private static void EnsureCpu(ref Gpu2DVertex[] buf, int count, int required)
    {
        if (required <= buf.Length)
            return;

        var grown = new Gpu2DVertex[BitOperations.RoundUpToPowerOf2((uint)required)];
        buf.AsSpan(0, count).CopyTo(grown);
        buf = grown;
    }
}

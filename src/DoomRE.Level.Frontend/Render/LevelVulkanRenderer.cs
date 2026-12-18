namespace DoomRE;

/// <summary>Native full-resolution widescreen Vulkan 3D renderer sharing <see cref="LevelMap"/> with <see cref="LevelBspRenderer"/>.</summary>
[Level]
public unsafe class LevelVulkanRenderer(
    VulkanFrameContext frameContext,
    LevelVk vk,
    AppUserSettings settings,
    AppWadContent wadContent,
    AppVulkanAssets assets,
    AppModernPipelines pipelines,
    LevelMap map,
    LevelThinkerOrder thinkers,
    LevelVulkanGeometry geometry,
    LevelVulkanSprites sprites,
    LevelVulkanFuzzPass fuzzPass,
    LevelVulkanSceneTarget sceneTarget,
    LevelRenderSnapshot snapshot)
{
    private const float NearPlane = 2f;
    private const float FarPlane = 32768f;
    private const float PixelAspectRatio = 1.2f;
    private const float BaseFocalY = 1.6f;

    private readonly VulkanBuffer[] sectorBuffers = new VulkanBuffer[VulkanGraphicsSession.FramesInFlight];
    private readonly VulkanBuffer[] sidedefBuffers = new VulkanBuffer[VulkanGraphicsSession.FramesInFlight];
    private readonly VkDescriptorSet[] levelSets = new VkDescriptorSet[VulkanGraphicsSession.FramesInFlight];
    private VkDescriptorPool descriptorPool;
    private int gammaLevel;
    private bool initialized;

    /// <summary>Builds static level meshes and allocates per-frame dynamic sector/sidedef GPU storage on <see cref="LevelVk"/>.</summary>
    public void Initialize()
    {
        if (initialized)
            return;

        if (!pipelines.IsLoaded)
            pipelines.Load();

        geometry.Build();
        snapshot.Initialize();
        AllocatePerFrameDescriptors();
        initialized = true;
    }

    /// <summary>Sets the active gamma level applied by the shader palette LUT lookup.</summary>
    public void SetGammaLevel(int level) => gammaLevel = level;

    /// <summary>Renders the full-resolution widescreen 3D player view, Spectre fuzz pass, and weapon psprites.</summary>
    public void RenderPlayerView(WorldPlayerSession player, int playerIndex, int viewBlocks, float interpAlpha, bool allowSubTicYaw)
    {
        if (!frameContext.IsFrameActive || !assets.IsReady || !thinkers.TryGet(player.Data.MobjSlot, out var mobj))
            return;

        if (!initialized)
            Initialize();

        var swapExtent = frameContext.Extent;

        if (swapExtent.Width == 0 || swapExtent.Height == 0)
            return;

        var renderScale = settings.RenderScale;
        var scaled = renderScale != 100;
        var targetExtent = scaled ? LevelVulkanSceneTarget.ComputeScaledExtent(swapExtent, renderScale) : swapExtent;

        var slot = frameContext.FrameIndex;
        var (mobjPos, mobjAngle) = snapshot.LerpMobj(mobj, interpAlpha);
        var viewAngle = allowSubTicYaw ? mobjAngle + (uint)snapshot.SubTicYawOffset : mobjAngle;
        var eye = new Vec3(mobjPos.X, mobjPos.Y, snapshot.LerpPlayerViewZ(playerIndex, interpAlpha));
        var angleRad = viewAngle * (float)(2.0 * Math.PI / 4294967296.0);

        var (vpRect, focalX, focalY, weaponScale) = ComputeViewport(targetExtent, viewBlocks);
        var (nativeVpRect, _, _, nativeWeaponScale) = scaled ? ComputeViewport(swapExtent, viewBlocks) : (vpRect, focalX, focalY, weaponScale);
        var viewProj = BuildViewProjection(eye, angleRad, focalX, focalY);

        MarkVisibleLinesMapped(eye, angleRad, focalX);
        UploadDynamicMapState(slot, interpAlpha);
        sprites.BuildAndUpload(slot, mobj.Slot, playerIndex, eye, angleRad, interpAlpha, player, vpRect, weaponScale);

        var paletteIdx = LevelHudOverlay.ComputePaletteIndex(player);
        var palRow = (uint)(Math.Clamp(paletteIdx, 0, 13) + Math.Clamp(gammaLevel, 0, 4) * 14);
        var cmd = frameContext.CommandBuffer;
        var (colorImage, colorView, depthView) = sceneTarget.AcquireAttachments(cmd, targetExtent, scaled);

        RecordWorldPass(slot, colorView, depthView, targetExtent, vpRect, viewProj, eye, angleRad, focalX, focalY, player, palRow);
        fuzzPass.Draw(slot, colorImage, colorView, depthView, targetExtent, vpRect, viewProj);

        if (scaled)
            sceneTarget.BlitToSwapchain(cmd, swapExtent, renderScale);
        else frameContext.MarkRendered();

        sprites.QueueWeaponPsprites(player, playerIndex, map.Sectors[mobj.Sector], interpAlpha, nativeVpRect, nativeWeaponScale);
    }

    /// <summary>Computes the physical 3D viewport box and Hor+ projection parameters for <paramref name="viewBlocks"/>.</summary>
    public (Box2 VpRect, float FocalX, float FocalY, Vec2 WeaponScale) ComputeViewport(VkExtent2D extent, int viewBlocks)
    {
        var w = (float)Math.Max(1u, extent.Width);
        var h = (float)Math.Max(1u, extent.Height);
        var clamped = Math.Clamp(viewBlocks, AppUserSettings.MinScreenBlocks, AppUserSettings.MaxScreenBlocks);
        var fullAspect = w / h;
        var focalX = BaseFocalY / (PixelAspectRatio * fullAspect);

        if (clamped >= 10)
        {
            var logH = clamped == 11 ? 200f : 200f - LevelBspRenderer.StatusBarHeight;
            var vpH = h * (logH / 200f);
            var focalY = BaseFocalY * (200f / logH);
            var sy = h / 200f;
            return (new(Vec2.Zero, (w, vpH)), focalX, focalY, (sy / PixelAspectRatio, sy));
        }

        var frac = clamped / 10f;
        var availH = h * ((200f - LevelBspRenderer.StatusBarHeight) / 200f);
        var boxW = w * frac;
        var boxH = availH * frac;
        var bx = (w - boxW) * 0.5f;
        var by = (availH - boxH) * 0.5f;
        var subFocalY = BaseFocalY * (200f / (200f - LevelBspRenderer.StatusBarHeight));
        var subScaleY = boxH / (200f - LevelBspRenderer.StatusBarHeight);
        return (new((bx, by), (bx + boxW, by + boxH)), focalX, subFocalY, (subScaleY / PixelAspectRatio, subScaleY));
    }

    private void RecordWorldPass(
        int slot,
        VkImageView colorView,
        VkImageView depthView,
        VkExtent2D extent,
        Box2 vpRect,
        Mat4 viewProj,
        Vec3 eye,
        float angleRad,
        float focalX,
        float focalY,
        WorldPlayerSession player,
        uint palRow)
    {
        var cmd = frameContext.CommandBuffer;
        var api = vk.Vk;

        var clearColor = new VkClearValue();
        clearColor.Color.Float32[3] = 1f;
        var clearDepth = new VkClearValue { DepthStencil = new() { Depth = 1f, Stencil = 0 } };
        var colorAttach = new VkRenderingAttachmentInfo
        {
            ImageView = colorView,
            ImageLayout = VkImageLayout.ColorAttachmentOptimal,
            LoadOp = VkAttachmentLoadOp.Clear,
            StoreOp = VkAttachmentStoreOp.Store,
            ClearValue = clearColor,
        };
        var depthAttach = new VkRenderingAttachmentInfo
        {
            ImageView = depthView,
            ImageLayout = VkImageLayout.DepthAttachmentOptimal,
            LoadOp = VkAttachmentLoadOp.Clear,
            StoreOp = VkAttachmentStoreOp.Store,
            ClearValue = clearDepth,
        };
        var renderInfo = new VkRenderingInfo
        {
            RenderArea = new() { Offset = default, Extent = extent },
            LayerCount = 1,
            ColorAttachmentCount = 1,
            PColorAttachments = &colorAttach,
            PDepthAttachment = &depthAttach,
        };

        api.CmdBeginRendering(cmd, &renderInfo);
        LevelVulkanSceneTarget.BindViewportAndScissor(api, cmd, extent, vpRect);
        DrawWorldAndSprites(api, cmd, slot, extent, viewProj, eye, angleRad, focalX, focalY, player, palRow);
        api.CmdEndRendering(cmd);
    }

    private void DrawWorldAndSprites(
        Vk api,
        VkCommandBuffer cmd,
        int slot,
        VkExtent2D extent,
        Mat4 viewProj,
        Vec3 eye,
        float angleRad,
        float focalX,
        float focalY,
        WorldPlayerSession player,
        uint palRow)
    {
        var h = pipelines.Handles;
        var stages = VkShaderStageFlags.Vertex | VkShaderStageFlags.Fragment;
        var sets = stackalloc VkDescriptorSet[2];
        sets[0] = assets.DescriptorSet;
        sets[1] = levelSets[slot];

        var worldPush = new DoomWorldPushConstants
        {
            ViewProj = viewProj,
            CamPosAndAngle = (eye.X, eye.Y, eye.Z, angleRad),
            ProjParams = (focalX, focalY, extent.Width, extent.Height),
            RenderParams = (palRow, (uint)player.Data.View.FixedColormap, (uint)player.Data.View.ExtraLight, (uint)map.SkyTextureIndex),
            ExtraParams = ((uint)Math.Max(0, map.SkyFlatIndex), assets.FlatBaseId, (uint)wadContent.Textures.TextureCount, 0u),
        };
        api.CmdBindDescriptorSets(cmd, VkPipelineBindPoint.Graphics, h.WorldLayout, 0, 2, sets, 0, null);
        api.CmdPushConstants(cmd, h.WorldLayout, stages, 0, (uint)sizeof(DoomWorldPushConstants), &worldPush);

        DrawVertexBuffer(api, cmd, h.WorldOpaque, geometry.OpaqueBuffer.Buffer, geometry.OpaqueVertexCount);
        DrawVertexBuffer(api, cmd, h.WorldMasked, geometry.MaskedBuffer.Buffer, geometry.MaskedVertexCount);

        if (sprites.OpaqueVertexCount <= 0)
            return;

        var assetSet = assets.DescriptorSet;
        var sprPush = new DoomSpritePushConstants
        {
            ViewProj = viewProj,
            RenderParams = (palRow, (uint)player.Data.View.FixedColormap, (uint)player.Data.View.ExtraLight, 0u),
        };
        api.CmdBindDescriptorSets(cmd, VkPipelineBindPoint.Graphics, h.SpriteLayout, 0, 1, &assetSet, 0, null);
        api.CmdPushConstants(cmd, h.SpriteLayout, stages, 0, (uint)sizeof(DoomSpritePushConstants), &sprPush);
        DrawVertexBuffer(api, cmd, h.Sprite, sprites.GetOpaqueBuffer(slot), sprites.OpaqueVertexCount);
    }

    private void UploadDynamicMapState(int slot, float alpha)
    {
        var secDst = new Span<GpuSectorState>((void*)sectorBuffers[slot].MappedPointer, map.Sectors.Length);

        for (var i = 0; i < map.Sectors.Length; i++)
        {
            var m = map.Sectors[i].Metrics;
            var flags = (m.FloorPic == map.SkyFlatIndex ? GpuSectorState.FlagFloorSky : 0u)
                | (m.CeilingPic == map.SkyFlatIndex ? GpuSectorState.FlagCeilSky : 0u);
            secDst[i] = new()
            {
                FloorZ = snapshot.LerpFloorZ(i, alpha),
                CeilZ = snapshot.LerpCeilZ(i, alpha),
                FloorFlatId = (uint)map.FlatTranslation[m.FloorPic],
                CeilFlatId = (uint)map.FlatTranslation[m.CeilingPic],
                LightLevel = m.LightLevel,
                Flags = flags,
            };
        }

        var sideDst = new Span<GpuSidedefState>((void*)sidedefBuffers[slot].MappedPointer, map.Sidedefs.Length);

        for (var i = 0; i < map.Sidedefs.Length; i++)
        {
            ref readonly var s = ref map.Sidedefs[i];
            sideDst[i] = new()
            {
                TopTex = (uint)map.TextureTranslation[s.TopTexture],
                MidTex = (uint)map.TextureTranslation[s.MidTexture],
                BotTex = (uint)map.TextureTranslation[s.BottomTexture],
                ScrollX = snapshot.LerpScrollX(i, alpha),
            };
        }
    }

    private void MarkVisibleLinesMapped(Vec3 eye, float angleRad, float focalX)
    {
        var fwd = new Vec2(MathF.Cos(angleRad), MathF.Sin(angleRad));
        var right = new Vec2(fwd.Y, -fwd.X);
        var maxTan = 1.05f / MathF.Max(0.2f, focalX);

        for (var i = 0; i < map.Linedefs.Length; i++)
        {
            ref var line = ref map.Linedefs[i];

            if ((line.Flags & DoomLineFlags.Mapped) != 0)
                continue;

            var v1 = map.Vertexes[line.Geo.V1];
            var v2 = map.Vertexes[line.Geo.V2];
            var mx = (v1.X + v2.X) * (0.5f / Fixed16.FracUnit) - eye.X;
            var my = (v1.Y + v2.Y) * (0.5f / Fixed16.FracUnit) - eye.Y;
            var depth = mx * fwd.X + my * fwd.Y;

            if (depth <= 0f || depth > 2048f)
                continue;

            var lat = MathF.Abs(mx * right.X + my * right.Y);

            if (lat <= depth * maxTan + 96f)
                line.Flags |= DoomLineFlags.Mapped;
        }
    }

    private void AllocatePerFrameDescriptors()
    {
        var count = (uint)levelSets.Length;
        var poolSize = new VkDescriptorPoolSize { Type = VkDescriptorType.StorageBuffer, DescriptorCount = count * 2u };
        var poolInfo = new VkDescriptorPoolCreateInfo { MaxSets = count, PoolSizeCount = 1, PPoolSizes = &poolSize };
        descriptorPool = vk.CreateDescriptorPool(in poolInfo);

        var secBytes = (ulong)Math.Max(1, map.Sectors.Length) * (ulong)sizeof(GpuSectorState);
        var sideBytes = (ulong)Math.Max(1, map.Sidedefs.Length) * (ulong)sizeof(GpuSidedefState);
        var layout = pipelines.Handles.LevelSetLayout;
        var writes = stackalloc VkWriteDescriptorSet[2];

        for (var i = 0; i < levelSets.Length; i++)
        {
            sectorBuffers[i] = vk.CreateBuffer(secBytes, VkBufferUsageFlags.StorageBuffer, VulkanMemoryUsage.CpuToGpu);
            sidedefBuffers[i] = vk.CreateBuffer(sideBytes, VkBufferUsageFlags.StorageBuffer, VulkanMemoryUsage.CpuToGpu);

            var alloc = new VkDescriptorSetAllocateInfo { DescriptorPool = descriptorPool, DescriptorSetCount = 1, PSetLayouts = &layout };
            VkDescriptorSet set = default;
            vk.Vk.AllocateDescriptorSets(vk.Device, &alloc, &set).EnsureSuccess("vkAllocateDescriptorSets");
            levelSets[i] = set;

            var secInfo = new VkDescriptorBufferInfo { Buffer = sectorBuffers[i].Buffer, Offset = 0, Range = sectorBuffers[i].Size };
            var sideInfo = new VkDescriptorBufferInfo { Buffer = sidedefBuffers[i].Buffer, Offset = 0, Range = sidedefBuffers[i].Size };
            writes[0] = new() { DstSet = set, DstBinding = 0, DescriptorCount = 1, DescriptorType = VkDescriptorType.StorageBuffer, PBufferInfo = &secInfo };
            writes[1] = new() { DstSet = set, DstBinding = 1, DescriptorCount = 1, DescriptorType = VkDescriptorType.StorageBuffer, PBufferInfo = &sideInfo };
            vk.Vk.UpdateDescriptorSets(vk.Device, 2, writes, 0, null);
        }
    }

    private static Mat4 BuildViewProjection(Vec3 eye, float angleRad, float focalX, float focalY)
    {
        var cos = MathF.Cos(angleRad);
        var sin = MathF.Sin(angleRad);
        var a = FarPlane / (FarPlane - NearPlane);
        var b = -(FarPlane * NearPlane) / (FarPlane - NearPlane);
        var dotR = eye.X * sin - eye.Y * cos;
        var dotF = eye.X * cos + eye.Y * sin;

        var row0 = new Vec4(focalX * sin, -focalX * cos, 0f, -focalX * dotR);
        var row1 = new Vec4(0f, 0f, focalY, -focalY * eye.Z);
        var row2 = new Vec4(a * cos, a * sin, 0f, -a * dotF + b);
        var row3 = new Vec4(cos, sin, 0f, -dotF);
        return Mat4.CreateRows(row0, row1, row2, row3);
    }

    private static void DrawVertexBuffer(Vk api, VkCommandBuffer cmd, VkPipeline pipeline, VkBuffer buffer, int count)
    {
        if (count <= 0 || buffer.IsNull)
            return;

        ulong offset = 0;
        api.CmdBindPipeline(cmd, VkPipelineBindPoint.Graphics, pipeline);
        api.CmdBindVertexBuffers(cmd, 0, 1, &buffer, &offset);
        api.CmdDraw(cmd, (uint)count, 1, 0, 0);
    }
}

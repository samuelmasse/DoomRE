struct GpuTexInfo
{
    uint offset;
    uint width;
    uint height;
    uint flags;
};

struct GpuSectorState
{
    float floorZ;
    float ceilZ;
    uint floorFlatId;
    uint ceilFlatId;
    float lightLevel;
    uint flags;
    uint pad0;
    uint pad1;
};

struct GpuSidedefState
{
    uint topTex;
    uint midTex;
    uint botTex;
    float scrollX;
};

[[vk::binding(0, 0)]] StructuredBuffer<uint> texelPool;
[[vk::binding(1, 0)]] StructuredBuffer<GpuTexInfo> texTable;
[[vk::binding(2, 0)]] StructuredBuffer<uint> colormapData;
[[vk::binding(3, 0)]] StructuredBuffer<uint> paletteData;

[[vk::binding(0, 1)]] StructuredBuffer<GpuSectorState> sectors;
[[vk::binding(1, 1)]] StructuredBuffer<GpuSidedefState> sidedefs;

struct PushConstants
{
    column_major float4x4 viewProj;
    float4 camPosAndAngle;
    float4 projParams;
    uint4 renderParams;
    uint4 extraParams;
};

[[vk::push_constant]]
PushConstants pc;

struct VsIn
{
    [[vk::location(0)]] float2 worldXY : POSITION;
    [[vk::location(1)]] float2 texCoord : TEXCOORD0;
    [[vk::location(2)]] int2 sectorIds : TEXCOORD1;
    [[vk::location(3)]] uint2 sideAndKind : TEXCOORD2;
};

struct VsOut
{
    float4 position : SV_Position;
    float3 worldPos : TEXCOORD0;
    float2 uv : TEXCOORD1;
    float3 clipXYW : TEXCOORD2;
    nointerpolation uint texId : TEXCOORD3;
    nointerpolation uint modeFlags : TEXCOORD4;
    nointerpolation float lightLevel : TEXCOORD5;
    nointerpolation float bleedPlaneZ : TEXCOORD6;
};

uint readColormapByte(uint row, uint index)
{
    uint linearIdx = row * 256u + (index & 255u);
    uint word = colormapData[linearIdx >> 2u];
    return (word >> ((linearIdx & 3u) * 8u)) & 255u;
}

float4 readPaletteColor(uint paletteRow, uint index)
{
    uint packed = paletteData[paletteRow * 256u + (index & 255u)];
    return float4(
        float(packed & 255u) / 255.0,
        float((packed >> 8u) & 255u) / 255.0,
        float((packed >> 16u) & 255u) / 255.0,
        1.0);
}

uint readTexel(GpuTexInfo info, int tx, int ty)
{
    uint idx = (info.flags & 1u) != 0u
        ? info.offset + uint(tx) * info.height + uint(ty)
        : info.offset + uint(ty) * info.width + uint(tx);
    uint word = texelPool[idx >> 1u];
    return (idx & 1u) != 0u ? (word >> 16u) : (word & 65535u);
}

int wrapCoord(int value, int size)
{
    int m = value % size;
    return m < 0 ? m + size : m;
}

[shader("vertex")]
VsOut vertexMain(VsIn input)
{
    VsOut output;
    uint kind = input.sideAndKind.y & 15u;
    bool isTop = (input.sideAndKind.y & 16u) != 0u;
    bool dontPegTop = (input.sideAndKind.y & 32u) != 0u;
    bool dontPegBottom = (input.sideAndKind.y & 64u) != 0u;
    uint contrast = (input.sideAndKind.y >> 8u) & 3u;

    GpuSectorState front = sectors[input.sectorIds.x];
    GpuSectorState back = input.sectorIds.y >= 0 ? sectors[input.sectorIds.y] : front;

    float z = front.floorZ;
    float u = input.texCoord.x;
    float v = 0.0;
    uint texId = 0u;
    uint mode = 0u;
    float bleedZ = front.floorZ;
    bool degenerate = false;

    float light = front.lightLevel;
    if (contrast == 1u)
        light -= 16.0;
    else if (contrast == 2u)
        light += 16.0;

    if (kind == 0u)
    {
        z = front.floorZ;
        if ((front.flags & 1u) != 0u)
        {
            texId = pc.renderParams.w;
            mode = 2u;
        }
        else
        {
            texId = pc.extraParams.y + front.floorFlatId;
            mode = 1u;
        }
    }
    else if (kind == 1u)
    {
        z = front.ceilZ;
        if ((front.flags & 2u) != 0u)
        {
            texId = pc.renderParams.w;
            mode = 2u;
        }
        else
        {
            texId = pc.extraParams.y + front.ceilFlatId;
            mode = 1u;
        }
    }
    else
    {
        GpuSidedefState side = sidedefs[input.sideAndKind.x];
        u = input.texCoord.x + side.scrollX;
        float yOfs = input.texCoord.y;

        if (kind == 2u)
        {
            texId = side.midTex;
            float topZ = front.ceilZ;
            float botZ = front.floorZ;
            if (topZ <= botZ || texId == 0u)
                degenerate = true;
            else
            {
                z = isTop ? topZ : botZ;
                float texH = float(texTable[texId].height);
                float anchor = dontPegBottom ? (botZ + texH) : topZ;
                v = (anchor - z) + yOfs;
            }
        }
        else if (kind == 3u)
        {
            bool bothSky = ((front.flags & 2u) != 0u) && ((back.flags & 2u) != 0u);
            if (bothSky || front.ceilZ <= back.ceilZ)
                degenerate = true;
            else
            {
                z = isTop ? front.ceilZ : back.ceilZ;
                texId = side.topTex;
                if (texId == 0u)
                {
                    if ((front.flags & 2u) != 0u)
                    {
                        texId = pc.renderParams.w;
                        mode = 2u;
                    }
                    else
                    {
                        texId = pc.extraParams.y + front.ceilFlatId;
                        bleedZ = front.ceilZ;
                        mode = 4u;
                    }
                }
                else
                {
                    float texH = float(texTable[texId].height);
                    float anchor = dontPegTop ? front.ceilZ : (back.ceilZ + texH);
                    v = (anchor - z) + yOfs;
                }
            }
        }
        else if (kind == 4u)
        {
            if (back.floorZ <= front.floorZ)
                degenerate = true;
            else
            {
                z = isTop ? back.floorZ : front.floorZ;
                texId = side.botTex;
                if (texId == 0u)
                {
                    texId = pc.extraParams.y + front.floorFlatId;
                    bleedZ = front.floorZ;
                    mode = 4u;
                }
                else
                {
                    float anchor = dontPegBottom ? front.ceilZ : back.floorZ;
                    v = (anchor - z) + yOfs;
                }
            }
        }
        else if (kind == 5u)
        {
            texId = side.midTex;
            float openTop = min(front.ceilZ, back.ceilZ);
            float openBot = max(front.floorZ, back.floorZ);
            if (openTop <= openBot || texId == 0u)
                degenerate = true;
            else
            {
                float texH = float(texTable[texId].height);
                float texTop = dontPegBottom ? (openBot + texH + yOfs) : (openTop + yOfs);
                float texBot = texTop - texH;
                float topZ = min(openTop, texTop);
                float botZ = max(openBot, texBot);
                if (topZ <= botZ)
                    degenerate = true;
                else
                {
                    z = isTop ? topZ : botZ;
                    v = texTop - z;
                    mode = 3u;
                }
            }
        }
        else if (kind == 6u)
        {
            bool bothSky = ((front.flags & 2u) != 0u) && ((back.flags & 2u) != 0u);
            if (!bothSky || front.ceilZ <= back.ceilZ)
                degenerate = true;
            else
            {
                z = isTop ? front.ceilZ : back.ceilZ;
                texId = pc.renderParams.w;
                mode = 2u;
            }
        }
    }

    if (degenerate)
    {
        output.position = float4(2.0, 2.0, 2.0, 1.0);
        output.worldPos = float3(0.0, 0.0, 0.0);
        output.uv = float2(0.0, 0.0);
        output.clipXYW = float3(0.0, 0.0, 1.0);
        output.texId = 0u;
        output.modeFlags = 0u;
        output.lightLevel = 0.0;
        output.bleedPlaneZ = 0.0;
        return output;
    }

    float3 wp = float3(input.worldXY.x, input.worldXY.y, z);
    float4 clip = mul(pc.viewProj, float4(wp, 1.0));
    output.position = clip;
    output.worldPos = wp;
    output.uv = float2(u, v);
    output.clipXYW = float3(clip.x, clip.y, clip.w);
    output.texId = texId;
    output.modeFlags = mode;
    output.lightLevel = light;
    output.bleedPlaneZ = bleedZ;
    return output;
}

uint computeColormapRow(float lightLevel, float viewDepth)
{
    uint fixedMap = pc.renderParams.y;
    if (fixedMap != 0u)
        return fixedMap;

    int band = clamp(int(floor(lightLevel / 16.0)) + int(pc.renderParams.z), 0, 15);
    int startMap = (15 - band) * 4;
    float depth = max(viewDepth, 16.0);
    int scaleIdx = min(int(floor(2560.0 / depth)), 47);
    int cmap = clamp(startMap - (scaleIdx >> 1), 0, 31);
    return uint(cmap);
}

[shader("fragment")]
float4 fragmentMain(VsOut input) : SV_Target
{
    uint mode = input.modeFlags;
    uint paletteRow = pc.renderParams.x;

    if (mode == 2u)
    {
        GpuTexInfo skyInfo = texTable[input.texId];
        float invW = 1.0 / max(abs(input.clipXYW.z), 0.0001);
        float2 ndc = input.clipXYW.xy * invW;
        float rayAngle = pc.camPosAndAngle.w - atan2(ndc.x, pc.projParams.x);
        float skyU = (rayAngle / 6.28318530718) * 1024.0;
        float skyV = 100.0 - ndc.y * (160.0 / pc.projParams.y);
        int sx = wrapCoord(int(floor(skyU)), int(skyInfo.width));
        int sy = wrapCoord(int(floor(skyV)), int(skyInfo.height));
        uint skyTexel = readTexel(skyInfo, sx, sy);
        return readPaletteColor(paletteRow, skyTexel & 255u);
    }

    GpuTexInfo info = texTable[input.texId];
    int tx = 0;
    int ty = 0;

    if (mode == 1u)
    {
        tx = int(floor(input.worldPos.x)) & 63;
        ty = int(floor(-input.worldPos.y)) & 63;
    }
    else if (mode == 4u)
    {
        float dz = input.worldPos.z - pc.camPosAndAngle.z;
        float2 sampleXY = input.worldPos.xy;
        if (abs(dz) > 0.001)
        {
            float t = (input.bleedPlaneZ - pc.camPosAndAngle.z) / dz;
            if (t > 0.0 && t < 64.0)
                sampleXY = pc.camPosAndAngle.xy + (input.worldPos.xy - pc.camPosAndAngle.xy) * t;
        }
        tx = int(floor(sampleXY.x)) & 63;
        ty = int(floor(-sampleXY.y)) & 63;
    }
    else if (mode == 3u)
    {
        tx = wrapCoord(int(floor(input.uv.x)), int(info.width));
        ty = int(floor(input.uv.y));
        if (ty < 0 || ty >= int(info.height))
            discard;
    }
    else
    {
        tx = wrapCoord(int(floor(input.uv.x)), int(info.width));
        ty = wrapCoord(int(floor(input.uv.y)), int(info.height));
    }

    uint texel = readTexel(info, tx, ty);
    if ((texel >> 8u) == 0u)
        discard;

    uint cmapRow = computeColormapRow(input.lightLevel, input.clipXYW.z);
    uint litIndex = readColormapByte(cmapRow, texel & 255u);
    return readPaletteColor(paletteRow, litIndex);
}

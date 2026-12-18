struct GpuTexInfo
{
    uint offset;
    uint width;
    uint height;
    uint flags;
};

[[vk::binding(0, 0)]] StructuredBuffer<uint> texelPool;
[[vk::binding(1, 0)]] StructuredBuffer<GpuTexInfo> texTable;
[[vk::binding(2, 0)]] StructuredBuffer<uint> colormapData;
[[vk::binding(3, 0)]] StructuredBuffer<uint> paletteData;

struct PushConstants
{
    column_major float4x4 viewProj;
    uint4 renderParams;
};

[[vk::push_constant]]
PushConstants pc;

struct VsIn
{
    [[vk::location(0)]] float3 worldPos : POSITION;
    [[vk::location(1)]] float2 texCoord : TEXCOORD0;
    [[vk::location(2)]] uint texId : TEXCOORD1;
    [[vk::location(3)]] uint lightAndFlags : TEXCOORD2;
};

struct VsOut
{
    float4 position : SV_Position;
    float2 uv : TEXCOORD0;
    float viewDepth : TEXCOORD1;
    nointerpolation uint texId : TEXCOORD2;
    nointerpolation uint lightAndFlags : TEXCOORD3;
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
    uint idx = info.offset + uint(ty) * info.width + uint(tx);
    uint word = texelPool[idx >> 1u];
    return (idx & 1u) != 0u ? (word >> 16u) : (word & 65535u);
}

[shader("vertex")]
VsOut vertexMain(VsIn input)
{
    VsOut output;
    float4 clip = mul(pc.viewProj, float4(input.worldPos, 1.0));
    output.position = clip;
    output.uv = input.texCoord;
    output.viewDepth = clip.w;
    output.texId = input.texId;
    output.lightAndFlags = input.lightAndFlags;
    return output;
}

[shader("fragment")]
float4 fragmentMain(VsOut input) : SV_Target
{
    GpuTexInfo info = texTable[input.texId];
    int tx = int(floor(input.uv.x));
    int ty = int(floor(input.uv.y));
    if (tx < 0 || tx >= int(info.width) || ty < 0 || ty >= int(info.height))
        discard;

    uint texel = readTexel(info, tx, ty);
    if ((texel >> 8u) == 0u)
        discard;

    uint colorIdx = texel & 255u;
    uint transSlot = (input.lightAndFlags >> 9u) & 3u;
    if (transSlot != 0u)
        colorIdx = readColormapByte(34u + transSlot, colorIdx);

    uint cmapRow = 0u;
    uint fixedMap = pc.renderParams.y;
    if (fixedMap != 0u)
        cmapRow = fixedMap;
    else if ((input.lightAndFlags & 256u) == 0u)
    {
        float lightLevel = float(input.lightAndFlags & 255u);
        int band = clamp(int(floor(lightLevel / 16.0)) + int(pc.renderParams.z), 0, 15);
        int startMap = (15 - band) * 4;
        float depth = max(input.viewDepth, 16.0);
        int scaleIdx = min(int(floor(2560.0 / depth)), 47);
        cmapRow = uint(clamp(startMap - (scaleIdx >> 1), 0, 31));
    }

    uint litIndex = readColormapByte(cmapRow, colorIdx);
    return readPaletteColor(pc.renderParams.x, litIndex);
}

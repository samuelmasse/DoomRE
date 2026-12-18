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
    float2 screenSize;
    uint paletteRow;
    uint pad;
};

[[vk::push_constant]]
PushConstants pc;

struct VsIn
{
    [[vk::location(0)]] float2 posPx : POSITION;
    [[vk::location(1)]] float2 texCoord : TEXCOORD0;
    [[vk::location(2)]] uint texId : TEXCOORD1;
    [[vk::location(3)]] uint packedFlags : TEXCOORD2;
};

struct VsOut
{
    float4 position : SV_Position;
    float2 uv : TEXCOORD0;
    nointerpolation uint texId : TEXCOORD1;
    nointerpolation uint packedFlags : TEXCOORD2;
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
    float2 ndc = float2(
        (input.posPx.x / pc.screenSize.x) * 2.0 - 1.0,
        1.0 - (input.posPx.y / pc.screenSize.y) * 2.0);
    output.position = float4(ndc, 0.0, 1.0);
    output.uv = input.texCoord;
    output.texId = input.texId;
    output.packedFlags = input.packedFlags;
    return output;
}

[shader("fragment")]
float4 fragmentMain(VsOut input) : SV_Target
{
    uint cmapRow = input.packedFlags & 255u;
    uint solidIdx = (input.packedFlags >> 8u) & 255u;
    bool tiled = (input.packedFlags & 65536u) != 0u;
    uint transSlot = (input.packedFlags >> 17u) & 3u;

    if (input.texId == 0xFFFFFFFFu)
    {
        uint colorIdx = cmapRow > 0u ? readColormapByte(cmapRow, solidIdx) : solidIdx;
        return readPaletteColor(pc.paletteRow, colorIdx);
    }

    GpuTexInfo info = texTable[input.texId];
    int tx = tiled ? wrapCoord(int(floor(input.uv.x)), int(info.width)) : int(floor(input.uv.x));
    int ty = tiled ? wrapCoord(int(floor(input.uv.y)), int(info.height)) : int(floor(input.uv.y));
    if (!tiled && (tx < 0 || tx >= int(info.width) || ty < 0 || ty >= int(info.height)))
        discard;

    uint texel = readTexel(info, tx, ty);
    if ((texel >> 8u) == 0u)
        discard;

    uint colorIdx = texel & 255u;
    if (transSlot != 0u)
        colorIdx = readColormapByte(34u + transSlot, colorIdx);

    if (cmapRow > 0u)
        colorIdx = readColormapByte(cmapRow, colorIdx);

    return readPaletteColor(pc.paletteRow, colorIdx);
}

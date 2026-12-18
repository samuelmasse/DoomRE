struct GpuTexInfo
{
    uint offset;
    uint width;
    uint height;
    uint flags;
};

[[vk::binding(0, 0)]] StructuredBuffer<uint> texelPool;
[[vk::binding(1, 0)]] StructuredBuffer<GpuTexInfo> texTable;
[[vk::binding(0, 1)]] Texture2D<float4> sceneCopy;

struct PushConstants
{
    column_major float4x4 viewProj;
    float4 screenAndFuzz;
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
    nointerpolation uint texId : TEXCOORD1;
};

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
    if ((input.lightAndFlags & 2048u) != 0u)
        output.position = float4(input.worldPos.xy, 0.0, 1.0);
    else
        output.position = mul(pc.viewProj, float4(input.worldPos, 1.0));

    output.uv = input.texCoord;
    output.texId = input.texId;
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

    float cellSize = max(1.0, pc.screenAndFuzz.y / 200.0);
    int2 cell = int2(floor(input.position.xy / cellSize));
    uint h = uint(cell.x) * 374761393u + uint(cell.y) * 668265263u + uint(pc.screenAndFuzz.z) * 1442695041u;
    h = (h ^ (h >> 13u)) * 1274126177u;
    int dir = ((h >> 16u) & 1u) != 0u ? 1 : -1;
    int offsetPx = int(round(cellSize)) * dir;

    int2 maxPx = int2(int(pc.screenAndFuzz.x) - 1, int(pc.screenAndFuzz.y) - 1);
    int2 samplePx = clamp(int2(input.position.xy) + int2(0, offsetPx), int2(0, 0), maxPx);
    float4 bg = sceneCopy.Load(int3(samplePx, 0));
    return float4(bg.rgb * 0.45, 1.0);
}

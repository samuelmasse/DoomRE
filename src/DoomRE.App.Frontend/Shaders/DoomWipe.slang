[[vk::binding(0, 0)]] Texture2D<float4> startFrame;
[[vk::binding(1, 0)]] StructuredBuffer<float> columnDrops;

struct PushConstants
{
    float2 screenSize;
    uint columnCount;
    uint pad;
};

[[vk::push_constant]]
PushConstants pc;

struct VsOut
{
    float4 position : SV_Position;
    float2 uv : TEXCOORD0;
};

[shader("vertex")]
VsOut vertexMain(uint vertexId : SV_VertexID)
{
    float2 uv = float2((vertexId & 1u) << 1, vertexId & 2u);
    VsOut output;
    output.position = float4(uv * 2.0 - 1.0, 0.0, 1.0);
    output.uv = uv;
    return output;
}

[shader("fragment")]
float4 fragmentMain(VsOut input) : SV_Target
{
    uint col = min(uint(input.uv.x * float(pc.columnCount)), pc.columnCount - 1u);
    float drop = columnDrops[col];
    if (input.uv.y < drop)
        discard;

    float srcV = input.uv.y - drop;
    int2 maxPx = int2(int(pc.screenSize.x) - 1, int(pc.screenSize.y) - 1);
    int2 samplePx = clamp(int2(floor(float2(input.uv.x * pc.screenSize.x, srcV * pc.screenSize.y))), int2(0, 0), maxPx);
    return startFrame.Load(int3(samplePx, 0));
}

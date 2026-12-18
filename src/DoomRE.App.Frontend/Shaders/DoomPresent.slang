[[vk::binding(0, 0)]]
Texture2D<float4> indexBuffer;

[[vk::binding(1, 0)]]
Texture2D<float4> paletteTable;

struct PresentPush
{
    float4 destRect;
    uint2 fbSize;
    uint paletteRow;
    uint pad;
};

[[vk::push_constant]]
ConstantBuffer<PresentPush> push;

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
    float2 uv = input.uv;
    if (uv.x < push.destRect.x || uv.y < push.destRect.y || uv.x >= push.destRect.z || uv.y >= push.destRect.w)
        return float4(0.0, 0.0, 0.0, 1.0);

    float2 localUv = (uv - push.destRect.xy) / (push.destRect.zw - push.destRect.xy);
    uint2 texel = min(uint2(localUv * float2(push.fbSize)), push.fbSize - uint2(1u, 1u));
    float raw = indexBuffer.Load(int3(int2(texel), 0)).r;
    int paletteIndex = int(raw * 255.0 + 0.5);
    return paletteTable.Load(int3(paletteIndex, int(push.paletteRow), 0));
}

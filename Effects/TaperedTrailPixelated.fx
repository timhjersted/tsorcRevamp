#include "PixelShaderCommon.fxh"

// A flowing energy ribbon that narrows to a point at both ends, drawn on a vertex strip.
matrix WorldViewProjection;
texture noiseTexture;
sampler textureSampler = sampler_state
{
    Texture = (noiseTexture);
    AddressU = wrap;
    AddressV = wrap;
};

float time;
float3 ribbonColor;
// 1 / the fraction of the ribbon each tip takes up.
float tipScale;
// Noise tiling along the ribbon. Scales with its length, so the streaks don't stretch.
float noiseLength;
// Block filter: xy = blocks along and across the strip, zw = 1 / those.
float4 PixelGrid;

struct VertexShaderInput
{
    float2 TextureCoordinates : TEXCOORD0;
    float4 Position : POSITION0;
    float4 Color : COLOR0;
};

struct VertexShaderOutput
{
    float2 TextureCoordinates : TEXCOORD0;
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
};

VertexShaderOutput MainVS(in VertexShaderInput input)
{
    VertexShaderOutput output;
    output.Position = mul(input.Position, WorldViewProjection);
    output.Color = input.Color;
    output.TextureCoordinates = input.TextureCoordinates;

    return output;
};

float4 MainPS(VertexShaderOutput input) : COLOR0
{
    float2 uv = PixelateShaderUV(input.TextureCoordinates, PixelGrid);

    // 0 at either end, 1 once past the tip. The curve rounds the shoulder so the taper has no corner.
    float tip = saturate(min(uv.x, 1.0 - uv.x) * tipScale);
    float halfWidth = tip * (2.0 - tip);

    // 1 on the center line, 0 at the tapered edge. halfWidth is at most 1, so this is 0 before every quad edge.
    float body = saturate(1.0 - abs(uv.y - 0.5) * 2.0 / halfWidth);
    float intensity = body * body * (0.35 + body * 0.65) * saturate(tip * 2.5);

    float2 samplePoint = float2(uv.x * noiseLength, uv.y * 0.3);
    float flow = tex2D(textureSampler, samplePoint - time * 0.1).r + tex2D(textureSampler, samplePoint + time * 0.1).r;
    // Keeps the noise's darkest spots from punching holes through the ribbon.
    flow = flow * 0.85 + 0.2;

    // Step the glow like a sprite palette. Smooth ramps hide the block grid, however large the blocks are.
    float glow = floor(saturate(flow * intensity * 0.9) * 5.0 + 0.5) * 0.28;

    return float4(ribbonColor * glow, 1);
}


technique TaperedTrail
{
    pass TaperedTrailPass
    {
        VertexShader = compile vs_2_0 MainVS();
        PixelShader = compile ps_2_0 MainPS();
    }
};

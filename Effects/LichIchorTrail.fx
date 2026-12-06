matrix WorldViewProjection;
texture noiseTexture;
sampler textureSampler = sampler_state
{
    Texture = (noiseTexture);
    AddressU = wrap;
    AddressV = wrap;
};

float fadeOut;
float time;
float4 shaderColor;
float4 PixelGrid;

struct VertexInput
{
    float2 TextureCoordinates : TEXCOORD0;
    float4 Position : POSITION0;
    float4 Color : COLOR0;
};

struct VertexOutput
{
    float2 TextureCoordinates : TEXCOORD0;
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
};

VertexOutput MainVS(VertexInput input)
{
    VertexOutput output;
    output.Position = mul(input.Position, WorldViewProjection);
    output.TextureCoordinates = input.TextureCoordinates;
    output.Color = input.Color;
    return output;
}

float4 MainPS(VertexOutput input) : COLOR0
{
    // Preserve the original gold flame math, sampling the entire material on a two-world-pixel ribbon grid.
    float2 coordinates = (floor(input.TextureCoordinates * PixelGrid.xy) + 0.5) * PixelGrid.zw;
    float intensity = pow(1.0 - abs(coordinates.y - 0.5), 6.0) * 2.0;
    intensity *= min(1.0, (1.0 - coordinates.x) / 0.18);
    float2 samplePoint = coordinates * 0.75;
    samplePoint.x = (samplePoint.x + time * 0.40) * 3.0;
    samplePoint.y = samplePoint.y / 2.0 + 0.1;
    float sampleIntensity = 1.0 - tex2D(textureSampler, samplePoint).r;
    float4 noiseColor = sampleIntensity * shaderColor;
    intensity = min(0.4, intensity * intensity);
    return pow(noiseColor, 6.0) * intensity * 20.0 * coordinates.x * coordinates.x * coordinates.x * fadeOut;
}

technique LichIchorTrail
{
    pass FlamePass
    {
        VertexShader = compile vs_2_0 MainVS();
        PixelShader = compile ps_2_0 MainPS();
    }
}

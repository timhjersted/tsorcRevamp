// Wrath of Gold: a filled circle collision field with a molten solar body. The telegraph is a
// separate light-weight technique so the live effect can afford a billowing corona under Reach.
#include "PixelShaderCommon.fxh"
sampler MacroNoise : register(s0);
sampler DetailNoise : register(s1);
float3 OuterColor;
float3 MiddleColor;
float3 CoreColor;
float Opacity;
float2 DrawSize;
float RingRadius;
float Progress;
float PixelBlockSize;

float4 GigasNovaTelegraphPixel(float4 sampleColor : COLOR0, float2 coords : TEXCOORD0) : COLOR0
{
    coords = PixelateShaderUV(coords, DrawSize, PixelBlockSize);
    float2 offset = (coords - 0.5) * DrawSize;
    float radius = length(offset);
    // Move along each ray from the center. The 56px soft core keeps adjacent rays
    // together near the origin, where normalizing the offset would cause a pinwheel.
    float2 ray = offset / (radius + 56.0);
    float2 flow = ray * (1.04 + radius * 0.0016 - Progress * 0.64);
    float veil = tex2D(MacroNoise, flow + 0.5).r;
    float glints = tex2D(DetailNoise, flow * 1.47 + 0.5).r;
    float light = saturate(veil * 1.18 + glints * 0.92 - 0.59);

    // Keep the warning translucent, with a luminous yellow base and white crests.
    // The rim has 16px of padding and fades to zero in 14px.
    float inside = RingRadius - radius;
    float depth = saturate(inside / RingRadius);
    float fill = saturate(inside / 30.0) * (0.34 + depth * 0.12 + light * 0.28);
    float glow = saturate(1.0 - abs(inside) / 14.0);
    float rim = glow * glow * (0.66 + light * 0.23);
    float alpha = (fill + rim) * Opacity;
    float white = saturate(light * light * 1.14 + rim * 0.84);
    float3 gold = lerp(MiddleColor, CoreColor, white);
    float3 emission = gold * (0.36 + white * 0.18);
    return float4(sampleColor.rgb * (gold + emission) * alpha, sampleColor.a * alpha);
}

float4 GigasNovaSunPixel(float4 sampleColor : COLOR0, float2 coords : TEXCOORD0) : COLOR0
{
    coords = PixelateShaderUV(coords, DrawSize, PixelBlockSize);
    float radius = length((coords - 0.5) * DrawSize);

    // The quad grows with the blast. Keep both samples centered so the material
    // expands with it, stretching the finer detail along the radius.
    float2 offset = coords - 0.5;
    float2 flow = offset / (length(offset) + 0.10);
    float macro = tex2D(MacroNoise, flow * 1.05 + 0.5).r;
    float detail = tex2D(DetailNoise, flow * 1.62 + 0.5).r;
    float flame = saturate(macro * 0.68 + detail * 0.95 - 0.08);
    float safeField = saturate((RingRadius - radius) / 12.0) * (0.26 + flame * 0.58);
    float solarReach = RingRadius + (macro - 0.48) * 74.0;
    float solarField = saturate((solarReach - radius) / 13.0) * (0.18 + flame * 0.62);
    float corona = solarField * saturate((radius - RingRadius + 11.0) / 26.0);
    float edge = saturate((8.0 - abs(radius - RingRadius)) / 5.0) * (0.34 + flame * 0.36);
    float hotPockets = safeField * saturate(flame * 1.32 - 0.16);

    float3 color = lerp(OuterColor, MiddleColor, saturate(safeField * 0.70 + flame * 0.30));
    color = lerp(color, CoreColor, hotPockets);
    float alpha = saturate(safeField * 0.68 + corona * 0.38 + edge * 0.28) * Opacity;
    float3 emission = CoreColor * (hotPockets * 0.48 + edge * 0.12) * Opacity;
    return float4(sampleColor.rgb * (color * alpha + emission), sampleColor.a * alpha);
}

// Break up the expanding crown along the same rays. Even at 300px the longest
// tongue extends 100.5px past the field, inside the quad's 114px margin.
float4 GigasNovaCoronaPixel(float4 sampleColor : COLOR0, float2 coords : TEXCOORD0) : COLOR0
{
    coords = PixelateShaderUV(coords, DrawSize, PixelBlockSize);
    float radius = length((coords - 0.5) * DrawSize);
    float2 ray = (coords - 0.5) * DrawSize / (radius + 24.0);
    float2 flow = ray * (0.94 + radius * 0.0021 - Progress * 0.75);
    float macro = tex2D(MacroNoise, flow + 0.5).r;
    float flame = tex2D(DetailNoise, flow * 1.46 + 0.5).r;
    float tongues = saturate(flame * 0.95 + macro * 0.63 - 0.35);
    float reach = RingRadius + 18.0 + tongues * RingRadius * 0.275;
    float crown = saturate((reach - radius) / 10.0)
        * saturate((radius - RingRadius + 18.0) / 14.0);
    float rim = saturate((10.0 - abs(radius - RingRadius)) / 6.0);
    float heat = saturate(tongues * 1.32 - 0.12);
    float3 color = lerp(OuterColor, MiddleColor, heat);
    color = lerp(color, CoreColor, heat * heat * 0.42);
    float alpha = saturate(crown * (0.22 + heat * 0.36) + rim * 0.10) * Opacity;
    float3 emission = CoreColor * crown * heat * 0.11 * Opacity;
    return float4(sampleColor.rgb * (color * alpha + emission), sampleColor.a * alpha);
}

technique GigasNovaTelegraph
{
    pass GigasNovaTelegraphPass { PixelShader = compile ps_2_0 GigasNovaTelegraphPixel(); }
}

technique GigasNovaSun
{
    pass GigasNovaSunPass { PixelShader = compile ps_2_0 GigasNovaSunPixel(); }
}

technique GigasNovaCorona
{
    pass GigasNovaCoronaPass { PixelShader = compile ps_2_0 GigasNovaCoronaPixel(); }
}

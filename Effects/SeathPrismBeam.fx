#include "PixelShaderCommon.fxh"

// Prismatic crystal laser for Seath's Prism Beam (A7) and Moonlight Requiem (A10).
// Premultiplied AlphaBlend with 2x2 screen-pixel blocks, a crisp silver-white core, and
// chromatic-split violet/cyan crystal fringes along the beam's upper and lower edges.
sampler FlowNoise : register(s0);       // Turbulence_06-512x512
sampler DetailNoise : register(s1);     // Turbulence_07-512x512

float3 MidColor;
float3 CoreColor;
float3 PrismTintA;                      // upper-edge prismatic shift (pale violet-rose)
float3 PrismTintB;                      // lower-edge prismatic shift (glacial aquamarine)
float Opacity;
float Time;
float4 PixelGrid;                       // xy = 2px block count across quad, zw = reciprocal

float4 SeathPrismBeamPixel(float2 coords : TEXCOORD0) : COLOR0
{
    float2 uv = PixelateShaderUV(coords, PixelGrid);

    float signedAcross = (uv.y - 0.5) * 2.0;
    float across = abs(signedAcross);

    // Noise-independent fades on all four borders so the beam never clips against its quad edges.
    float endFade = saturate((uv.x - 0.015) * 20.0) * saturate((0.985 - uv.x) * 14.0);
    float envelope = endFade * saturate((0.90 - across) * 2.8);

    float2 flowUV1 = float2(uv.x * 3.2 - Time * 2.4, uv.y * 1.4 + Time * 0.15);
    float2 flowUV2 = float2(uv.x * 5.8 - Time * 3.8, uv.y * 2.2 - Time * 0.22);
    float n1 = tex2D(FlowNoise, flowUV1).r;
    float n2 = tex2D(DetailNoise, flowUV2).r;
    float shimmer = saturate(n1 * 0.65 + n2 * 0.55 - 0.15);

    // Core beam + crystal sheath + chromatic-split bands flanking the top and bottom edges.
    float sheath = saturate(1.0 - across * 1.35 + (shimmer - 0.5) * 0.26);
    float core = saturate(1.0 - across * 3.6 + (n2 - 0.5) * 0.16);
    float upperSplit = saturate(1.0 - abs(signedAcross - 0.36) * 4.4) * (0.55 + n1 * 0.65);
    float lowerSplit = saturate(1.0 - abs(signedAcross + 0.36) * 4.4) * (0.55 + n2 * 0.65);

    float mask = envelope * Opacity;
    float alpha = saturate(sheath * 0.90 + core * 0.55) * mask;
    float3 color = MidColor * (sheath * (0.55 + shimmer * 0.65))
        + PrismTintA * (upperSplit * 0.85)
        + PrismTintB * (lowerSplit * 0.85)
        + CoreColor * (core * core * 1.30);
    return float4(color * mask, alpha);
}

technique SeathPrismBeam
{
    pass SeathPrismBeamPass
    {
        PixelShader = compile ps_2_0 SeathPrismBeamPixel();
    }
}

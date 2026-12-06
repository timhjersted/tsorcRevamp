#include "PixelShaderCommon.fxh"

// Circular crystalline curse glyph for Seath's Curse Sigil (A9), forked from EvilEyeGroundGlyph.
// Premultiplied AlphaBlend with 2x2 pixel blocks, an outer crystal runic ring, an inscribed
// diamond crystal seal, and a converging inner circle that contracts toward detonation.
sampler PrimaryNoise : register(s0);    // VoronoiNoise
sampler DetailNoise : register(s1);     // Turbulence_06-512x512

float3 DarkColor;
float3 MidColor;
float3 CoreColor;
float Opacity;
float4 ScrollUV;                        // precomputed in C#: xy = facet scroll, zw = swirl scroll
float InnerRadius;                      // precomputed in C#: lerp(0.35, 0.06, Progress)
float InteriorGain;                     // precomputed in C#: 0.14 + Progress * 0.24 + Active * 0.42
float Active;
float4 PixelGrid;

float4 SeathCurseGlyphPixel(float2 coords : TEXCOORD0) : COLOR0
{
    float2 uv = PixelateShaderUV(coords, PixelGrid);
    float2 p = uv - 0.5;
    float2 ap = abs(p);
    float r = length(p);

    // Guaranteed zero before quad edges regardless of noise.
    float mask = saturate((0.49 - r) * 14.0) * Opacity;

    float facet = tex2D(PrimaryNoise, uv * 2.8 + ScrollUV.xy).r;
    float swirl = tex2D(DetailNoise, uv * 3.4 + ScrollUV.zw).r;

    float inside = saturate((0.43 - r) * 18.0);
    float outerRing = saturate((0.024 - abs(r - 0.415 + (swirl - 0.5) * 0.016)) * 42.0);
    float crystalSeal = saturate((0.020 - abs(ap.x + ap.y - 0.39)) * 46.0) * inside;
    float innerRing = saturate((0.026 - abs(r - InnerRadius)) * 38.0);
    float interior = inside * InteriorGain * (0.55 + facet * 0.65);

    float runes = saturate((outerRing + crystalSeal * 0.85 + innerRing * 0.90) * (0.72 + swirl * 0.48));
    float core = saturate(outerRing * 0.40 + innerRing * 0.68 + crystalSeal * Active * 0.72);

    float alpha = saturate(interior + runes * 0.92) * mask;
    float3 color = DarkColor * (interior + runes * 0.45)
        + MidColor * (runes * 0.95)
        + CoreColor * (core * core * 1.15);
    return float4(color * mask, alpha);
}

technique SeathCurseGlyph
{
    pass SeathCurseGlyphPass
    {
        PixelShader = compile ps_2_0 SeathCurseGlyphPixel();
    }
}

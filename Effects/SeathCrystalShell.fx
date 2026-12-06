#include "PixelShaderCommon.fxh"

// Faceted crystal immunity shell drawn over each of Seath's segments while any Primordial Crystal stands.
// Premultiplied AlphaBlend. Uses 4-neighbor silhouette rim detection + pixelated Voronoi crystal facets
// and a drifting specular glaze so Seath's sprite stays legible beneath a shimmering crystal barrier.
sampler SpriteTexture : register(s0);
sampler CrystalNoise : register(s1);    // VoronoiNoise

float3 DarkColor;
float3 MidColor;
float3 CoreColor;
float Opacity;
float2 TexelStep;                       // 2.0 / spriteTextureSize, precomputed in C#
float4 ScrollUV;                        // xy = macro facet drift, zw = micro facet drift
float SweepPhase;                       // frac(Time * 0.28), precomputed in C#
float4 PixelGrid;                       // xy = 2px block count across sprite, zw = reciprocal

float4 SeathCrystalShellPixel(float2 coords : TEXCOORD0) : COLOR0
{
    float spriteAlpha = tex2D(SpriteTexture, coords).a;

    // 4-neighbor silhouette edge detection hugs horns, wings, and scales cleanly.
    float nL = tex2D(SpriteTexture, coords - float2(TexelStep.x, 0.0)).a;
    float nR = tex2D(SpriteTexture, coords + float2(TexelStep.x, 0.0)).a;
    float nU = tex2D(SpriteTexture, coords - float2(0.0, TexelStep.y)).a;
    float nD = tex2D(SpriteTexture, coords + float2(0.0, TexelStep.y)).a;
    float rim = saturate((spriteAlpha - min(min(nL, nR), min(nU, nD))) * 4.0);

    float2 pixUV = PixelateShaderUV(coords, PixelGrid);
    float facet = tex2D(CrystalNoise, pixUV * 2.6 + ScrollUV.xy).r;
    float micro = tex2D(CrystalNoise, pixUV * 4.8 + ScrollUV.zw).r;

    // Diagonal crystalline light glint sweeping slowly across the facets.
    float sweep = saturate(1.0 - abs(frac(pixUV.x + pixUV.y - SweepPhase) - 0.5) * 4.4);
    float glint = saturate(facet * 1.35 + micro * 0.85 - 1.25) * spriteAlpha;
    float bodyShell = spriteAlpha * (0.24 + facet * 0.34 + sweep * 0.22);

    float alpha = saturate(bodyShell * 0.68 + rim * 0.85 + glint * 0.50) * Opacity;
    float3 color = DarkColor * (bodyShell * 0.55)
        + MidColor * (bodyShell * 0.85 + rim * 0.78)
        + CoreColor * (rim * 0.92 + glint * 1.15 + sweep * facet * spriteAlpha * 0.70);
    return float4(color * Opacity, alpha);
}

technique SeathCrystalShell
{
    pass SeathCrystalShellPass
    {
        PixelShader = compile ps_2_0 SeathCrystalShellPixel();
    }
}

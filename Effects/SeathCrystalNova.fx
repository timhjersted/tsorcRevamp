#include "PixelShaderCommon.fxh"

// Faceted expanding crystal annulus for Seath's Crystal Nova (A8), forked from IceGigasFreezeRing.
// Ring-space sampling prevents noise tiling even at 700px radius (1496px quad); interior is safe.
sampler CellNoise : register(s0);       // VoronoiNoise
sampler CrackNoise : register(s1);      // Vein_07-512x512

float3 OuterColor;
float3 MiddleColor;
float3 CoreColor;
float Opacity;
float Time;
float2 DrawSize;
float RingRadius;
float RingHalfThickness;
float TrailLength;
float4 PixelGrid;

float4 SeathCrystalNovaPixel(float2 coords : TEXCOORD0) : COLOR0
{
    coords = PixelateShaderUV(coords, PixelGrid);
    float2 fromCenter = (coords - 0.5) * DrawSize;
    float radius = length(fromCenter);
    float2 dir = fromCenter / max(radius, 1.0);
    float2 swirl = float2(-dir.y, dir.x);

    float front = radius - RingRadius;
    float depth = front * 0.0036;
    float facet = tex2D(CellNoise, (dir + swirl * (Time * 0.065)) * (0.44 + depth) + 0.5).r;
    float crack = tex2D(CrackNoise, (dir - swirl * (Time * 0.125)) * (0.92 + depth * 2.8) + 0.5).r;
    float shimmer = saturate(facet * 0.65 + crack * 0.45 - 0.08);

    // Sharp faceted leading crystal wavefront with a ragged trailing wake inside the ring.
    float lip = saturate((RingHalfThickness - front) * 0.36);
    float reach = RingHalfThickness * 0.85 + TrailLength * (0.28 + shimmer * 0.92);
    float sheath = lip * saturate((front + reach) * 0.024);

    float towardLip = saturate((front + RingHalfThickness * 1.05) * 0.028);
    float body = sheath * towardLip * (0.58 + crack * 0.52);
    float core = sheath * saturate((front + RingHalfThickness * 0.32) * 0.046);
    float prismGlint = saturate(facet * 2.1 - 1.12) * body;

    float alpha = saturate(sheath * 0.90 + core * 0.34) * Opacity;
    float3 color = OuterColor * (sheath * 0.88)
        + MiddleColor * (body * 0.92)
        + CoreColor * (core * core * 1.12 + prismGlint * 0.95);
    return float4(color * Opacity, alpha);
}

technique SeathCrystalNova
{
    pass SeathCrystalNovaPass
    {
        PixelShader = compile ps_2_0 SeathCrystalNovaPixel();
    }
}

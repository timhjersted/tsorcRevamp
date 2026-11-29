#include "PixelShaderCommon.fxh"

// Spirit of Khaios's Aegis of Light: a ~120 degree golden barrier crescent in front of him (+X of the quad; the caller
// flips the sprite for a left-facing boss). Premultiplied alpha-blend so the gold keeps its colour over a bright sky.
// Active 0..1 brightens the core while the counter is charged.

sampler PrimarySampler : register(s0);
sampler DetailSampler : register(s1);

float3 MidColor;
float3 CoreColor;
float Opacity;
float Time;
float Active;
// PrimaryTextureSize / DrawSize, divided in C# (a per-pixel uniform divide costs ~4 slots on ps_2_0).
float2 CoordScale;
float4 PixelGrid;

float4 AegisArcPixel(float2 coords : TEXCOORD0) : COLOR0
{
    // 0..1 across the on-screen quad (the caller's source rect is the draw size), then the gameplay-pixel filter.
    float2 uv = PixelateShaderUV(coords * CoordScale, PixelGrid);
    float2 p = uv * 2.0 - 1.0;
    float r = length(p);
    float2 dir = p / max(r, 0.0005);

    // Ring-space noise (a rim, so the radial smear is invisible) drifting in opposite directions around the arc.
    float n1 = tex2D(PrimarySampler, dir * (0.30 + r * 0.10) + (0.5 + Time * 0.05)).r;
    float n2 = tex2D(DetailSampler, dir * 0.22 + (0.5 - Time * 0.08)).r;
    float churn = saturate(n1 * 0.75 + n2 * 0.45 - 0.10);

    // Angular span: dir.x is cos(angle from facing). Full strength inside ~48 deg, zero past ~65 deg, so the tips taper.
    float arc = saturate((dir.x - 0.42) * 4.0);

    // Band centred on r = 0.62 (34px at the 110px quad). Its half-width maxes at 0.17 and the glow reaches zero at
    // d = 0.24, so nothing is lit past r = 0.86: every quad edge (r >= 1.0) stays dark whatever the noise does.
    float d = abs(r - 0.62);
    float halfWidth = 0.06 + churn * 0.08 + Active * 0.03;
    float band = saturate((halfWidth - d) * 14.0);
    float core = saturate((0.03 - d) * 30.0);
    float glow = saturate((0.24 - d) * 4.2);
    glow = glow * glow;

    float coverage = (band * 0.72 + glow * 0.28) * arc;
    float3 color = MidColor * (band * 0.70 + glow * 0.30)
        + CoreColor * (core * (0.55 + Active * 0.55) + band * churn * 0.30);

    // Premultiplied: colour above alpha glows over its own occlusion, the outer glow mostly tints.
    return float4(color * arc * Opacity, coverage * Opacity);
}

technique KhaiosAegisArc
{
    pass AegisArcPass { PixelShader = compile ps_2_0 AegisArcPixel(); }
}

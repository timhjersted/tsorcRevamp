#include "PixelShaderCommon.fxh"

// Pale moonlight crescent wave for Seath's Tail Crescent projectile (forked from VoidSlashCrescent).
// Premultiplied AlphaBlend. Uses VanillaSwordArc.png frame 0 as the silhouette mask so the leading
// edge stays razor-sharp while the inner wake breaks into flowing pale blue-white moonlight streaks.
sampler PrimaryTexture : register(s0);   // VanillaSwordArc.png, 4 x 170px frames
sampler FlowNoise : register(s1);        // Turbulence_06 - seamless scrolling noise

float3 DarkColor;
float3 MidColor;
float3 CoreColor;
float Opacity;
float Time;

// Pre-divided in C# (ps_2_0 has no preshader).
float2 FrameMin;
float2 FrameMax;
float2 FrameUVScale;
float4 PixelGrid;

float4 SeathMoonlightCrescentPixel(float4 sampleColor : COLOR0, float2 coords : TEXCOORD0) : COLOR0
{
    float2 uv = PixelateShaderUV(coords, PixelGrid);

    // Clamp to the active frame's edge texels so atlas-aligned pixel blocks never bleed from adjacent frames.
    float mask = tex2D(PrimaryTexture, clamp(uv, FrameMin, FrameMax)).a;

    // Frame-local p in [-1, 1]. The crescent sits on the +X side, so r runs across the wave's thickness
    // (outer rim ~0.93, inner wake ~0.30) and p.y runs along the arc's span.
    float2 p = (uv - FrameMin) * FrameUVScale * 2.0 - 1.0;
    float r = length(p);

    // Stretched streaks flowing backward from the leading rim along the wave's curve.
    float2 flowUV = float2(r * 1.45 - Time * 0.70, p.y * 0.45 + Time * 0.08);
    float shape = tex2D(FlowNoise, flowUV).r;
    float detail = tex2D(FlowNoise, flowUV * 1.85 + float2(Time * 0.34, -Time * 0.14)).r;

    // Sharp outer moonlight edge with a ragged, streaked trailing wake and an inner pale streak rib.
    float tail = saturate((r - 0.28 - shape * 0.36) * 3.10);
    float body = mask * tail;
    float glow = body * (0.48 + detail * 0.85);
    float streak = body * saturate(1.0 - abs(r - 0.68) * 6.5) * (0.55 + detail * 0.80);
    float edge = mask * saturate((r - 0.74) * 5.6) * (0.65 + detail * 0.75);

    // Deep moonlight teal occludes over bright sky; cyan glow, moonlight streak and silver-white rim stay emissive.
    float alpha = saturate(body * 1.18 + edge * 0.40) * Opacity;
    float3 color = DarkColor * (body * 0.90)
        + MidColor * (glow * 0.88 + streak * 0.55)
        + CoreColor * (edge * edge * 1.10 + streak * 0.45);
    return float4(color * Opacity, alpha);
}

technique SeathMoonlightCrescent
{
    pass SeathMoonlightCrescentPass
    {
        PixelShader = compile ps_2_0 SeathMoonlightCrescentPixel();
    }
}

// EventRingFog.fx
// The swirling fog that fills a visible scripted-event ring (tsorcScriptedEvents.DrawCircularEvent -> EventRingFogSystem).
// One square quad per ring, sized to the ring's diameter, so p = uv*2-1 puts the ring's dust at r = 1.
//
// Blend contract: BlendState.AlphaBlend, which in XNA is PREMULTIPLIED. Each return is float4(color, alpha) with color
// already scaled by coverage. A dark dust (Asphalt) gives rgb < alpha, i.e. smoky fog that occludes; a bright dust
// (torches) gives rgb ~ alpha plus a glow term, so it stays saturated over a bright sky (vfx-shader-tips §43).
//
// Uniforms (all pure-uniform maths is done in C#, ps_2_0 has no preshader):
//   FogColor  = the ring dust's average colour.            GlowColor = FogColor lifted toward white (wisp highlights).
//   Opacity   = fade in/out, queued pulse.                 PixelGrid = pre-divided block grid (block size set in C#).
//   Spin      = xy: cos/sin of the outer layer's angle, zw: cos/sin of the counter-rotating inner layer.
//               The angles are accumulated in C#, NOT Time * speed inside a tangent slide: a slide by an
//               ever-growing offset turns ring-space noise into ever-higher-frequency stripes (§51a).
//   Extra     = x: planar body noise scale (shrinks per pixel as the ring grows, so a big ring doesn't tile),
//               y: outer swirl layer offset (per-ring seed), z: body offset (seed + slow wrapping drift),
//               w: inner swirl layer offset (per-ring seed). Seeds keep neighbouring rings from looking stamped.
//
// Shape: densest in a band near the rim, thinning toward the centre. The C# side sizes the quad so this rim sits ~15%
// outside the ring's radius. The outer feather provably reaches 0 at r = 0.97, so nothing is sliced by the quad edge (§31B).
// Layering: drawn after solid tiles (over actuated ones); MaskSampler cuts it out of active solid tiles.

#include "PixelShaderCommon.fxh"

sampler PrimarySampler : register(s0);
sampler DetailSampler : register(s1);
// One texel per world tile over the quad (point-sampled): r = 0 where an active, unactuated solid tile sits, 1 elsewhere.
// The fog draws AFTER all tiles so it covers actuated (inactive) tiles, and this mask keeps it off solid ones.
sampler MaskSampler : register(s2);

float3 FogColor;
float3 GlowColor;
float Opacity;
float4 Spin;
float4 Extra;
float4 PixelGrid;
float4 MaskMap; // mask uv = coords * MaskMap.xy + MaskMap.zw (quad-to-tile-grid mapping, divided in C#)

float4 FogPixel(float2 coords : TEXCOORD0) : COLOR0
{
    float2 uv = PixelateShaderUV(coords, PixelGrid);
    float2 p = uv * 2.0 - 1.0;
    float r = length(p);
    float invR = 1.0 / max(r, 0.0005);

    // Two counter-rotating copies of p. Rotating by a uniform angle is a true rotation of the sampled field,
    // so it can run forever without the pattern changing frequency. Rotation keeps length, so each layer's
    // ring-space direction is just its rotated p over r.
    float2 pA = float2(p.x * Spin.x - p.y * Spin.y, p.x * Spin.y + p.y * Spin.x);
    float2 pB = float2(p.x * Spin.z - p.y * Spin.w, p.x * Spin.w + p.y * Spin.z);
    float2 dirA = pA * invR;

    // Static spiral twist on the outer layer (bounded: it only depends on r), stronger toward the centre:
    // the rotation above makes the spiral arms turn, which is what reads as a vortex.
    float twist = 0.55 - r * 0.55;
    float2 perpA = float2(-dirA.y, dirA.x);
    float swirlA = tex2D(PrimarySampler, dirA * (0.20 + r * 0.22) + perpA * twist + Extra.y).r;
    float swirlB = tex2D(DetailSampler, pB * (invR * 0.32 - 0.10) + Extra.w).r;

    // Ring-space smears radially and pinches to a point at the centre (§49), so the middle is carried by an
    // ordinary planar sample of the body, rotated with the outer layer and drifting slowly.
    float body = tex2D(PrimarySampler, pA * Extra.x + Extra.z).r;

    float swirl = swirlA * 0.55 + swirlB * 0.45;
    float n = lerp(body, swirl, saturate(r * 1.8 - 0.2));

    // Denser toward the rim, thin in the middle; the noise erodes it into wisps.
    float band = 0.35 + r * r * 0.95;
    float density = saturate((n - 0.20) * 2.6 * band);

    // Feathered outer edge: wisps reach a little outward where the noise is high. Since n <= 1, the noise term adds at
    // most +0.04, so the feather is 0 for every r >= 0.97 whatever the noise: nothing reaches the quad edge (§31B).
    float feather = saturate((0.93 - r + (n - 0.5) * 0.08) * 8.0);
    // Raw coords, not the pixelated uv, so the cut lines up exactly with tile edges in world space.
    float open = tex2D(MaskSampler, coords * MaskMap.xy + MaskMap.zw).r;
    density *= feather * open;

    float alpha = density * Opacity;
    float3 color = FogColor * (density * (0.85 + swirl * 0.55)) + GlowColor * (density * density * 0.70);
    return float4(color * Opacity, alpha);
}

technique EventRingFog
{
    pass EventRingFogPass
    {
        PixelShader = compile ps_2_0 FogPixel();
    }
}

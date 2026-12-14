#include "PixelShaderCommon.fxh"

// Pixelated SimpleRing: one glowing arc of a ring. Turn the arc with 'rotation', not by rotating the quad,
// so several arcs of the same ring share one block grid.
sampler uImage0 : register(s0);

// Width of the arc, and where it starts, in radians.
float splitAngle;
float rotation;
// Radius of the ring, where 0.5 is the edge of the quad.
float length;
float4 shaderColor;
// Radians over which the arc's two ends fade out.
float firstEdge;
// Radius below which it fades toward the center.
float secondEdge;
// 2px block filter: xy = blocks per unit of the incoming coords, zw = 1 / blocks across the quad.
float4 PixelGrid;

const float PI = 3.141592;
const float TWOPI = 6.283184;

float4 PixelShaderFunction(float2 coords : TEXCOORD0) : COLOR0
{
    //The grid also does the texture-to-quad scaling, so this comes out snapped and centered
    float2 dir = PixelateShaderUV(coords, PixelGrid) - 0.5;
    float dist = sqrt(dot(dir, dir));

    //Angle around from the start of the arc, 0 to 2 pi
    float angle = frac((atan2(dir.y, dir.x) + PI - rotation) / TWOPI) * TWOPI;

    //Fade at both ends of the arc. Past the end this is negative, so it also cuts off the rest of the circle
    float intensity = saturate(min(angle, splitAngle - angle) / firstEdge);

    //Make it taper off near the source
    intensity *= saturate(dist / secondEdge);

    //Make it taper off away from the ring
    intensity *= 1 - pow(saturate(abs(dist - length) * 10), .4);

    return intensity * shaderColor;
}

technique SimpleRing
{
    pass SimpleRingPass
    {
        PixelShader = compile ps_2_0 PixelShaderFunction();
    }
}

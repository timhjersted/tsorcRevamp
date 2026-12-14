#include "PixelShaderCommon.fxh"

// Pixelated AttraidiesAura. Each call draws one color wedge of the aura. The quad itself is never rotated
// (wedgeOffset turns the wedge instead), so every wedge shares one block grid and they meet without gaps.
sampler noiseTexture : register(s0);
float4 effectColor1;
float4 effectColor2;
float time;
float ringProgress;
// How many wedges make up the full circle.
float wedgeCount;
// 0.5 minus the wedge's rotation as a fraction of a full turn.
float wedgeOffset;
// Noise tiling: x along the radius, y around the circle.
float2 noiseScale;
// Block filter: xy = blocks per unit of the incoming coords, zw = 1 / blocks across the quad.
float4 PixelGrid;


float4 PixelShaderFunction(float2 coords : TEXCOORD0) : COLOR0
{
    //The grid also does the texture-to-quad scaling, so this comes out snapped and centered
    float2 dir = PixelateShaderUV(coords, PixelGrid) - 0.5;
    float distanceIntensity = length(dir) * 2;

    //Calculate how close the current pixel is from a ring of radius 'ringProgress'
    float ringDistance = pow(1 - abs(ringProgress - distanceIntensity), 11);

    //Angle around from the wedge's own start, as a 0 to 1 fraction of a full turn
    //atan2 is too expensive here. This diamond angle matches it at every 45 degrees and stays within 5 degrees between
    float halfTurn = 0.25 - 0.25 * dir.x / (abs(dir.x) + abs(dir.y));
    float turn = frac((dir.y < 0 ? -halfTurn : halfTurn) + wedgeOffset);
    float lerpPercent = turn * wedgeCount;

    float3 auraColor = lerp(effectColor1.rgb, effectColor2.rgb, lerpPercent);

    //Offset it based on time to create the flowing effect
    float2 samplePoint = float2(distanceIntensity, turn) * noiseScale;
    samplePoint.x -= time;

    float glow = tex2D(noiseTexture, samplePoint).r * ringDistance / distanceIntensity;

    //Step the glow like a sprite palette. Smooth ramps hide the block grid, however large the blocks are
    glow = floor(glow * saturate(glow) * 6 + 0.5);

    //Draw only this call's own wedge
    glow *= step(lerpPercent, 1);

    return float4(auraColor * (glow / 6), 1);
}


technique AttraidiesAura
{
    pass AttraidiesAuraPass
    {
        PixelShader = compile ps_2_0 PixelShaderFunction();
    }
}

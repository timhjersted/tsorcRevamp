// LichFireLance.fx
// Premultiplied-alpha pixelated fire lance for Earth Fiend Lich's Fire Lance Barrage (and its other ichor-flame shots).
// One quad laid along travel: u = 0 at the tail, u = 1 at the point. A leaf-bladed spearhead sits on a rippling
// flame shaft that streams back toward the tail, with a white-hot spine and noise sparks shedding off the body.

sampler PrimarySampler : register(s0);
sampler DetailSampler : register(s1);

float3 DarkColor;
float3 MidColor;
float3 CoreColor;
float Opacity;
float Time;
float Seed;
float4 PixelGrid;

float4 LancePS(float4 vertexColor : COLOR0, float2 coords : TEXCOORD0) : COLOR0
{
    float2 uv = (floor(coords * PixelGrid.xy) + 0.5) * PixelGrid.zw;
    float along = uv.x;
    float across = abs(uv.y - 0.5) * 2.0;

    // Sampling at (along + time) makes the flame texture stream back toward the tail.
    float n1 = tex2D(PrimarySampler, float2(along * 1.4 + Time * 1.6 + Seed, uv.y * 0.9)).r;
    float n2 = tex2D(DetailSampler, float2(along * 3.2 + Time * 2.4, uv.y * 1.7 + Seed)).r;

    // Spearhead: a diamond leaf blade from 0.70 to the point, widest near 0.83, needle-sharp tip.
    float bladeWidth = min((along - 0.70) * 6.0, (1.0 - along) * 4.2);
    float blade = saturate((bladeWidth - across) * 9.0) * saturate((along - 0.70) * 14.0);

    // Shaft: a flame tongue that is thin at the tail, fattens toward the head and ripples with the noise.
    float shaftWidth = 0.14 + along * 0.38 + (n1 - 0.5) * 0.2;
    float shaft = saturate((shaftWidth - across) * 5.0) * saturate(along * 3.0) * saturate((0.86 - along) * 10.0);

    // Both widths stay well under 1, so the body is already zero on every quad border (no hard edges).
    float body = max(blade, shaft);

    // White-hot spine down the middle and sparks in the flame, both masked by the body so the tail stays dark.
    float spine = saturate((0.16 - across) * 8.0);
    float sparks = saturate(n2 * 2.6 - 1.7) * shaft;
    float hot = saturate(blade * (0.55 + n2 * 0.5) + spine * body * 0.85 + sparks);

    float alpha = saturate(body + sparks * 0.8) * Opacity;
    float3 color = lerp(DarkColor, MidColor, saturate(body * 0.9 + n1 * 0.5));
    color = lerp(color, CoreColor, hot);
    float3 premul = color * alpha + CoreColor * (hot * 0.45 * Opacity);
    return float4(premul, alpha);
}

technique LichFireLance
{
    pass LancePass
    {
        PixelShader = compile ps_2_0 LancePS();
    }
}

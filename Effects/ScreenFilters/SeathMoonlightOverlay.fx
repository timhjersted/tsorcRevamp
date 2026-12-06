sampler uImage0 : register(s0);
float3 uColor;
float uOpacity;

// Moonlight Requiem screen filter: softly dims the arena into cool pale moonlight with a gentle
// vignette around the edges so Seath's sweeping Prism Beam and Crystal Nova pop cleanly.
float4 SeathMoonlightOverlayPS(float4 sampleColor : COLOR0, float2 coords : TEXCOORD0) : COLOR0
{
    float4 scene = tex2D(uImage0, coords);
    float2 centered = coords - 0.5;
    float vignette = saturate(dot(centered, centered) * 1.45);
    float3 tint = lerp(uColor, uColor * 0.68, vignette);
    float strength = saturate(uOpacity * (0.48 + vignette * 0.38));
    float3 dimmed = lerp(scene.rgb, scene.rgb * tint, strength);
    return float4(dimmed, scene.a);
}

technique Technique1
{
    pass SeathMoonlightOverlayPass
    {
        PixelShader = compile ps_2_0 SeathMoonlightOverlayPS();
    }
}

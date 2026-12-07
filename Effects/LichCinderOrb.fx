// LichCinderOrb.fx
// Premultiplied-alpha pixelated cinder-soul comet core and streaming wake for Earth Fiend Lich.

sampler PrimarySampler : register(s0);
sampler DetailSampler : register(s1);

float3 DarkColor;
float3 MidColor;
float3 CoreColor;
float Opacity;
float Time;
float Progress;
float Seed;
float4 PixelGrid;

float4 CorePS(float4 vertexColor : COLOR0, float2 coords : TEXCOORD0) : COLOR0
{
    float2 uv = (floor(coords * PixelGrid.xy) + 0.5) * PixelGrid.zw;
    float2 p = uv - 0.5;
    float r = length(p);
    float2 dir = p / max(r, 0.0005);

    // Seamless ring-space opposing swirl (no atan2 seam, fits ps_2_0 easily).
    float n1 = tex2D(PrimarySampler, dir * (0.40 + r * 0.34) + float2(0.5 + Seed + Time * 0.22, 0.5 - Time * 0.16)).r;
    float n2 = tex2D(DetailSampler, dir * (0.28 - r * 0.18) + float2(0.5 - Time * 0.19, 0.5 + Seed + Time * 0.14)).r;
    float swirl = saturate(n1 * 0.85 + n2 * 0.55 - 0.22);

    // Noise-independent cutoff guarantees zero hard quad edges.
    float quadFade = saturate((0.48 - r) * 6.5);
    quadFade *= quadFade;

    float outerRadius = 0.25 + Progress * 0.07;
    float halo = saturate((outerRadius + swirl * 0.14 - r) * 5.6) * quadFade;
    float ring = saturate(1.0 - abs(r - outerRadius + 0.06) * 10.5) * swirl * quadFade;
    float core = saturate((outerRadius - 0.09 - r) * 7.5) * quadFade;
    float hot = core * core * (0.90 + Progress * 0.65) + ring * 0.72;

    float alpha = saturate(halo + core) * Opacity;
    float3 color = lerp(DarkColor, MidColor, saturate(halo * 0.65 + swirl + ring * 0.65));
    color = lerp(color, CoreColor, saturate(hot));
    float3 premul = color * alpha + CoreColor * (hot * 0.52 * Opacity);
    return float4(premul, alpha);
}

float4 WakePS(float4 vertexColor : COLOR0, float2 coords : TEXCOORD0) : COLOR0
{
    float2 uv = (floor(coords * PixelGrid.xy) + 0.5) * PixelGrid.zw;
    float along = uv.x;
    float across = abs(uv.y - 0.5) * 2.0;

    float n1 = tex2D(PrimarySampler, float2(along * 1.6 - Time * 1.25 + Seed, uv.y * 1.3 + Time * 0.08)).r;
    float n2 = tex2D(DetailSampler, float2(along * 3.0 - Time * 1.80, uv.y * 2.1 - Time * 0.14 + Seed)).r;

    // Noise-independent cutoff on all four borders guarantees zero hard edges.
    float edgeFade = saturate(along * 5.0) * saturate((1.0 - along) * 4.8) * saturate((1.0 - across) * 4.5);

    // Teardrop flame tongue: tapered at tail (0), fullest behind head (0.75), rounded at head (1).
    float spine = saturate(along * 1.45) * saturate((1.0 - along) * 4.5);
    float ripple = (n1 - 0.48) * 0.28;
    float body = saturate((spine * 0.88 - across + ripple) * 4.5) * edgeFade;
    float heat = saturate(body * 0.72 + n1 * 0.42 + along * 0.36 - across * 0.38);
    float core = body * saturate((spine * 0.54 - across + ripple * 0.5) * 5.0) * saturate(along * 1.25 + n1 * 0.35);
    float sparks = saturate(spine - across) * saturate(n2 * 2.4 - 1.48) * edgeFade;

    float alpha = saturate(body + sparks * 0.85) * Opacity;
    float3 color = lerp(DarkColor, MidColor, saturate(heat * 1.35));
    color = lerp(color, CoreColor, saturate(core * 1.25 + sparks * 1.2));
    float3 premul = color * alpha + CoreColor * ((core * 0.55 + sparks * 0.65) * Opacity);
    return float4(premul, alpha);
}

technique LichCinderCore
{
    pass CorePass
    {
        PixelShader = compile ps_2_0 CorePS();
    }
}

technique LichCinderWake
{
    pass WakePass
    {
        PixelShader = compile ps_2_0 WakePS();
    }
}

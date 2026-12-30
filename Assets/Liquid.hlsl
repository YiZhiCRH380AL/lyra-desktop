// WPF ps_3_0 adaptation of the material in retro7/liquid-glass-windows.
// Copyright (c) 2026 retro7, MIT. See THIRD-PARTY-NOTICES.txt.
// Coordinates are local DIPs. s0 contains only the wallpaper under the lens.
sampler2D backdrop : register(s0);
float2 size : register(c0);
float radius : register(c1);
float2 pointer : register(c2);
float hover : register(c3);
float pressure : register(c4);
float time : register(c5);
float2 origin : register(c6);
float miniature : register(c7);

// A continuous corner, matching GlassContour. The cubic norm gives a flatter
// shoulder than a circular arc and a smooth normal at the straight portions.
float depthAt(float2 p, out float2 normal)
{
    float2 q = abs(p) + radius - size * .5;
    float2 m = max(q, 0);
    float distance = pow(max(dot(m * m, m), 1e-9), 1.0 / 3.0);
    float2 axis = float2(step(q.y, q.x), 1 - step(q.y, q.x));
    float2 g = m * m + axis * .00001;
    normal = sign(p) * g * rsqrt(max(dot(g, g), 1e-10));
    return max(0, radius - distance - min(max(q.x, q.y), 0));
}

float3 readGlass(float2 at, float2 dispersion, float radius)
{
    float2 px = radius / size;
    float2 dx = float2(.924, .383) * px;
    float2 dy = float2(-.383, .924) * px;
    float2 diagonal = (dx + dy) * .98;
    float2 opposite = (dx - dy) * .98;
    float3 surface = float3(tex2D(backdrop, at + dispersion).r, tex2D(backdrop, at).g,
                            tex2D(backdrop, at - dispersion).b);
    float3 soft = tex2D(backdrop, at + dx).rgb + tex2D(backdrop, at - dx).rgb
                + tex2D(backdrop, at + dy).rgb + tex2D(backdrop, at - dy).rgb;
    float3 wide = tex2D(backdrop, at + diagonal).rgb + tex2D(backdrop, at - diagonal).rgb
                + tex2D(backdrop, at + opposite).rgb + tex2D(backdrop, at - opposite).rgb;
    return surface * .42 + soft * .095 + wide * .05;
}

float4 main(float2 uv : TEXCOORD0) : COLOR0
{
    float2 p = (uv - .5) * size;
    float2 n;
    float d = depthAt(p, n);
    float unit = lerp(1, .44, miniature);
    float width = (22 + 4 * pressure) * unit;
    float u = saturate(1 - d / width);
    float2 toPointer = (pointer - uv) * size;
    float proximity = exp2(-dot(toPointer, toPointer) / (9900 * unit)) * hover;

    // A travelling disturbance changes the sample coordinates and the caustic
    // together. No per-frame time uniform is needed after the pulse settles.
    float2 wave = (uv - origin) * size;
    float dist = length(wave);
    float phase = (dist - length(size) * time) / (21 * unit);
    float ripple = exp2(-phase * phase) * (1 - time);
    float2 motion = wave / max(1, dist) * ripple * phase * 14 * unit;
    float2 inward = normalize(n + .28 * (uv - .5) + float2(.0001, .0001));
    float strength = (2.52 + .47 * pressure + .36 * proximity) * width;
    float2 shift = inward * strength * u * u;
    float2 magnify = p * (.027 + .08 * miniature + .025 * pressure);
    float2 centre = uv + (motion - shift - magnify + toPointer * proximity * .058) / size;
    float2 prism = shift / size * (.058 + .034 * pressure);
    float blur = lerp(5.0, .58, smoothstep(0, .9, u)) * unit;
    float3 rgb = readGlass(centre, prism, blur);

    // Light-dependent tint keeps dark wallpaper transparent and protects text
    // on white wallpaper. The perimeter transmits more of the original image.
    float luma = dot(rgb, float3(.213, .715, .072));
    rgb = lerp(luma.xxx, rgb, 1.23);
    float tint = (.12 + .27 * smoothstep(.44, .95, luma)) * (1 - .60 * u);
    rgb = lerp(rgb, float3(.11,.15,.19), tint);
    rgb += (.024 + .060 * (1 - uv.y) + .082 * miniature) * float3(.92,.97,1);

    // An opposing pair of grazing lights, a narrow dark bevel, and an inner
    // focus line catch different parts of the edge as the pointer moves.
    float2 light = normalize(float2(-.61,-.8) + (pointer - .5) * (1.27 * hover));
    float facing = dot(normalize(n + (uv - .5) * .94 + .0001), light);
    float shine = pow(abs(facing), 4.2);
    float rim = exp2(-d * 1.35);
    float caustic = exp2(-pow(abs(d - 8.5 * unit) / (3.4 * unit), 2));
    float occlusion = exp2(-pow(abs(d - 3.6 * unit) / (2.45 * unit), 2));
    float sparkle = pow(saturate(abs(facing)), 18);
    rgb *= 1 - occlusion * (.29 - .17 * shine);
    rgb += rim * (.28 + 1.36 * shine + .90 * proximity);
    rgb += caustic * (.021 + .068 * shine + .055 * proximity);
    rgb += (.09 * shine + .15 * sparkle + .09 * proximity) * u * u;
    rgb += (.09 * proximity + .12 * ripple) * float3(.87, .96, 1);
    float alpha = saturate(.81 + .07 * miniature + .14 * u + .05 * rim);
    return float4(saturate(rgb) * alpha, alpha);
}

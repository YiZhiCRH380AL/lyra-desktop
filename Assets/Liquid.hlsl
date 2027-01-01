// WPF ps_3_0 adaptation of the material in retro7/liquid-glass-windows.
// Copyright (c) 2026 retro7, MIT. See THIRD-PARTY-NOTICES.txt.
// s0 is a live desktop crop. The unpainted portion of the premultiplied
// output transmits the desktop itself through the transparent WPF window.
sampler2D backdrop : register(s0);
float2 size : register(c0);
float radius : register(c1);
float2 pointer : register(c2);
float hover : register(c3);
float pressure : register(c4);
float time : register(c5);
float2 origin : register(c6);
float miniature : register(c7);
float diffusion : register(c8);
float formation : register(c9);

// The cubic norm also defines GlassContour. Correct the distance by the
// gradient length to keep the highlights the same width around each corner.
float depthAt(float2 p, out float2 normal)
{
    float2 q = abs(p) + radius - size * .5;
    float2 m = max(q, 0);
    float r = pow(max(dot(m * m, m), 1e-9), 1.0 / 3.0);
    float2 axis = float2(step(q.y, q.x), 1 - step(q.y, q.x));
    float2 g = m * m + axis * .0001;
    float inv = rsqrt(dot(g, g));
    normal = sign(p) * g * inv;
    float correction = clamp(r * r * inv, 1, 1.14);
    return max(0, radius - r - min(max(q.x, q.y), 0)) * correction;
}

// Three close taps for the refracted edge. Scatter the transmitted light
// separately, without smearing the chromatic detail in that narrow band.
float4 readGlass(float2 at, float2 prism, float scatter)
{
    float2 off = scatter / size;
    float2 dx = float2(.924, .383) * off;
    float2 dy = float2(-.383, .924) * off;
    float4 center = tex2D(backdrop, at);
    float3 focus = float3(tex2D(backdrop, at + prism).r, center.g,
                          tex2D(backdrop, at - prism).b);
    float3 sides = tex2D(backdrop, at + dx).rgb + tex2D(backdrop, at - dx).rgb
                 + tex2D(backdrop, at + dy).rgb + tex2D(backdrop, at - dy).rgb;
    return float4(focus * .52 + sides * .12, center.a);
}

float4 main(float2 uv : TEXCOORD0) : COLOR0
{
    float2 p = (uv - .5) * size;
    float2 n;
    float d = depthAt(p, n);
    float unit = lerp(1, .46, miniature);
    float2 toPointer = (pointer - uv) * size;
    float proximity = exp2(-dot(toPointer, toPointer) / (6400 * unit)) * hover;
    float2 wave = (uv - origin) * size;
    float dist = length(wave);
    float reach = length(max(origin, 1 - origin) * size);
    float phase = (dist - (reach + 18 * unit) * time) / (16 * unit);
    float pulse = exp2(-phase * phase) * (1 - time * time);
    float ring = exp2(-phase * phase * 7) * (1 - time * time);

    // Grow the curved portion on interaction, leaving the central plane
    // aligned with the desktop. Only the outer lip folds the image inward.
    float width = unit * (14.5 + pressure * 5 + 4.5 * proximity + 3 * pulse);
    float u = saturate(1 - d / width);
    float bend = u * u * (1.78 + .43 * u + .28 * pressure);
    float2 inward = normalize(n + .19 * (uv - .5) + float2(.0001,.0001));
    float2 shift = inward * (width * bend * formation);
    float2 displacement = wave / max(1, dist) * pulse * phase * 18 * unit;
    float2 zoom = p * (.038 * miniature + .012 * pressure) * formation;
    float2 at = uv + (displacement - shift - zoom + toPointer * proximity * .028) / size;
    float2 prism = shift * (.026 + .016 * pressure) / size;
    float scatter = lerp(1.6 + diffusion * 8, .22, smoothstep(0,.78,u)) * unit;
    float4 sampleColor = readGlass(at, prism, scatter);
    float3 rgb = sampleColor.rgb;

    // Missing samples during a fast move transmit the actual desktop.
    float y = dot(rgb, float3(.213,.715,.072));
    rgb = saturate(lerp(y.xxx, rgb, 1.13 + .08 * u));
    float weight = diffusion + miniature * .085;
    float action = saturate(.76 * pulse + .09 * pressure + .075 * proximity);
    float edge = smoothstep(.025, .87, u);
    float coverage = lerp(weight, .97, edge) * formation;
    coverage += (1 - coverage) * action;
    coverage *= smoothstep(.03, .98, sampleColor.a);

    // Opposing highlights wrap around the contour. Their direction shifts
    // with the light. A short contact band is strongest on bright backgrounds.
    float2 light = normalize(float2(-.52,-.86) + (pointer - .5) * (1.36 * hover));
    float2 facet = normalize(n + .85 * (uv - .5) + .0001);
    float facing = saturate(abs(dot(facet, light)));
    float glint = pow(facing, 4);
    float hair = exp2(-d * 1.58);
    float bevel = (d - 2.15 * unit) / (1.28 * unit);
    float band = exp2(-bevel * bevel);
    float focus = (d - 5.6 * unit) / (2.15 * unit);
    float caustic = exp2(-focus * focus);
    float shade = band * (.042 + .19 * y) * (1 - .58 * glint);
    shade += hair * (.34 * y) * (1 - glint);
    shade += (.23 * (pulse - ring) + .09 * u * proximity) * y;
    rgb *= 1 - shade;

    // Reflect white light over the transmitted color in premultiplied alpha.
    // Only the glints and the press response add light to the clear field.
    float reflection = hair * (.15 + 1.12 * glint + .36 * proximity)
                     + u * u * (.016 + .085 * glint)
                     + caustic * (.018 + .057 * glint)
                     + (.075 + .29 * u) * proximity + .065 * pulse + .22 * ring;
    reflection *= 1 - .46 * smoothstep(.68,1,y);
    reflection = saturate(reflection * formation);
    float alpha = coverage * (1 - reflection) + reflection;
    return float4(rgb * coverage * (1 - reflection) + reflection, alpha);
}

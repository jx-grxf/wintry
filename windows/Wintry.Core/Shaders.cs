namespace Wintry.Core;

public static class Shaders
{
    public const string HlslSource = """
    struct Sprite {
        float2 center;
        float2 size;
        float4 color;
        float4 params;
        float rotation;
        uint kind;
        float2 pad;
    };

    struct Uniforms {
        float2 viewport;
        float time;
        float pad;
    };

    cbuffer SceneUniforms : register(b0) {
        Uniforms u;
    };

    struct VOut {
        float4 position : SV_Position;
        float2 uv : TEXCOORD0;
        float2 size : TEXCOORD1;
        float4 color : COLOR0;
        float4 params : TEXCOORD2;
        nointerpolation uint kind : TEXCOORD3;
    };

    StructuredBuffer<Sprite> sprites : register(t0);

    VOut spriteVertex(uint vid : SV_VertexID, uint iid : SV_InstanceID) {
        Sprite s = sprites[iid];
        float2 corner = float2((vid & 1) ? 0.5 : -0.5, (vid & 2) ? 0.5 : -0.5);
        float2 p = corner * s.size;
        float c = cos(s.rotation);
        float sn = sin(s.rotation);
        p = float2(p.x * c - p.y * sn, p.x * sn + p.y * c);
        float2 world = s.center + p;
        VOut o;
        o.position = float4(world / u.viewport * 2.0 - 1.0, 0.0, 1.0);
        o.uv = corner + 0.5;
        o.size = s.size;
        o.color = s.color;
        o.params = s.params;
        o.kind = s.kind;
        return o;
    }

    static float aa(float d) {
        return clamp(0.5 - d / max(fwidth(d), 1e-4), 0.0, 1.0);
    }

    static float sq(float x) {
        return x * x;
    }

    static float roundedRect(float2 p, float2 extent, float r) {
        float2 q = abs(p) - extent + r;
        return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
    }

    float4 spriteFragment(VOut input) : SV_Target {
        float2 q = input.uv - 0.5;
        float alpha = 0.0;
        float3 rgb = input.color.rgb;

        switch (input.kind) {
        case 0: { // soft flake, shaded like a small ball of snow
            float d = length(q) * 2.0;
            alpha = 1.0 - smoothstep(input.params.x, 1.0, d);
            float2 light = q * 2.0 - float2(-0.3, 0.35);
            rgb *= lerp(1.0, 0.78, clamp(dot(light, light) * 0.45, 0.0, 1.0));
            break;
        }
        case 1: { // six-armed crystal
            float r = length(q) * 2.0;
            float a = atan2(q.y, q.x);
            float arm = pow(abs(cos(a * 3.0)), 10.0);
            float edge = 0.32 + 0.68 * arm;
            float star = 1.0 - smoothstep(edge - 0.22, edge, r);
            float core = 1.0 - smoothstep(0.18, 0.42, r);
            alpha = max(star * 0.9, core);
            break;
        }
        case 2: { // snow pile column, params.xy = top height at left/right edge
            float y = input.uv.y * input.size.y;
            float top = lerp(input.params.x, input.params.y, input.uv.x);
            alpha = clamp((top - y) / 0.9, 0.0, 1.0) * smoothstep(0.2, 1.6, top);
            float depth = clamp((top - y) / max(top, 1.0), 0.0, 1.0);
            float rim = 1.0 - smoothstep(0.0, 2.2, top - y);
            rgb = lerp(float3(0.93, 0.96, 1.0), float3(0.78, 0.84, 0.93), depth * 0.85);
            rgb = lerp(rgb, (1.0).xxx, rim * 0.8);
            break;
        }
        case 3: { // rounded rectangle, params.x = corner radius in points
            float2 p = q * input.size;
            float d = roundedRect(p, input.size * 0.5, min(input.params.x, min(input.size.x, input.size.y) * 0.5));
            alpha = aa(d);
            break;
        }
        case 4: { // C9 or C7 bulb, socket at +y, tip at -y; params.x = brightness, params.y = 1 for C7
            float x = q.x * 2.0;
            float t = clamp(0.5 - q.y, 0.0, 1.0);
            float c9 = (0.36 + 0.5 * sin(3.14159 * pow(max(t, 1e-6), 0.7))) * (1.0 - 0.75 * t * t * t);
            float c7 = (0.32 + 0.6 * sin(3.14159 * sqrt(t))) * (1.0 - 0.92 * t * t);
            float w = lerp(c9, c7, input.params.y);
            float d = (abs(x) - w) * input.size.x * 0.5;
            alpha = aa(d) * aa((t - 0.995) * input.size.y);
            float across = clamp(abs(x) / max(w, 0.05), 0.0, 1.0);
            float on = input.params.x;
            // Lit coloured glass is pale where the light comes through and
            // deeper towards the edge, where it passes through more glass.
            float edge = across * across;
            float3 deep = rgb * rgb * 0.9;
            float3 lit = lerp(lerp(rgb, (1.0).xxx, 0.28), deep, edge * 0.85);
            float3 dark = lerp(rgb * 0.26 + 0.025, rgb * 0.1, edge);
            float3 glass = lerp(dark, lit, on);
            // C9 glass is moulded with vertical ridges.
            float ridge = 0.5 + 0.5 * cos(x / max(w, 0.05) * 3.14159 * 3.0);
            glass *= 1.0 + (ridge - 0.5) * lerp(0.10, 0.16, on);
            // The filament glows orange when dimmed and warm white when on.
            float3 filament = lerp(float3(1.0, 0.55, 0.22), float3(1.0, 0.97, 0.9), on);
            float core = exp(-across * across * 3.0) * exp(-sq((t - 0.36) * 3.2));
            glass = lerp(glass, filament, clamp(core * on * on * 0.9, 0.0, 1.0));
            glass += smoothstep(0.82, 1.0, across) * lerp(0.05, 0.12, on) * lerp((1.0).xxx, rgb, 0.4);
            float streak = exp(-sq((x + 0.38) * 6.0) - sq((t - 0.42) * 2.4));
            float dot2 = exp(-sq((x - 0.28) * 9.0) - sq((t - 0.7) * 9.0));
            rgb = glass + streak * 0.42 + dot2 * 0.18;
            break;
        }
        case 7: { // fairy LED; params.x = brightness
            float d = length(q) * 2.0;
            alpha = aa((d - 1.0) * input.size.x * 0.5);
            float on = input.params.x;
            float core = exp(-d * d * 6.0);
            float3 lit = lerp(rgb, rgb * rgb, d * d * 0.6);
            rgb = lerp(rgb * 0.25 + 0.04, lit, on);
            rgb = lerp(rgb, (1.0).xxx, core * on * 0.9);
            break;
        }
        case 8: { // glass globe; params.x = brightness
            float2 p = q * 2.0;
            float d = length(p);
            alpha = aa((d - 1.0) * input.size.x * 0.5);
            float on = input.params.x;
            float edge = d * d;
            float3 lit = lerp(lerp(rgb, (1.0).xxx, 0.3), rgb * rgb * 0.9, edge * 0.8);
            float3 dark = lerp(rgb * 0.22 + 0.03, rgb * 0.09, edge);
            rgb = lerp(dark, lit, on);
            float3 filament = lerp(float3(1.0, 0.55, 0.22), float3(1.0, 0.97, 0.9), on);
            float2 c = p - float2(0.0, 0.25);
            rgb = lerp(rgb, filament, clamp(exp(-dot(c, c) * 5.0) * on * on * 0.85, 0.0, 1.0));
            rgb += smoothstep(0.8, 1.0, d) * lerp(0.06, 0.14, on) * lerp((1.0).xxx, rgb, 0.4);
            float2 h = p - float2(-0.4, 0.42);
            rgb += exp(-(h.x * h.x * 14.0 + h.y * h.y * 30.0)) * 0.6;
            break;
        }
        case 5: { // additive glow, params.x = intensity
            float d = length(q) * 2.0;
            float g = exp(-d * d * 4.0) * input.params.x;
            return float4(rgb * g * input.color.a, 0.0);
        }
        case 9: { // glow on its own, for fireworks; params.x = intensity
            // Kind 5 writes alpha 0 and only adds light on top of other sprites.
            // On a transparent window a compositor may drop such pixels, so this
            // one carries its brightest channel as alpha.
            float d = length(q) * 2.0;
            float g = exp(-d * d * 4.0) * input.params.x;
            float3 c = rgb * g * input.color.a;
            float a = clamp(max(c.r, max(c.g, c.b)), 0.0, 1.0);
            return float4(min(c, a.xxx), a);
        }
        case 6: { // four-point sparkle
            float2 p = abs(q * 2.0);
            float cross = max(1.0 - smoothstep(0.0, 0.12, p.x) , 0.0) * (1.0 - p.y)
                        + max(1.0 - smoothstep(0.0, 0.12, p.y), 0.0) * (1.0 - p.x);
            float core = exp(-dot(p, p) * 18.0);
            alpha = clamp(cross + core, 0.0, 1.0);
            break;
        }
        case 10: { // shaded tube along x (cable, socket); params.x = corner radius, params.y = ridges
            float2 p = q * input.size;
            float r = min(input.params.x, min(input.size.x, input.size.y) * 0.5);
            alpha = aa(roundedRect(p, input.size * 0.5, r));
            // Round cross-section lit from above-left.
            float v = q.y * 2.0;
            float shade = 0.62 + 0.5 * sqrt(max(0.0, 1.0 - v * v)) - 0.18 * v;
            float hi = exp(-sq((v - 0.42) * 4.0)) * 0.22;
            if (input.params.y > 0.0) {
                shade *= 0.86 + 0.14 * step(0.5, frac(input.uv.x * input.params.y));
            }
            rgb = rgb * shade + hi;
            break;
        }
        case 12: { // Edison bulb: clear tinted glass, glowing filament; params.x = brightness
            float2 p = q * input.size;
            float W = input.size.x, H = input.size.y;
            float R = W * 0.5;
            float cy = -H * 0.5 + R;
            float globe = length(p - float2(0.0, cy)) - R;
            float neck = roundedRect(p - float2(0.0, (H * 0.5 + cy) * 0.5),
                                     float2(W * 0.2, (H * 0.5 - cy) * 0.5), W * 0.08);
            float k = W * 0.3;
            float h = clamp(0.5 + 0.5 * (neck - globe) / k, 0.0, 1.0);
            float body = lerp(neck, globe, h) - k * h * (1.0 - h);
            float inside = aa(body);
            float on = input.params.x;
            float rim = 1.0 - smoothstep(0.0, W * 0.16, -body);

            // Hairpin filament: two supports and a wavy coil across the globe.
            float fx = clamp(p.x, -R * 0.55, R * 0.55);
            float coilY = cy + R * 0.12 * sin(fx / R * 3.14159 * 4.0);
            float coil = length(p - float2(fx, coilY));
            float2 a0 = float2(R * 0.55 * sign(p.x), cy);
            float2 a1 = float2(W * 0.1 * sign(p.x), H * 0.5 - W * 0.15);
            float2 ab = a1 - a0;
            float support = length(p - (a0 + ab * clamp(dot(p - a0, ab) / dot(ab, ab), 0.0, 1.0)));
            float3 hot = lerp(float3(1.0, 0.42, 0.1), float3(1.0, 0.86, 0.58), on);
            hot = lerp(hot, rgb, 0.3);
            float wire = exp(-coil * coil / 0.35) * on + exp(-coil * coil / 6.0) * on * on * 0.55;
            float3 rgbOut = hot * wire;
            float aOut = clamp(wire, 0.0, 1.0);
            float supportA = exp(-support * support / 0.2) * 0.55 * inside;
            rgbOut += float3(0.45, 0.42, 0.38) * supportA * (1.0 - aOut);
            aOut = max(aOut, supportA);

            float3 tint = lerp(rgb * 0.45, lerp(rgb, hot, 0.5), on);
            float glow = exp(-dot(p - float2(0.0, cy), p - float2(0.0, cy)) / (R * R * 0.6)) * on;
            float glassA = inside * (0.16 + 0.22 * on + rim * 0.45 + glow * 0.35);
            float3 glassRGB = (tint + glow * hot * 0.6 + rim * 0.12) * glassA;
            float2 hl = (p - float2(-R * 0.45, cy + R * 0.3)) / R;
            float spec = exp(-(hl.x * hl.x * 40.0 + hl.y * hl.y * 9.0)) * inside * 0.7;
            float3 outRGB = rgbOut * inside + glassRGB * (1.0 - aOut * inside) + spec;
            float outA = clamp(aOut * inside + glassA * (1.0 - aOut * inside) + spec, 0.0, 1.0);
            return float4(outRGB, outA) * input.color.a;
        }
        case 11: { // soft contact shadow; params.x = opacity
            float d = length(q) * 2.0;
            float a = exp(-d * d * 3.0) * input.params.x * input.color.a;
            return float4(0.0, 0.0, 0.0, a);
        }
        }
        float a = alpha * input.color.a;
        return float4(rgb * a, a);
    }
    """;
}

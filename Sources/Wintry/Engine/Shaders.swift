// Compiled at launch with MTLDevice.makeLibrary(source:), so `swift build`
// needs no Metal toolchain. Compilation takes a few milliseconds once.
enum Shaders {
    static let source = """
    #include <metal_stdlib>
    using namespace metal;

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

    struct VOut {
        float4 position [[position]];
        float2 uv;
        float2 size;
        float4 color;
        float4 params;
        uint kind [[flat]];
    };

    vertex VOut spriteVertex(uint vid [[vertex_id]],
                             uint iid [[instance_id]],
                             const device Sprite *sprites [[buffer(0)]],
                             constant Uniforms &u [[buffer(1)]]) {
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

    static float roundedRect(float2 p, float2 extent, float r) {
        float2 q = abs(p) - extent + r;
        return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
    }

    fragment float4 spriteFragment(VOut in [[stage_in]]) {
        float2 q = in.uv - 0.5;
        float alpha = 0.0;
        float3 rgb = in.color.rgb;

        switch (in.kind) {
        case 0: { // soft flake, shaded like a small ball of snow
            float d = length(q) * 2.0;
            alpha = 1.0 - smoothstep(in.params.x, 1.0, d);
            float2 light = q * 2.0 - float2(-0.3, 0.35);
            rgb *= mix(1.0, 0.78, clamp(dot(light, light) * 0.45, 0.0, 1.0));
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
            float y = in.uv.y * in.size.y;
            float top = mix(in.params.x, in.params.y, in.uv.x);
            alpha = clamp((top - y) / 0.9, 0.0, 1.0) * smoothstep(0.2, 1.6, top);
            float depth = clamp((top - y) / max(top, 1.0), 0.0, 1.0);
            float rim = 1.0 - smoothstep(0.0, 2.2, top - y);
            rgb = mix(float3(0.93, 0.96, 1.0), float3(0.78, 0.84, 0.93), depth * 0.85);
            rgb = mix(rgb, float3(1.0), rim * 0.8);
            break;
        }
        case 3: { // rounded rectangle, params.x = corner radius in points
            float2 p = q * in.size;
            float d = roundedRect(p, in.size * 0.5, min(in.params.x, min(in.size.x, in.size.y) * 0.5));
            alpha = aa(d);
            break;
        }
        case 4: { // C9 bulb, socket at +y, tip at -y; params.x = brightness
            float x = q.x * 2.0;
            float t = clamp(0.5 - q.y, 0.0, 1.0);
            float w = (0.36 + 0.5 * sin(3.14159 * pow(t, 0.7))) * (1.0 - 0.75 * t * t * t);
            float d = (abs(x) - w) * in.size.x * 0.5;
            alpha = aa(d) * aa((t - 0.995) * in.size.y);
            float across = clamp(abs(x) / max(w, 0.05), 0.0, 1.0);
            float on = in.params.x;
            float core = exp(-across * across * 2.2) * exp(-pow((t - 0.42) * 2.6, 2.0));
            float rim = smoothstep(0.55, 1.0, across);
            float3 glass = mix(rgb * 0.22 + 0.03, rgb * (0.7 + 0.35 * (1.0 - across)), on);
            glass = mix(glass, mix(rgb, float3(1.0, 0.97, 0.9), 0.55), core * on * 0.55);
            glass += rim * mix(0.06, 0.18, on) * mix(float3(1.0), rgb, 0.5);
            float spec = exp(-pow((x + 0.32) * 5.0, 2.0) - pow((t - 0.3) * 5.5, 2.0));
            rgb = glass + spec * 0.55;
            break;
        }
        case 7: { // fairy LED; params.x = brightness
            float d = length(q) * 2.0;
            alpha = aa((d - 1.0) * in.size.x * 0.5);
            float on = in.params.x;
            float core = exp(-d * d * 7.0);
            rgb = mix(rgb * 0.25 + 0.04, rgb, on);
            rgb = mix(rgb, float3(1.0), core * on * 0.85);
            break;
        }
        case 8: { // glass globe; params.x = brightness
            float2 p = q * 2.0;
            float d = length(p);
            alpha = aa((d - 1.0) * in.size.x * 0.5);
            float on = in.params.x;
            float inner = exp(-d * d * 2.5);
            float rim = smoothstep(0.65, 1.0, d);
            rgb = mix(rgb * 0.2 + 0.03, rgb * (0.65 + 0.45 * inner), on);
            rgb += rim * 0.16 * mix(float3(1.0), rgb, 0.4);
            float spec = exp(-dot(p - float2(-0.38, 0.42), p - float2(-0.38, 0.42)) * 18.0);
            rgb += spec * 0.7;
            break;
        }
        case 5: { // additive glow, params.x = intensity
            float d = length(q) * 2.0;
            float g = exp(-d * d * 4.0) * in.params.x;
            return float4(rgb * g * in.color.a, 0.0);
        }
        case 6: { // four-point sparkle
            float2 p = abs(q * 2.0);
            float cross = max(1.0 - smoothstep(0.0, 0.12, p.x) , 0.0) * (1.0 - p.y)
                        + max(1.0 - smoothstep(0.0, 0.12, p.y), 0.0) * (1.0 - p.x);
            float core = exp(-dot(p, p) * 18.0);
            alpha = clamp(cross + core, 0.0, 1.0);
            break;
        }
        }
        float a = alpha * in.color.a;
        return float4(rgb * a, a);
    }
    """
}

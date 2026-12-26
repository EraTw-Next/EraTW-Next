#nullable enable
using System;
using System.Runtime.InteropServices;
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>Moonlit lake for the title shell. A single cached quad, with no gameplay clock or assets.</summary>
internal sealed partial class LoadingLandscape : Control
{
    private static readonly StringName Seconds = new("seconds");
    private readonly ShaderMaterial _ink = new();
    private double _seconds;

    public LoadingLandscape()
    {
        Name = "LoadingLandscape";
        MouseFilter = MouseFilterEnum.Ignore;
        FocusMode = FocusModeEnum.None;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Resized += QueueRedraw;
        VisibilityChanged += SyncVisibility;
    }

    public override void _Ready() => SyncVisibility();

    private void Prepare()
    {
        _ink.Shader = new Shader { Code = Landscape };
        _ink.SetShaderParameter("ridges", PaintRidges());
        _ink.SetShaderParameter("paper", PaintPaper());
        Material = _ink;
    }

    private void SyncVisibility() => SetProcess(IsVisibleInTree());

    public override void _Process(double delta)
    {
        _seconds += delta;
        _ink.SetShaderParameter(Seconds, (float)_seconds);
    }

    public override void _Draw()
    {
        if (Size.X <= 0 || Size.Y <= 0) return;
        if (Material is null) Prepare();
        _ink.SetShaderParameter("extent", Size);
        DrawRect(new Rect2(Vector2.Zero, Size), Colors.White);
    }

    // The first row holds the silhouettes; the second holds broad slopes, so the bank
    // of mist crosses rough peaks without repeating each peak as a vertical streak.
    private static ImageTexture PaintRidges()
    {
        const int width = 2048;
        var heights = new float[width * 4 * 2];
        Add(0, .032f, [.45f,.49f,.41f,.38f,.46f,.43f,.34f,.39f,.48f,.37f,.44f,.51f,.49f,.44f,.29f,.38f,.31f]);
        Add(1, .019f, [.39f,.43f,.51f,.50f,.42f,.48f,.46f,.52f,.55f,.50f,.57f,.59f,.55f,.49f,.53f,.43f,.36f]);
        Add(2, .014f, [.49f,.57f,.54f,.59f,.61f,.55f,.52f,.56f,.59f,.635f,.646f,.67f,.67f,.667f,.65f,.576f,.499f]);
        Add(3, .011f, [.66f,.71f,.73f,.78f,.82f,.87f,.93f,1.02f,1.06f,1.09f,1.1f,1.08f,1.08f,.95f,.88f,.80f,.73f]);
        using var strip = Image.CreateFromData(width, 2, false, Image.Format.Rgbaf, MemoryMarshal.AsBytes(heights.AsSpan()));
        return ImageTexture.CreateFromImage(strip);

        void Add(int layer, float relief, ReadOnlySpan<float> points)
        {
            for (int i = 0; i < width; i++)
            {
                float x = i * (points.Length - 1f) / width;
                int j = (int)x;
                float y = Mathf.Lerp(points[j], points[j + 1], x - j);
                heights[(width + i) * 4 + layer] = y;
                float f = 4.85f * x + layer * 18.27f + .6f * MathF.Cos(x * 4.4f);
                for (float a = relief; a > .0006f; a *= .547f)
                {
                    y += a * (.58f * MathF.Sin(f) + .42f * MathF.Sin(1.71f * f));
                    f = 2.37f * f + 4.19f;
                }
                heights[i * 4 + layer] = y;
            }
        }
    }

    // Fixed quadratic interference tile. The same small field gives grain, cloud and ripple detail.
    private static ImageTexture PaintPaper()
    {
        const int side = 128;
        var data = new byte[side * side];
        for (int y = 0; y < side; y++)
        for (int x = 0; x < side; x++)
            data[y * side + x] = (byte)((x * (37 * x + 71 * y + 53) + y * (19 * y + 107)) & 255);
        using var tile = Image.CreateFromData(side, side, false, Image.Format.R8, data);
        return ImageTexture.CreateFromImage(tile);
    }

    private const string Landscape = """
        shader_type canvas_item;
        render_mode unshaded;

        uniform sampler2D ridges : repeat_disable, filter_linear;
        uniform sampler2D paper : repeat_enable, filter_linear;
        uniform vec2 extent;
        uniform float seconds;
        varying vec2 uv;

        void vertex() {
            uv = VERTEX / extent;
        }

        float ink(vec2 p) {
            return texture(paper, p / 128.0).r;
        }

        float wash(vec2 p) {
            return 0.55 * ink(p) + 0.3 * ink(2.1 * p + 15.0) + 0.15 * ink(5.7 * p);
        }

        // A little lacquered torii and its reflection at the edge of the lake.
        vec3 gate(vec3 col, vec2 p, float aa) {
            float post = p.x - 0.041 + p.y * 0.035;
            float crown = p.y - 0.127 - 1.66 * p.x * p.x;
            float beam = max(p.x - 0.06, abs(p.y - 0.098) - 0.0035);
            float cap = max(p.x - 0.082, abs(crown) - 0.0055);
            float pillars = max(abs(post) - 0.006, abs(p.y - 0.06) - 0.064);
            float panel = max(p.x - 0.006, abs(p.y - 0.112) - 0.012);
            float wood = min(min(beam, pillars), min(panel, cap + 0.002));
            col = mix(col, vec3(0.38,0.09,0.073), 1.0 - smoothstep(-aa, aa, wood));
            float rim = min(max(wood, abs(post + 0.004) - 0.0015), beam + 0.002);
            col = mix(col, vec3(0.82,0.27,0.15), 1.0 - smoothstep(-aa, aa, rim));
            float roof = max(p.x - 0.087, abs(crown - 0.007) - 0.004);
            float base = max(abs(post) - 0.008, p.y - 0.01);
            return mix(col, vec3(0.044,0.061,0.078), 1.0 - smoothstep(-aa, aa, min(roof, base)));
        }

        void fragment() {
            float aa = 0.75 * fwidth(uv.y);
            float aspect = extent.x / extent.y;
            vec2 p = (uv - vec2(0.706,0.285)) * vec2(aspect,1.0);
            float moon = length(p);
            float scale = min(1.0, aspect);
            float radius = 0.111 * scale;
            float halo = exp(-4.9 * moon);
            float grain = ink(FRAGCOORD.xy) - 0.5;
            vec3 silver = vec3(0.74,0.88,0.92);
            vec3 night = vec3(0.023,0.047,0.085);
            vec3 col = mix(night, vec3(0.28,0.46,0.54), smoothstep(-0.05,0.55,uv.y));
            col += silver * (0.78 * halo + 0.15 * exp(-60.0 * abs(moon - radius)));

            if (moon < radius + aa) {
                float maria = wash(p * (42.0 / scale) + 8.0);
                vec3 light = vec3(1.0,0.989,0.896) - vec3(0.145,0.106,0.067) * maria;
                col = mix(col, light, 1.0 - smoothstep(radius - aa,radius + aa,moon));
            }

            if (uv.y < 0.45) {
                vec2 stars = p * 17.0;
                vec2 tile = floor(stars);
                vec2 center = vec2(ink(tile + 0.5), ink(tile + 43.5));
                float twinkle = 0.66 + 0.34 * sin(seconds * 1.09 + 42.0 * center.y);
                float star = length(fract(stars) - (center * 0.88 + 0.06));
                col += silver * twinkle * exp(-68.0 * star) * smoothstep(0.21,0.36,moon)
                     * (1.0 - smoothstep(0.32,0.45,uv.y));
            }

            // Thin clouds move across the moon. Broader, slower mist settles between the ridges.
            vec2 wind = vec2(0.18 * seconds, 0.0);
            vec2 sky = p * vec2(3.4,25.0) - wind;
            float clouds = wash(sky + ink(sky * 0.4) * 0.9);
            float veil = smoothstep(0.45,0.82,clouds) * smoothstep(0.0,0.31,uv.y);
            col = mix(col, vec3(0.17,0.315,0.41) + 0.38 * halo, 0.58 * veil);

            float water = uv.y - 0.708;
            float drift = 0.0;
            float wave = 0.0;
            if (water > 0.0) {
                vec2 q = vec2(26.0 * p.x, 151.0 * sqrt(water + 0.012));
                wave = ink(q + wind * 4.0) + ink(q * 1.74 - vec2(0.0,seconds * 0.55)) - 1.0;
                drift = wave * (0.005 + 0.145 * water);
            }
            float slope = min(1.0,0.68 * aspect);
            float x = uv.x + drift * 0.47;
            vec3 horizon = vec3(0.445,0.539,0.651);
            vec3 hills = mix(horizon,texture(ridges,vec2(x,0.25)).xyz,slope);
            vec3 valley = mix(horizon,texture(ridges,vec2(x,0.75)).xyz,slope);
            float y = 0.708 - abs(water) + drift;
            vec2 cloud = vec2(4.3 * p.x + 6.0 * y, 41.0 * y + 0.49 * p.x) - wind * 0.42;
            vec2 swirls = mat2(vec2(0.8,0.6),vec2(-0.6,0.8)) * cloud;
            float mist = wash(swirls + wash(cloud * 0.37) * 1.94);
            float rock = wash(vec2(uv.x * 107.0 + 37.0 * y,y * 36.0 - 75.0 * uv.x));
            float glow = 0.2 + 0.69 * exp(-2.5 * abs(p.x));
            vec3 air = silver * glow * (0.68 + 0.45 * mist);
            for (int i = 0; i < 3; i++) {
                float depth = y - hills[i];
                float plane = float(i);
                vec3 top = mix(night, air, 0.53 - plane * 0.242 + 0.145 * rock);
                float fog = smoothstep(0.0,0.14,y - valley[i] + mist * 0.092 - 0.038);
                vec3 ridge = mix(top,air,fog * (0.75 - 0.12 * plane));
                float edge = clamp(0.55 * fwidth(depth),0.00015,0.004);
                col = mix(col,ridge,smoothstep(-edge,edge,depth));
            }

            if (water > 0.0) {
                col = mix(night,col,0.44 - water);
                float glint = exp(-abs(p.x + 2.05 * drift) / (0.033 + water * 0.15));
                col += silver * (0.052 * wave + glint * (0.32 + 0.55 * wave + 0.68 * smoothstep(0.34,0.72,wave)));
            }

            if (abs(water) < 0.075) {
                vec2 village = vec2(63.0 * (p.x + drift * 0.58), (y - 0.691) * 93.0);
                vec2 row = vec2(floor(village.x),0.0);
                float lamps = ink(row + 0.5) * smoothstep(0.13,0.21,abs(p.x)) * ink(row * 0.23 + 9.5);
                vec2 offset = vec2(fract(village.x) - 0.5, village.y + 1.27 * ink(row + 14.5));
                offset.x += (ink(row + 15.5) - 0.5) * 0.36;
                float lamp = exp(-6.0 * length(offset)) * (1.0 - smoothstep(0.24,0.5,abs(fract(village.x) - 0.5)));
                col += vec3(1.0,0.67,0.31) * lamp * smoothstep(0.19,0.51,lamps) * (water > 0.0 ? 0.36 : 1.0);
            }

            vec2 shrine = vec2((uv.x - 0.85) * aspect, -water) / scale;
            shrine.y += 0.038;
            if (shrine.y < 0.0) shrine.x += drift * 1.35;
            if (abs(shrine.x) < 0.095 && abs(shrine.y) < 0.16) {
                vec3 red = gate(col,abs(shrine),aa / scale);
                col = mix(col,red,shrine.y > 0.0 ? 1.0 : 0.38 + wave * 0.27);
            }
            col = mix(col,night * 0.72,smoothstep(-aa,aa,uv.y - texture(ridges, vec2(uv.x,0.25)).w));

            // Fireflies on the dark bank, a few warm points in the distance.
            vec2 cell = vec2(p.x,p.y - 0.36) * vec2(8.0,14.0) - wind * 0.7;
            vec2 id = floor(cell);
            float phase = ink(id + 0.5);
            vec2 center = vec2(phase,ink(id + 37.5)) * 0.58 + 0.21;
            center.y += sin(phase * 23.0 + seconds * 0.91) * 0.115;
            float d = length((fract(cell) - center) * vec2(1.0,0.57));
            float bounds = max(abs(fract(cell.x) - 0.5),abs(fract(cell.y) - 0.5));
            float fire = (1.0 - smoothstep(0.05,0.27,abs(p.y - 0.36))) * max(0.0,sin(seconds + phase * 45.0));
            col += vec3(1.0,0.49,0.19) * fire * (1.0 - smoothstep(0.41,0.5,bounds)) * (0.25 * exp(-29.0 * d) + exp(-116.0 * d));

            // Leave ink-dark margins for the actual title and progress controls.
            float reveal = smoothstep(0.12,0.68,uv.x) * (1.0 - smoothstep(0.81,1.01,uv.y));
            col = mix(night,col,0.18 + 0.82 * reveal);
            COLOR *= vec4(col + grain * 0.028, 1.0);
        }
        """;
}

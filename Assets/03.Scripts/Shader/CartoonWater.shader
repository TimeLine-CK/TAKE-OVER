Shader "TAKEOVER/CartoonWater"
{
    Properties
    {
        _ShallowColor ("Shallow Color", Color) = (0.12, 0.58, 0.62, 0.88)
        _DeepColor ("Deep Color", Color) = (0.025, 0.19, 0.27, 0.94)
        _FoamColor ("Foam Color", Color) = (0.68, 0.96, 0.91, 1)
        _WaveHeight ("Wave Height", Range(0, 0.15)) = 0.055
        _WaveSpeed ("Wave Speed", Float) = 1.3
        _FoamWidth ("Foam Width", Range(0.005, 0.1)) = 0.028
        _WaterSize ("Water Size", Vector) = (8, 2, 0, 0)
        _DepthAbsorption ("Depth Absorption", Range(0.05, 1.5)) = 0.38
        _BackWaveOpacity ("Back Wave Opacity", Range(0, 1)) = 0.55
        _CausticsStrength ("Caustics Strength", Range(0, 1)) = 0.24
        _LightRayStrength ("Light Ray Strength", Range(0, 1)) = 0.22
        _BubbleStrength ("Bubble Strength", Range(0, 1)) = 0.22
        _OutlineStrength ("Surface Meniscus Shade", Range(0, 1)) = 0.32
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 world : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
            float4 _ShallowColor;
            float4 _DeepColor;
            float4 _FoamColor;
            float4 _WaterSize;
            float _WaveHeight;
            float _WaveSpeed;
            float _FoamWidth;
            float _DepthAbsorption;
            float _BackWaveOpacity;
            float _CausticsStrength;
            float _LightRayStrength;
            float _BubbleStrength;
            float _OutlineStrength;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(world);
                output.uv = input.uv;
                output.world = world.xy;
                return output;
            }

            float WaterHash(float2 cell)
            {
                float3 hash = frac(cell.xyx * float3(0.1031, 0.11369, 0.13787));
                hash += dot(hash, hash.yzx + 19.19);
                return frac((hash.x + hash.y) * hash.z);
            }

            float WaterNoise(float coord)
            {
                float cell = floor(coord);
                float blend = smoothstep(0.0, 1.0, frac(coord));
                return lerp(WaterHash(float2(cell, 7.0)), WaterHash(float2(cell + 1.0, 7.0)), blend);
            }

            float WaterBand(float coord, float start, float end, float aa)
            {
                return smoothstep(start - aa, start + aa, coord)
                    - smoothstep(end - aa, end + aa, coord);
            }

            float WaterCaustics(float2 world, float dist, float t)
            {
                // 교차하는 두 좌표장을 구부려 셀 크기와 모양에 변화를 준다.
                float2 grid = float2(world.x + world.y * 0.31, world.y - world.x * 0.28);
                float2 warp = sin(grid.yx * float2(5.3, 4.1) + t * float2(0.46, -0.37)) * 0.29
                    + sin(grid * float2(2.7, 3.4) + t * float2(-0.31, 0.26)) * 0.18;
                float2 cells = grid * float2(2.15, 2.75) + warp;
                float2 edge = abs(frac(cells) - 0.5);
                float2 aa = max(fwidth(cells) * 0.5, 0.001);
                float width = lerp(0.025, 0.065, 1.0 - smoothstep(0.15, 2.6, dist));
                float2 lines = 1.0 - smoothstep(0.0, width + aa, edge);
                lines *= saturate(width / aa);
                float pulse = 0.42 + 0.58 * smoothstep(-0.7, 0.85,
                    sin(dot(grid, float2(7.1, -5.2)) - t * 0.68 + warp.x * 2.4));
                float fade = smoothstep(0.07, 0.25, dist) * (1.0 - smoothstep(0.55, 2.6, dist));
                return max(lines.x, lines.y) * pulse * fade;
            }

            float WaterShimmer(float2 world, float dist, float2 pixel, float t)
            {
                float2 cellSize = float2(0.92, 0.19);
                float row = floor(world.y / cellSize.y);
                float rowSeed = WaterHash(float2(row, 11.0));
                float flow = world.x - t * lerp(-0.17, 0.24, rowSeed) + rowSeed * cellSize.x;
                float2 grid = float2(flow, world.y) / cellSize;
                float2 cell = floor(grid);
                float seed = WaterHash(cell + float2(17.0, -4.0));
                float2 center = float2(lerp(0.36, 0.64, seed),
                    lerp(0.24, 0.76, WaterHash(cell + 23.0)));
                float2 delta = abs((frac(grid) - center) * cellSize);
                float halfLength = lerp(0.042, 0.20, seed * seed);
                float radius = lerp(0.005, 0.013, seed);
                float streak = length(float2(max(delta.x - halfLength, 0.0), delta.y));
                float aa = max(pixel.x, pixel.y);
                float shape = 1.0 - smoothstep(max(radius - aa, 0.0), radius + aa, streak);
                float fade = smoothstep(0.12, 0.23, dist) * (1.0 - smoothstep(0.60, 1.1, dist));
                return step(0.48, seed) * shape * saturate(radius / aa) * fade;
            }

            float WaterBubbles(float2 world, float dist, float2 pixel, float t)
            {
                float2 cellSize = float2(0.53, 0.72);
                float2 grid = (world - float2(0.0, t * 0.12)) / cellSize;
                float2 cell = floor(grid);
                float seed = WaterHash(cell + float2(-11.0, 41.0));
                float phase = WaterHash(cell + 9.0) * 6.2831853;
                float2 center = float2(lerp(0.25, 0.75, seed) + sin(t * 1.1 + phase) * 0.08,
                    lerp(0.20, 0.80, WaterHash(cell + 37.0)));
                float radius = lerp(0.010, 0.025, WaterHash(cell + 53.0));
                float circle = length((frac(grid) - center) * cellSize);
                float aa = max(pixel.x, pixel.y);
                float outer = 1.0 - smoothstep(max(radius - aa, 0.0), radius + aa, circle);
                float inner = 1.0 - smoothstep(max(radius * 0.53 - aa, 0.0), radius * 0.53 + aa, circle);
                float shape = outer - inner * step(0.70, seed) * 0.9;
                float fade = smoothstep(0.08, 0.36, dist) * (1.0 - smoothstep(1.5, 4.5, dist));
                return step(0.61, seed) * shape * saturate(radius / aa) * fade;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float height = max(_WaterSize.y, 0.001);
                float t = _Time.y * _WaveSpeed;
                float x = input.world.x;
                float2 pixel = max(fwidth(input.world) * 0.5, 0.0005);
                float amplitude = min(max(_WaveHeight, 0.0) * 1.45, height * 0.22);

                // Quad 상단에서 아래로 잰 오프셋에 여유를 두어 두 파도의 마루를 보존한다.
                float frontWave = saturate(0.5 + 0.5 * (
                    sin(x * 1.35 - t * 0.82) * 0.49 + sin(x * 2.9 + t * 0.53) * 0.28
                    + sin(x * 5.7 - t * 1.23) * 0.16 + sin(x * 9.3 + t * 0.71) * 0.07));
                float crest = smoothstep(0.54, 0.96, frontWave);
                frontWave -= 0.28 * frontWave * (1.0 - frontWave);
                float backWave = saturate(0.5 + 0.5 * (
                    sin(x * 1.61 - t * 0.54 + 1.9) * 0.63 + sin(x * 3.7 + t * 0.36) * 0.25
                    + sin(x * 6.4 - t * 0.94 + 0.8) * 0.12));
                float fromTop = (1.0 - input.uv.y) * height;
                float distFromSurface = fromTop - amplitude * lerp(0.14, 0.92, 1.0 - frontWave);
                float backDist = fromTop - amplitude * lerp(0.10, 0.69, 1.0 - backWave);
                float aa = max(fwidth(distFromSurface) * 0.5, 0.0005);
                float backAA = max(fwidth(backDist) * 0.5, 0.0005);
                float frontMask = smoothstep(-aa, aa, distFromSurface);
                float backMask = smoothstep(-backAA, backAA, backDist);
                float dist = max(distFromSurface, 0.0);

                float depthFactor = 1.0 - exp(-dist * _DepthAbsorption);
                float relativeDepth = saturate(dist / height);
                float depth = lerp(depthFactor, smoothstep(0.0, 1.0, relativeDepth), 0.52);
                float3 color = lerp(_ShallowColor.rgb, _DeepColor.rgb, depth);
                float contact = 1.0 - smoothstep(0.0, 0.35, input.uv.y * height);
                color = lerp(color, _DeepColor.rgb * 0.66, contact * 0.42);

                float rayCoord = x + dist * 0.36;
                float rayShape = smoothstep(0.35, 0.86, WaterNoise(rayCoord * 1.23 - t * 0.15));
                float rayBreakup = smoothstep(0.14, 0.83, WaterNoise(rayCoord * 2.91 + t * 0.09 + 5.6));
                float rays = rayShape * rayBreakup * exp(-dist * 0.48) * _LightRayStrength;
                float3 lightTint = lerp(_ShallowColor.rgb, _FoamColor.rgb, 0.5);
                color += lightTint * rays * 0.65;
                color = lerp(color, lightTint, WaterCaustics(input.world, dist, t) * _CausticsStrength);
                color = lerp(color, _FoamColor.rgb, WaterShimmer(input.world, dist, pixel, t) * 0.23);
                color = lerp(color, lightTint, WaterBubbles(input.world, dist, pixel, t) * _BubbleStrength);

                float surfaceNoise = WaterNoise(x * 4.7 + t * 0.27);
                float foamWidth = _FoamWidth * (0.66 + 0.54 * crest + 0.38 * surfaceNoise);
                float foam = 1.0 - smoothstep(foamWidth - aa, foamWidth + aa, distFromSurface);
                float meniscus = WaterBand(distFromSurface, foamWidth + 0.002, foamWidth + 0.025, aa);
                float glow = smoothstep(0.04, 0.10, dist) * (1.0 - smoothstep(0.11, 0.45, dist));
                float rippleDepth = 0.13 + sin(x * 3.1 - t * 0.61) * 0.024 + surfaceNoise * 0.056;
                float ripple = WaterBand(distFromSurface, rippleDepth, rippleDepth + 0.013, aa);
                ripple *= smoothstep(0.40, 0.76, WaterNoise(x * 2.6 - t * 0.31));
                color = lerp(color, lightTint, glow * (0.18 + 0.13 * crest));
                color = lerp(color, _FoamColor.rgb, ripple * 0.36);
                color = lerp(color, _DeepColor.rgb * 0.65, meniscus * _OutlineStrength);
                color = lerp(color, _FoamColor.rgb, foam);

                // 한 번의 투명 블렌딩으로 겹침을 처리해 앞쪽 물의 알파 상한을 유지한다.
                float surfaceAlpha = min(_ShallowColor.a * 0.80, _DeepColor.a);
                float bodyAlpha = lerp(surfaceAlpha, _DeepColor.a, smoothstep(0.0, 2.8, dist));
                float frontAlpha = lerp(bodyAlpha, min(_FoamColor.a, _DeepColor.a), foam) * frontMask;
                float backAlpha = surfaceAlpha * _BackWaveOpacity * backMask * (1.0 - frontMask)
                    * smoothstep(0.0, 0.025, amplitude);
                float3 backColor = lerp(_DeepColor.rgb, _ShallowColor.rgb, 0.55);
                float backRim = 1.0 - smoothstep(0.010 - backAA, 0.010 + backAA, backDist);
                backColor = lerp(backColor, lightTint, backRim * 0.48);
                float alpha = frontAlpha + backAlpha;
                float3 blendedColor = (color * frontAlpha + backColor * backAlpha) / max(alpha, 0.0001);
                return half4(blendedColor, alpha);
            }
            ENDHLSL
        }
    }
}

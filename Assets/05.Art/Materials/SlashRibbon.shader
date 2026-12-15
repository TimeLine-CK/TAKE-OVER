Shader "TAKEOVER/SlashRibbon"
{
    Properties
    {
        _Emission("Emission", Range(0, 8)) = 2.1
        [HDR] _BodyColor("Body Color", Color) = (0.0392, 0.3608, 1, 1)
        [HDR] _BladeColor("Blade Color", Color) = (0.2196, 0.9098, 1, 1)
        [HDR] _EdgeColor("Edge Color", Color) = (1, 1, 1, 1)
        [HideInInspector] _Progress("Progress", Float) = 0
        [HideInInspector] _EffectAge("Effect Age", Float) = 0
        [HideInInspector] _Seed("Seed", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Tags
            {
                "LightMode" = "Universal2D"
            }
            Blend One OneMinusSrcAlpha
            Cull Off
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float3 layer : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float layer : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BodyColor;
                half4 _BladeColor;
                half4 _EdgeColor;
                float _Emission;
                float _Progress;
            CBUFFER_END

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                float travel = saturate((_Progress - 0.17) / 0.83);
                input.positionOS.xy += input.layer.yz * travel;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.layer = input.layer.x;
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float u = input.uv.x;
                float v = input.uv.y;
                if (input.layer > 1.5)
                {
                    float flash = smoothstep(0.17, 0.26, _Progress)
                        * (1 - smoothstep(0.38, 0.87, _Progress));
                    half3 spark = lerp(_BladeColor.rgb, _EdgeColor.rgb, 1 - abs(v * 2 - 1));
                    return half4(spark * (1 + _Emission * 0.55) * flash, flash);
                }

                float wind = step(0.5, input.layer);
                float sweep = smoothstep(0, 0.47, _Progress);
                float head = lerp(0.39, 1.03, sweep) - wind * 0.085;
                float tail = smoothstep(0.34, 1, _Progress) * (0.72 + wind * 0.12);
                float coverage = smoothstep(tail - 0.04, tail + 0.13, u)
                    * (1 - smoothstep(head - 0.075, head, u));
                float fade = 1 - smoothstep(0.34, 1, _Progress);
                float antialias = clamp(fwidth(v), 0.008, 0.12);
                float edges = smoothstep(0, antialias, v) * smoothstep(0, antialias, 1 - v);
                float lead = saturate(1 - 2.2 * (head - u));
                float core = smoothstep(0.41, 0.67, v) * (1 - smoothstep(0.77, 0.94, v));
                float outerEdge = smoothstep(0.87, 0.98, v);

                half4 tint = lerp(_BodyColor, _BladeColor, smoothstep(0.04, 0.49, v));
                tint = lerp(tint, _EdgeColor, core * (0.48 + 0.52 * lead));
                tint = lerp(tint, _BodyColor, outerEdge);
                float glow = _Emission * (0.12 + core * (0.23 + 0.30 * lead)) * (1 - outerEdge);
                half alpha = saturate(tint.a * coverage * edges * fade * lerp(1, 0.46, wind));
                return half4(tint.rgb * (1 + glow) * alpha, alpha);
            }
            ENDHLSL
        }
    }
}

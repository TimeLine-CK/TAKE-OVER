Shader "TakeOver/BackgroundBlur"
{
    Properties
    {
        [MainTexture] _MainTex ("Background", 2D) = "black" {}
        _BlurRadius ("Blur Radius", Float) = 2
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-1" "RenderType" = "Transparent" }

        HLSLINCLUDE
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _BlurRadius;
            float4 _MainTex_ST;
        CBUFFER_END

        half4 Blur(Varyings input, float2 axis)
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            uint width;
            uint height;
            _BlitTexture.GetDimensions(width, height);
            float2 texelSize = rcp(max(float2(width, height), 1.0));
            float2 offset = texelSize * _BlurRadius * axis;
            half4 value = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord) * 0.227027;
            value += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord + offset * 1.384615) * 0.316216;
            value += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord - offset * 1.384615) * 0.316216;
            value += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord + offset * 3.230769) * 0.070270;
            value += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord - offset * 3.230769) * 0.070270;
            return value;
        }
        ENDHLSL

        Pass
        {
            Name "Horizontal"
            Tags { "LightMode" = "BackgroundBlurHorizontal" }
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Fragment
            half4 Fragment(Varyings input) : SV_Target
            {
                return Blur(input, float2(1, 0));
            }
            ENDHLSL
        }

        Pass
        {
            Name "Vertical"
            Tags { "LightMode" = "BackgroundBlurVertical" }
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Fragment
            half4 Fragment(Varyings input) : SV_Target
            {
                return Blur(input, float2(0, 1));
            }
            ENDHLSL
        }

        Pass
        {
            Name "Composite"
            Tags { "LightMode" = "Universal2D" }
            Blend One OneMinusSrcAlpha
            Cull Off ZWrite Off ZTest LEqual
            HLSLPROGRAM
            #pragma vertex CompositeVertex
            #pragma fragment CompositeFragment

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct CompositeAttributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct CompositeVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            CompositeVaryings CompositeVertex(CompositeAttributes input)
            {
                CompositeVaryings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 CompositeFragment(CompositeVaryings input) : SV_Target
            {
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
            }
            ENDHLSL
        }
    }
}

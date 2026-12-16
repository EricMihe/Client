Shader "TB/2D/Scrolling Glow"
{
    Properties
    {
        [MainTexture] _MainTex ("流光纹理", 2D) = "white" {}
        [HDR] [MainColor] _Color ("流光发光颜色", Color) = (1,1,1,1)
        _ScrollSpeed ("滚动速度（横向、纵向）", Vector) = (0.2,0,0,0)
        _PulseSpeed ("脉冲速度", Float) = 0
        _PulseStrength ("脉冲强度", Range(0,1)) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "CanUseSpriteAtlas" = "False"
            "PreviewType" = "Plane"
        }

        Blend SrcAlpha One
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]

        Pass
        {
            Name "ScrollingGlow"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                float4 _ScrollSpeed;
                float _PulseSpeed;
                float _PulseStrength;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.color = input.color * _Color;
                output.uv = TRANSFORM_TEX(input.uv, _MainTex) + _Time.y * _ScrollSpeed.xy;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 color = SAMPLE_TEXTURE2D_GRAD(_MainTex, sampler_MainTex, frac(input.uv),
                    ddx(input.uv), ddy(input.uv)) * input.color;

                if (_PulseSpeed != 0 && _PulseStrength > 0)
                {
                    half pulse = 0.5h + 0.5h * sin(_Time.y * _PulseSpeed * 6.2831853);
                    color.rgb *= lerp(1.0h, pulse, saturate(_PulseStrength));
                }

                return color;
            }
            ENDHLSL
        }
    }
    Fallback Off
}

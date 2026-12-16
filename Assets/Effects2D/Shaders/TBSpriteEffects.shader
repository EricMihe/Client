Shader "TB/2D/Sprite Effects"
{
    Properties
    {
        [PerRendererData] [NoScaleOffset] _MainTex ("精灵纹理", 2D) = "white" {}
        _Color ("整体颜色", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("渲染器颜色", Color) = (1,1,1,1)
        _UVRect ("精灵纹理范围（最小值、最大值）", Vector) = (0,0,1,1)

        _FlashColor ("闪白颜色", Color) = (1,1,1,1)
        _FlashAmount ("闪白强度", Range(0,1)) = 0
        _Grayscale ("灰度强度", Range(0,1)) = 0
        _OutlineColor ("内描边颜色", Color) = (0,1,1,1)
        _OutlineWidth ("内描边宽度（纹理像素）", Range(0,8)) = 0

        _DissolveAmount ("溶解进度", Range(0,1)) = 0
        _DissolveScale ("溶解噪声密度", Float) = 10
        _DissolveEdgeWidth ("溶解边缘宽度", Float) = 0.06
        [HDR] _DissolveEdgeColor ("溶解边缘发光颜色", Color) = (4,1,0.1,1)

        [HDR] _ShineColor ("扫光发光颜色", Color) = (1,1,1,1)
        _ShineStrength ("扫光强度", Float) = 0
        _ShineWidth ("扫光宽度", Float) = 0.12
        _ShineSpeed ("扫光速度", Float) = 0.4
        _ShineAngle ("扫光角度（度）", Float) = 30

        _WaveStrength ("波动幅度（局部纹理坐标）", Range(0,0.05)) = 0
        _WaveFrequency ("波动频率", Float) = 12
        _WaveSpeed ("波动速度", Float) = 2

        _HueShift ("色相偏移（圈）", Range(-1,1)) = 0
        _HueSpeed ("色相流转速度（圈每秒）", Range(-1,1)) = 0
        _GradientStrength ("渐变染色强度", Range(0,1)) = 0
        [HDR] _GradientBottom ("渐变起点颜色", Color) = (0.15,0.1,0.6,1)
        [HDR] _GradientTop ("渐变终点颜色", Color) = (1,0.65,0.2,1)
        _GradientAngle ("渐变方向（度）", Range(-180,180)) = 90
        _PixelSize ("像素块大小（纹理像素，1关闭）", Range(1,32)) = 1
        _HologramAmount ("全息投影强度", Range(0,1)) = 0
        [HDR] _HologramColor ("全息发光颜色", Color) = (0.1,2,2.5,1)
        _HologramLines ("全息扫描线数量", Range(1,128)) = 32
        _HologramSpeed ("全息扫描速度", Range(-5,5)) = 1
        _WipeAmount ("方向擦除进度", Range(0,1)) = 0
        _WipeAngle ("擦除方向（度）", Range(-180,180)) = 90
        _WipeSoftness ("擦除边缘柔和度", Range(0.001,0.3)) = 0.03
        [HideInInspector] _PreviewTime ("预览时间（负值使用游戏时间）", Float) = -1

        [HideInInspector] _StencilComp ("模板比较", Float) = 8
        [HideInInspector] _Stencil ("模板编号", Float) = 0
        [HideInInspector] _StencilOp ("模板操作", Float) = 0
        [HideInInspector] _StencilWriteMask ("模板写入掩码", Float) = 255
        [HideInInspector] _StencilReadMask ("模板读取掩码", Float) = 255
        [HideInInspector] _ColorMask ("颜色写入掩码", Float) = 15
        [HideInInspector] _UseUIAlphaClip ("界面透明度裁切", Float) = 0
        [HideInInspector] _ClipRect ("界面裁剪范围", Vector) = (-20000000000,-20000000000,20000000000,20000000000)
        [HideInInspector] _UIMaskSoftnessX ("界面横向软裁剪", Float) = 0
        [HideInInspector] _UIMaskSoftnessY ("界面纵向软裁剪", Float) = 0
        [HideInInspector] _TextureSampleAdd ("界面纹理采样补偿", Vector) = (0,0,0,0)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "CanUseSpriteAtlas" = "True"
            "PreviewType" = "Plane"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        ColorMask [_ColorMask]

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Pass
        {
            Name "SpriteEffects"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_TexelSize;
                half4 _Color;
                half4 _RendererColor;
                float4 _UVRect;
                half4 _FlashColor;
                float _FlashAmount;
                float _Grayscale;
                half4 _OutlineColor;
                float _OutlineWidth;
                float _DissolveAmount;
                float _DissolveScale;
                float _DissolveEdgeWidth;
                half4 _DissolveEdgeColor;
                half4 _ShineColor;
                float _ShineStrength;
                float _ShineWidth;
                float _ShineSpeed;
                float _ShineAngle;
                float _WaveStrength;
                float _WaveFrequency;
                float _WaveSpeed;
                float _HueShift;
                float _HueSpeed;
                float _GradientStrength;
                half4 _GradientBottom;
                half4 _GradientTop;
                float _GradientAngle;
                float _PixelSize;
                float _HologramAmount;
                half4 _HologramColor;
                float _HologramLines;
                float _HologramSpeed;
                float _WipeAmount;
                float _WipeAngle;
                float _WipeSoftness;
                float _PreviewTime;
                float4 _ClipRect;
                float _UIMaskSoftnessX;
                float _UIMaskSoftnessY;
                float _UseUIAlphaClip;
                half4 _TextureSampleAdd;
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
                float4 mask : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.color = input.color * _Color * _RendererColor;
                output.uv = input.uv;

                float2 pixelSize = output.positionCS.w /
                    max(abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy)), float2(0.000001, 0.000001));
                float4 clipRect = clamp(_ClipRect, -2e10, 2e10);
                output.mask = float4(input.positionOS.xy * 2 - clipRect.xy - clipRect.zw,
                    0.25 / max(0.25 * float2(_UIMaskSoftnessX, _UIMaskSoftnessY) + abs(pixelSize),
                    float2(0.000001, 0.000001)));
                return output;
            }

            half4 SampleBoundedSprite(float2 uv)
            {
                if (any(uv < _UVRect.xy) || any(uv > _UVRect.zw))
                    return half4(0, 0, 0, 0);

                float2 inset = min(abs(_MainTex_TexelSize.xy) * 0.5,
                    max(_UVRect.zw - _UVRect.xy, 0) * 0.5);
                float2 safeUV = clamp(uv, _UVRect.xy + inset, _UVRect.zw - inset);
                return SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, safeUV, 0) + _TextureSampleAdd;
            }

            float Hash21(float2 p)
            {
                float3 p3 = frac(float3(p.x, p.y, p.x) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float ValueNoise(float2 p)
            {
                float2 cell = floor(p);
                float2 blend = frac(p);
                blend = blend * blend * (3 - 2 * blend);
                float bottom = lerp(Hash21(cell), Hash21(cell + float2(1, 0)), blend.x);
                float top = lerp(Hash21(cell + float2(0, 1)), Hash21(cell + float2(1, 1)), blend.x);
                return lerp(bottom, top, blend.y);
            }

            half InnerOutline(float2 uv, half centerAlpha)
            {
                float2 offset = abs(_MainTex_TexelSize.xy) * clamp(_OutlineWidth, 0, 8);
                half neighborAlpha = SampleBoundedSprite(uv + float2(offset.x, 0)).a;
                neighborAlpha = min(neighborAlpha, SampleBoundedSprite(uv - float2(offset.x, 0)).a);
                neighborAlpha = min(neighborAlpha, SampleBoundedSprite(uv + float2(0, offset.y)).a);
                neighborAlpha = min(neighborAlpha, SampleBoundedSprite(uv - float2(0, offset.y)).a);
                offset *= 0.70710678;
                neighborAlpha = min(neighborAlpha, SampleBoundedSprite(uv + offset).a);
                neighborAlpha = min(neighborAlpha, SampleBoundedSprite(uv - offset).a);
                neighborAlpha = min(neighborAlpha, SampleBoundedSprite(uv + float2(offset.x, -offset.y)).a);
                neighborAlpha = min(neighborAlpha, SampleBoundedSprite(uv + float2(-offset.x, offset.y)).a);
                return saturate((centerAlpha - neighborAlpha) / max(centerAlpha, 0.0001h));
            }

            float DirectionalPosition(float2 uv, float angle)
            {
                float2 direction = float2(cos(radians(angle)), sin(radians(angle)));
                return dot(uv - 0.5, direction) / max(abs(direction.x) + abs(direction.y), 0.0001) + 0.5;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float time = _PreviewTime >= 0 ? _PreviewTime : _Time.y;
                float2 rectSize = max(_UVRect.zw - _UVRect.xy, float2(0.000001, 0.000001));
                float2 localUV = (input.uv - _UVRect.xy) / rectSize;
                float2 effectUV = localUV;
                float2 sampleUV = input.uv;
                half4 textureColor;

                if (_WaveStrength > 0)
                {
                    float phase = time * _WaveSpeed;
                    localUV += float2(sin(localUV.y * _WaveFrequency + phase),
                        cos(localUV.x * _WaveFrequency + phase)) * clamp(_WaveStrength, 0, 0.05);
                }
                if (_PixelSize > 1)
                {
                    float2 pixels = rectSize / max(abs(_MainTex_TexelSize.xy), float2(0.000001, 0.000001));
                    float2 blocks = max(ceil(pixels / _PixelSize), 1);
                    localUV = (floor(localUV * blocks) + 0.5) / blocks;
                }
                if (_WaveStrength > 0 || _PixelSize > 1)
                {
                    sampleUV = _UVRect.xy + localUV * rectSize;
                    textureColor = SampleBoundedSprite(sampleUV);
                }
                else
                {
                    textureColor = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, sampleUV) + _TextureSampleAdd;
                }

                half4 color = textureColor * input.color;
                if (_HueShift != 0 || _HueSpeed != 0)
                {
                    float3 hsv = RgbToHsv(max(color.rgb, 0));
                    hsv.x = frac(hsv.x + _HueShift + time * _HueSpeed);
                    color.rgb = HsvToRgb(hsv);
                }
                if (_GradientStrength > 0)
                {
                    half3 gradient = lerp(_GradientBottom.rgb, _GradientTop.rgb,
                        saturate(DirectionalPosition(effectUV, _GradientAngle)));
                    half luminance = dot(color.rgb, half3(0.2126h, 0.7152h, 0.0722h));
                    color.rgb = lerp(color.rgb, gradient * luminance * 2, saturate(_GradientStrength));
                }

                if (_Grayscale > 0)
                {
                    half gray = dot(color.rgb, half3(0.2126h, 0.7152h, 0.0722h));
                    color.rgb = lerp(color.rgb, gray.xxx, saturate(_Grayscale));
                }

                if (_OutlineWidth > 0)
                {
                    half outline = InnerOutline(sampleUV, textureColor.a);
                    color.rgb = lerp(color.rgb, _OutlineColor.rgb, outline * saturate(_OutlineColor.a));
                }

                if (_DissolveAmount > 0)
                {
                    if (_DissolveAmount >= 1)
                    {
                        color.a = 0;
                    }
                    else
                    {
                        float noise = ValueNoise(localUV * max(_DissolveScale, 0.0001));
                        float distanceToEdge = noise - _DissolveAmount;
                        float edgeAA = max(fwidth(noise), 0.0001);
                        color.a *= smoothstep(0, edgeAA, distanceToEdge);
                        if (_DissolveEdgeWidth > 0)
                        {
                            half edge = 1 - smoothstep(0, _DissolveEdgeWidth, distanceToEdge);
                            color.rgb = lerp(color.rgb, _DissolveEdgeColor.rgb,
                                edge * saturate(_DissolveEdgeColor.a));
                        }
                    }
                }

                if (_ShineStrength > 0 && _ShineWidth > 0)
                {
                    float angle = radians(_ShineAngle);
                    float2 direction = float2(cos(angle), sin(angle));
                    float extent = 0.5 * (abs(direction.x) + abs(direction.y)) + _ShineWidth;
                    float center = lerp(-extent, extent, frac(time * _ShineSpeed));
                    float distanceToShine = abs(dot(localUV - 0.5, direction) - center);
                    half shine = 1 - smoothstep(0, _ShineWidth, distanceToShine);
                    color.rgb += _ShineColor.rgb * saturate(_ShineColor.a) * _ShineStrength * shine;
                }

                if (_HologramAmount > 0)
                {
                    float phase = effectUV.y * max(_HologramLines, 1) - time * _HologramSpeed;
                    float stripe = 0.5 + 0.5 * sin(phase * TWO_PI);
                    stripe = lerp(stripe, 0.5, saturate(fwidth(phase)));
                    float band = pow(saturate(0.5 + 0.5 * sin((effectUV.y - time * _HologramSpeed * 0.15) * TWO_PI)), 12);
                    half luminance = dot(color.rgb, half3(0.2126h, 0.7152h, 0.0722h));
                    half3 hologram = _HologramColor.rgb * (0.3 + luminance + band * 0.5);
                    color.rgb = lerp(color.rgb, hologram, saturate(_HologramAmount));
                    color.a *= lerp(1, (0.35 + stripe * 0.65) * saturate(_HologramColor.a), saturate(_HologramAmount));
                }
                if (_WipeAmount > 0)
                {
                    float softness = max(_WipeSoftness, 0.001);
                    float threshold = lerp(-softness, 1 + softness, saturate(_WipeAmount));
                    color.a *= _WipeAmount >= 1 ? 0 : smoothstep(threshold - softness, threshold + softness,
                        DirectionalPosition(effectUV, _WipeAngle));
                }
                if (_FlashAmount > 0)
                    color.rgb = lerp(color.rgb, _FlashColor.rgb, saturate(_FlashAmount) * saturate(_FlashColor.a));

                #if defined(UNITY_UI_CLIP_RECT)
                    float2 mask = saturate((_ClipRect.zw - _ClipRect.xy - abs(input.mask.xy)) * input.mask.zw);
                    color.a *= mask.x * mask.y;
                #endif

                #if defined(UNITY_UI_ALPHACLIP)
                    clip(color.a - 0.001h);
                #endif

                return color;
            }
            ENDHLSL
        }
    }
    Fallback Off
}

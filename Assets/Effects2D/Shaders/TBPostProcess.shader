Shader "Hidden/TB/2D/Post Process"
{
    Properties
    {
        [HideInInspector] _TBParams0 ("像素、模糊、色差、灰度", Vector) = (1,0,0,0)
        [HideInInspector] _TBParams1 ("暗角、柔和度、扫描线、颗粒", Vector) = (0,0.5,0,0)
        [HideInInspector] _TBParams2 ("闪屏、间隔、时间", Vector) = (0,3,0,0)
        [HideInInspector] _TBCenter ("模糊中心", Vector) = (0.5,0.5,0,0)
        [HideInInspector] _TBTint ("染色", Color) = (1,1,1,1)
        [HideInInspector] _TBFlashColor ("闪屏颜色", Color) = (1,1,1,1)
        [HideInInspector] _TBVignetteColor ("暗角颜色", Color) = (0,0,0,1)
        [HideInInspector] _TBSourceSize ("输入尺寸", Vector) = (1,1,1,1)
        [HideInInspector] _TBDistortionParams ("热浪强度、频率（周期每屏高）、速度（周期每秒）、镜头畸变", Vector) = (0,24,1,0)
        [HideInInspector] _TBShockwaveParams ("冲击波强度、半径（屏高）、宽度（屏高）、保留", Vector) = (0,0.35,0.08,0)
        [HideInInspector] _TBGlitchParams ("故障强度、速度（次每秒）、保留、保留", Vector) = (0,12,0,0)
        [HideInInspector] _TBColorParams ("双色强度、色阶强度、色阶数量（级）、保留", Vector) = (0,0,6,0)
        [HideInInspector] _TBEdgeParams ("描边强度、宽度（像素）、保留、保留", Vector) = (0,1,0,0)
        [HideInInspector] _TBTransitionParams ("上下遮幅比例、收幕进度、柔和半宽（屏高）、保留", Vector) = (0,0,0.03,0)
        [HideInInspector] _TBEffectCenters ("冲击波中心、收幕中心（归一化屏幕坐标）", Vector) = (0.5,0.5,0.5,0.5)
        [HideInInspector] _TBShadowColor ("双色阴影颜色", Color) = (0.06,0.02,0.18,1)
        [HideInInspector] _TBHighlightColor ("双色高光颜色", Color) = (1,0.75,0.3,1)
        [HideInInspector] _TBEdgeColor ("描边颜色", Color) = (0,0,0,1)
        [HideInInspector] _TBTransitionColor ("遮幅与收幕颜色", Color) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off Cull Off ZTest Always
        Pass
        {
            Name "TBPostProcess"
            ZWrite Off ZTest Always Cull Off Blend Off
            ColorMask RGBA
            HLSLPROGRAM
            #pragma target 3.5
            #pragma editor_sync_compilation
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _TBParams0;
                float4 _TBParams1;
                float4 _TBParams2;
                float4 _TBCenter;
                half4 _TBTint;
                half4 _TBFlashColor;
                half4 _TBVignetteColor;
                float4 _TBSourceSize;
                float4 _TBDistortionParams; // 热浪强度、空间频率、时间速度、镜头畸变
                float4 _TBShockwaveParams;  // 冲击波强度、半径、完整宽度、保留
                float4 _TBGlitchParams;     // 故障强度、每秒更新次数、保留、保留
                float4 _TBColorParams;      // 双色强度、色阶强度、色阶数、保留
                float4 _TBEdgeParams;       // 描边强度、像素宽度、保留、保留
                float4 _TBTransitionParams; // 上下遮幅、收幕进度、柔和半宽、保留
                float4 _TBEffectCenters;    // 冲击波中心.xy、收幕中心.zw
                half4 _TBShadowColor;
                half4 _TBHighlightColor;
                half4 _TBEdgeColor;
                half4 _TBTransitionColor;
            CBUFFER_END

            half4 ReadScene(float2 uv)
            {
                uv = clamp(uv, _TBSourceSize.zw * 0.5, 1.0 - _TBSourceSize.zw * 0.5);
                uv = uv * _BlitScaleBias.xy + _BlitScaleBias.zw;
                return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
            }

            float Hash21(float2 seed)
            {
                return frac(sin(dot(seed, float2(12.9898, 78.233))) * 43758.5453);
            }

            half3 ReadColor(float2 uv, half3 color)
            {
                [branch] if (_TBParams0.z > 0.0 || _TBGlitchParams.x > 0.0)
                {
                    float2 offset = (uv - 0.5) * 2.0 * _TBParams0.z * _TBSourceSize.zw;
                    [branch] if (_TBGlitchParams.x > 0.0)
                    {
                        // 与条带共用离散时间；速度为零时每行的通道偏移保持不变。
                        float frame = floor(_TBParams2.z * _TBGlitchParams.y);
                        float noise = Hash21(float2(floor(uv.y * 48.0) + 91.7, frame));
                        offset.x += (2.0 + noise * 10.0) * _TBGlitchParams.x * _TBSourceSize.z;
                    }
                    color.r = ReadScene(uv + offset).r;
                    color.b = ReadScene(uv - offset).b;
                }
                return color;
            }

            half3 ReadColor(float2 uv)
            {
                return ReadColor(uv, ReadScene(uv).rgb);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 screenUV = (input.texcoord - _BlitScaleBias.zw) / _BlitScaleBias.xy;
                // 后处理只修改颜色；畸变黑边和过渡色均不能改变源像素透明度。
                half alpha = ReadScene(screenUV).a;
                float2 uv = screenUV;
                float2 aspectScale = float2(max(_TBSourceSize.x * _TBSourceSize.w, 0.0001), 1.0);
                float lensBounds = 1.0;

                [branch] if (_TBDistortionParams.w != 0.0)
                {
                    float2 position = (uv - 0.5) * aspectScale;
                    // 按最远角归一化，负畸变在整个屏幕内仍保持单调，不产生折叠。
                    float cornerRadiusSquared = max(dot(aspectScale, aspectScale) * 0.25, 0.0001);
                    float radiusSquared = dot(position, position) / cornerRadiusSquared;
                    uv = 0.5 + (uv - 0.5) * (1.0 + 0.3 * _TBDistortionParams.w * radiusSquared);
                    // 在后续采样钳制之前记住越界；最终合成时才应用，避免被闪屏覆盖。
                    lensBounds = step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);
                }
                [branch] if (_TBDistortionParams.x > 0.0)
                {
                    float2 position = uv * aspectScale;
                    float phase = _TBParams2.z * _TBDistortionParams.z * TWO_PI;
                    float2 waves = sin((position.yx + position.xy * 0.23) * (_TBDistortionParams.y * TWO_PI)
                        + float2(phase, -phase * 0.73));
                    uv += waves * (0.008 * _TBDistortionParams.x) / aspectScale;
                }
                [branch] if (_TBShockwaveParams.x > 0.0)
                {
                    float2 delta = (uv - _TBEffectCenters.xy) * aspectScale;
                    float distanceToCenter = length(delta);
                    float halfWidth = max(_TBShockwaveParams.z * 0.5, 0.0001);
                    float band = 1.0 - smoothstep(0.0, halfWidth, abs(distanceToCenter - _TBShockwaveParams.y));
                    float2 direction = delta / max(distanceToCenter, 0.00001);
                    uv += direction * (band * halfWidth * _TBShockwaveParams.x) / aspectScale;
                }
                [branch] if (_TBGlitchParams.x > 0.0)
                {
                    float frame = floor(_TBParams2.z * _TBGlitchParams.y);
                    float rowOffset = 0.0;
                    [unroll] for (int layer = 0; layer < 3; layer++)
                    {
                        float row = floor(uv.y * (12.0 * exp2(layer * 2.0)));
                        float2 seed = float2(row + layer * 37.0, frame);
                        float gate = step(0.7, Hash21(seed));
                        rowOffset += (Hash21(seed + float2(19.19, 7.73)) - 0.5) * gate / (layer + 1.0);
                    }
                    uv.x += rowOffset * (0.08 * _TBGlitchParams.x);
                }

                if (_TBParams0.x > 1.0)
                {
                    float2 block = _TBParams0.x * _TBSourceSize.zw;
                    uv = (floor(uv / block) + 0.5) * block;
                }

                half3 sourceColor = ReadScene(uv).rgb;
                half3 color = ReadColor(uv, sourceColor);
                if (_TBParams0.y > 0.0)
                {
                    float2 direction = (_TBCenter.xy - uv) * (_TBParams0.y * 0.25);
                    [unroll] for (int sampleIndex = 1; sampleIndex < 8; sampleIndex++)
                        color += ReadColor(uv + direction * (sampleIndex / 7.0));
                    color *= 0.125;
                }

                half luminance = dot(color, half3(0.2126, 0.7152, 0.0722));
                color = lerp(color, luminance.xxx, _TBParams0.w) * _TBTint.rgb;

                [branch] if (_TBColorParams.x > 0.0)
                {
                    float brightness = saturate(dot(float3(color), float3(0.2126, 0.7152, 0.0722)));
                    half3 mapped = lerp(_TBShadowColor.rgb, _TBHighlightColor.rgb, brightness);
                    color = lerp(color, mapped, _TBColorParams.x);
                }
                [branch] if (_TBColorParams.y > 0.0)
                {
                    float steps = max(_TBColorParams.z - 1.0, 1.0);
                    // 仅量化 0 到 1 的色段，逐通道加回超过 1 的高动态范围亮度。
                    float3 hdr = max(float3(color) - 1.0, 0.0);
                    float3 quantized = floor(saturate(float3(color)) * steps + 0.5) / steps + hdr;
                    color = lerp(color, quantized, _TBColorParams.y);
                }
                [branch] if (_TBEdgeParams.x > 0.0)
                {
                    float2 offset = max(_TBEdgeParams.y, 1.0) * _TBSourceSize.zw;
                    const float3 lumaWeights = float3(0.2126, 0.7152, 0.0722);
                    float left = dot(float3(ReadScene(uv - float2(offset.x, 0.0)).rgb), lumaWeights);
                    float right = dot(float3(ReadScene(uv + float2(offset.x, 0.0)).rgb), lumaWeights);
                    float down = dot(float3(ReadScene(uv - float2(0.0, offset.y)).rgb), lumaWeights);
                    float up = dot(float3(ReadScene(uv + float2(0.0, offset.y)).rgb), lumaWeights);
                    float centerLuminance = dot(float3(sourceColor), lumaWeights);
                    float4 differences = abs(float4(left, right, down, up) - centerLuminance);
                    float contrast = max(max(differences.x, differences.y), max(differences.z, differences.w));
                    float edge = saturate(contrast) * _TBEdgeParams.x;
                    color = lerp(color, _TBEdgeColor.rgb, edge);
                }

                if (_TBParams1.x > 0.0)
                {
                    float2 position = (screenUV - 0.5) * 2.0;
                    float radius = length(position);
                    float edge = smoothstep(1.0 - _TBParams1.y, 1.414214, radius);
                    color = lerp(color, _TBVignetteColor.rgb, edge * _TBParams1.x);
                }
                if (_TBParams1.z > 0.0)
                {
                    float scanline = 0.5 + 0.5 * cos(screenUV.y * _TBSourceSize.y * TWO_PI / _TBParams2.y);
                    color *= 1.0 - scanline * _TBParams1.z;
                }
                if (_TBParams1.w > 0.0)
                {
                    float2 pixel = floor(screenUV * _TBSourceSize.xy);
                    float noise = frac(sin(dot(pixel + floor(_TBParams2.z * 24.0), float2(12.9898, 78.233))) * 43758.5453);
                    color = max(0.0, color + (noise - 0.5) * _TBParams1.w);
                }
                color = lerp(color, _TBFlashColor.rgb, _TBParams2.x);

                // 过渡在全部旧效果（包括闪屏）之后处理，两个遮罩共用同一纯色。
                float transitionMask = 0.0;
                [branch] if (_TBTransitionParams.x > 0.0)
                {
                    float distanceToBorder = min(screenUV.y, 1.0 - screenUV.y);
                    transitionMask = 1.0 - step(_TBTransitionParams.x, distanceToBorder);
                }
                [branch] if (_TBTransitionParams.y > 0.0)
                {
                    [branch] if (_TBTransitionParams.y >= 1.0)
                    {
                        transitionMask = 1.0;
                    }
                    else
                    {
                        float2 center = _TBEffectCenters.zw;
                        float distanceToCenter = length((screenUV - center) * aspectScale);
                        // 最远角而非固定中心半径，保证偏心及屏外中心的打开端点仍覆盖全屏。
                        float2 farthestCorner = max(abs(center), abs(1.0 - center)) * aspectScale;
                        float maxRadius = length(farthestCorner);
                        float softness = max(_TBTransitionParams.z, 0.0001);
                        float radius = lerp(maxRadius + softness, -softness, _TBTransitionParams.y);
                        float irisMask = smoothstep(radius - softness, radius + softness, distanceToCenter);
                        transitionMask = max(transitionMask, irisMask);
                    }
                }
                // 镜头越界最终变黑，但遮幅／收幕优先；颜色遮罩绝不乘到源透明度。
                color = lensBounds > 0.0 ? color : half3(0.0, 0.0, 0.0);
                [branch] if (transitionMask >= 1.0)
                    color = _TBTransitionColor.rgb;
                else
                    color = lerp(color, _TBTransitionColor.rgb, transitionMask);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}

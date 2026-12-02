Shader "Hidden/WhiteWhale/FilmLook"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off
        Blend Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        TEXTURE2D_X(_FilmOriginalTex);

        float  _FilmIntensity;
        float4 _FilmSourceTexel;     // xy = 1/全分辨率, zw = 全分辨率
        float  _FilmFrame;           // 按胶片帧率取整后的帧序号
        float  _FilmGrainFrame;      // 颗粒用的帧序号；颗粒不跳动时固定为 0
        float4 _FilmTintColor;
        float4 _FilmTintParams;      // x 染色程度, y 亮部保护
        float4 _FilmHalationColor;
        float4 _FilmHalationParams;  // x 强度, y 阈值, z 半径
        float4 _FilmGrainParams;     // x 颗粒, y 颗粒大小, z 闪烁, w 晃动（像素）
        float4 _FilmDamageParams;    // x 划痕, y 灰尘
        float4 _FilmFrameParams;     // x 画框压暗, y 圆角, z 过渡
        float2 _FilmLowTexel;        // 光晕低分辨率贴图的 1/尺寸

        float FilmLuma(float3 c)
        {
            return dot(c, float3(0.2126, 0.7152, 0.0722));
        }

        float FilmHash(float2 p)
        {
            float3 p3 = frac(float3(p.xyx) * 0.1031);
            p3 += dot(p3, p3.yzx + 33.33);
            return frac((p3.x + p3.y) * p3.z);
        }

        float FilmHash1(float n)
        {
            return frac(sin(n * 12.9898) * 43758.5453);
        }

        float3 FilmBlur(float2 uv, float2 direction)
        {
            float2 stepUV = direction * _FilmLowTexel * _FilmHalationParams.z;
            const float w[5] = { 0.2270270, 0.1945946, 0.1216216, 0.0540540, 0.0162162 };
            float3 c = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb * w[0];
            [unroll] for (int i = 1; i < 5; i++)
            {
                float2 d = stepUV * (i * 1.5);
                c += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + d).rgb * w[i];
                c += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - d).rgb * w[i];
            }
            return c;
        }
        ENDHLSL

        // 0：取出亮部，写到低分辨率贴图
        Pass
        {
            Name "FilmHalationPrefilter"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragPrefilter

            half4 FragPrefilter(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 o = _FilmSourceTexel.xy;
                float3 c = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(-o.x, -o.y)).rgb;
                c += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2( o.x, -o.y)).rgb;
                c += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(-o.x,  o.y)).rgb;
                c += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2( o.x,  o.y)).rgb;
                c *= 0.25;
                float threshold = _FilmHalationParams.y;
                float bright = smoothstep(threshold, min(1.0, threshold + 0.25), FilmLuma(c));
                return half4(c * bright, 1);
            }
            ENDHLSL
        }

        // 1、2：单方向高斯模糊，先横后竖
        Pass
        {
            Name "FilmHalationBlurH"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragBlurH

            half4 FragBlurH(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return half4(FilmBlur(input.texcoord, float2(1, 0)), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "FilmHalationBlurV"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragBlurV

            half4 FragBlurV(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return half4(FilmBlur(input.texcoord, float2(0, 1)), 1);
            }
            ENDHLSL
        }

        // 3：降分辨率。2×2 平均后写到小贴图，合成时再平滑放大，画面变软
        Pass
        {
            Name "FilmDownsample"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDownsample

            half4 FragDownsample(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 o = _FilmSourceTexel.xy * 0.5;
                float3 c = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(-o.x, -o.y)).rgb;
                c += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2( o.x, -o.y)).rgb;
                c += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(-o.x,  o.y)).rgb;
                c += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2( o.x,  o.y)).rgb;
                return half4(c * 0.25, 1);
            }
            ENDHLSL
        }

        // 4：回到全分辨率，依次叠晃动、光晕、染色、闪烁、颗粒、划痕灰尘和画框
        Pass
        {
            Name "FilmComposite"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragComposite

            half4 FragComposite(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float frame = _FilmFrame;
                float2 pixel = _FilmSourceTexel.xy;
                float3 original = SAMPLE_TEXTURE2D_X(_FilmOriginalTex, sampler_LinearClamp, uv).rgb;

                // 片门晃动：整幅画面随帧做亚像素到一两个像素的偏移，纵向略大
                float2 weave = float2(FilmHash1(frame * 1.37) - 0.5, FilmHash1(frame * 2.11 + 7.0) - 0.5);
                weave *= _FilmGrainParams.w * pixel * float2(0.6, 1.0);
                float3 color = SAMPLE_TEXTURE2D_X(_FilmOriginalTex, sampler_LinearClamp, clamp(uv + weave, 0.0, 1.0)).rgb;

                // 光晕：亮部的模糊结果按偏红的颜色加回去（滤色叠加，不会过曝成纯白）
                float3 halo = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + weave).rgb;
                float3 haloLight = saturate(FilmLuma(halo) * _FilmHalationColor.rgb * _FilmHalationParams.x);
                color = 1.0 - (1.0 - color) * (1.0 - haloLight);

                // 染色：按亮度换成染色片的单色，再按程度混回；亮部少染，保留海的颜色
                float lum = FilmLuma(color);
                float3 tint = _FilmTintColor.rgb / max(FilmLuma(_FilmTintColor.rgb), 1e-3);
                float3 tinted = saturate(lum * tint);
                float protect = lerp(1.0, 1.0 - smoothstep(0.25, 0.85, lum), _FilmTintParams.y);
                color = lerp(color, tinted, _FilmTintParams.x * protect);

                // 闪烁：整幅画面亮度随帧轻微起伏
                color *= 1.0 + (FilmHash1(frame * 0.731 + 3.0) - 0.5) * 2.0 * _FilmGrainParams.z;

                // 颗粒：按亮度比例起伏（乘法），暗部不会被噪点淹没；亮部再减弱，保住海上的细节
                lum = saturate(FilmLuma(color));
                float2 grainCell = floor(uv * _FilmSourceTexel.zw / max(_FilmGrainParams.y, 0.5));
                float grain = FilmHash(grainCell + _FilmGrainFrame * float2(17.3, 31.7)) - 0.5;
                grain += FilmHash(grainCell * 1.7 + _FilmGrainFrame * float2(5.1, 13.9)) - 0.5;
                float grainMask = 1.0 - 0.7 * smoothstep(0.55, 1.0, lum);
                color *= 1.0 + grain * _FilmGrainParams.x * grainMask;

                // 划痕：每帧最多两条竖线，位置随帧跳动；亮部减弱
                float highlightFade = 1.0 - smoothstep(0.6, 0.95, lum);
                [unroll] for (int s = 0; s < 2; s++)
                {
                    float seed = frame * 3.17 + s * 11.3;
                    float present = step(1.0 - _FilmDamageParams.x * 0.6, FilmHash1(seed));
                    float x = FilmHash1(seed + 1.7);
                    float width = (0.6 + FilmHash1(seed + 4.1) * 0.8) * pixel.x;
                    float scratch = 1.0 - smoothstep(0.0, width, abs(uv.x - x));
                    float dashes = step(0.25, FilmHash1(floor(uv.y * 9.0) + seed));
                    float polarity = FilmHash1(seed + 8.3) > 0.5 ? 1.0 : -1.0;
                    color += polarity * scratch * dashes * present * 0.35 * highlightFade;
                }

                // 灰尘：粗网格里偶尔出现一个小黑点或白点，只停留一帧
                float2 dustGrid = uv * float2(_FilmSourceTexel.z / _FilmSourceTexel.w, 1.0) * 14.0;
                float2 cell = floor(dustGrid);
                float dustSeed = FilmHash(cell + frame * float2(3.7, 9.1));
                if (dustSeed > 1.0 - _FilmDamageParams.y * 0.04)
                {
                    float2 center = cell + float2(FilmHash(cell + 1.3 + frame), FilmHash(cell + 7.9 + frame));
                    float radius = 0.04 + FilmHash(cell + frame * 0.3) * 0.08;
                    float speck = 1.0 - smoothstep(radius * 0.5, radius, length(dustGrid - center));
                    float polarity = dustSeed > 1.0 - _FilmDamageParams.y * 0.01 ? 1.0 : -1.0;
                    color += polarity * speck * 0.45 * highlightFade;
                }

                // 放映画框：圆角矩形的有向距离，边缘为 0、画面中心为 -1；向边缘一段内逐渐压暗
                float2 q = abs(uv - 0.5) * 2.0;
                float r = _FilmFrameParams.y;
                float2 d = q - (1.0 - r);
                float roundBox = length(max(d, 0.0)) + min(max(d.x, d.y), 0.0) - r;
                float frameMask = smoothstep(-_FilmFrameParams.z, 0.0, roundBox);
                color *= 1.0 - frameMask * _FilmFrameParams.x;

                color = saturate(color);
                return half4(lerp(original, color, _FilmIntensity), 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}

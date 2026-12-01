Shader "Hidden/WhiteWhale/StorybookLook"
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
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

        TEXTURE2D_X(_StoryOriginalTex);

        float  _StoryIntensity;
        float4 _StorySourceTexel;   // xy = 1/全分辨率, zw = 全分辨率
        float  _StorySmoothRadius;
        float  _StoryDownsample;
        float  _StoryPixelSnap;
        float4 _StoryInkParams;     // x 浓度, y 宽度, z 深度阈值, w 明暗阈值
        float4 _StoryInkColor;
        float4 _StoryShadowParams;  // x 阈值, y 档数, z 过渡, w 墨色程度
        float4 _StoryShadowTint;
        float  _StoryShadowMix;
        float  _StoryBandSoftness;
        float4 _StoryPaperColor;
        float4 _StoryGradeParams;   // x 饱和度, y 纸色程度, z 颗粒, w 颗粒大小

        float StoryLuma(float3 c)
        {
            return dot(c, float3(0.2126, 0.7152, 0.0722));
        }

        float StoryHash(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float StoryValueNoise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            float2 u = f * f * (3.0 - 2.0 * f);
            float a = StoryHash(i);
            float b = StoryHash(i + float2(1, 0));
            float c = StoryHash(i + float2(0, 1));
            float d = StoryHash(i + float2(1, 1));
            return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
        }
        ENDHLSL

        // 0：低分辨率上的油画式抹平（四象限 Kuwahara）
        Pass
        {
            Name "StorybookSmooth"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragSmooth

            half4 FragSmooth(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                int radius = (int)_StorySmoothRadius;
                if (radius <= 0)
                    return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);

                // 低分辨率的一个像素覆盖若干全分辨率像素，按此放大采样间距。
                float2 spacing = _StorySourceTexel.xy * max(1.0, _StoryDownsample);

                float3 mean[4];
                float3 sq[4];
                [unroll] for (int k = 0; k < 4; k++)
                {
                    mean[k] = 0;
                    sq[k] = 0;
                }

                [loop] for (int y = -radius; y <= radius; y++)
                {
                    [loop] for (int x = -radius; x <= radius; x++)
                    {
                        float3 c = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv + float2(x, y) * spacing, 0).rgb;
                        float3 c2 = c * c;
                        if (x <= 0 && y <= 0) { mean[0] += c; sq[0] += c2; }
                        if (x >= 0 && y <= 0) { mean[1] += c; sq[1] += c2; }
                        if (x <= 0 && y >= 0) { mean[2] += c; sq[2] += c2; }
                        if (x >= 0 && y >= 0) { mean[3] += c; sq[3] += c2; }
                    }
                }

                float n = (radius + 1) * (radius + 1);
                float bestVariance = 1e9;
                float3 best = 0;
                [unroll] for (int q = 0; q < 4; q++)
                {
                    float3 m = mean[q] / n;
                    float3 v = abs(sq[q] / n - m * m);
                    float variance = v.r + v.g + v.b;
                    if (variance < bestVariance)
                    {
                        bestVariance = variance;
                        best = m;
                    }
                }
                return half4(best, 1);
            }
            ENDHLSL
        }

        // 1：回到全分辨率，叠墨线、暗部色阶、纸面调色与颗粒
        Pass
        {
            Name "StorybookComposite"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragComposite

            float EyeDepth(float2 uv)
            {
                return LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
            }

            half4 FragComposite(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float3 original = SAMPLE_TEXTURE2D_X(_StoryOriginalTex, sampler_LinearClamp, uv).rgb;

                // 抹平后的画面：平滑放大或像素块放大
                float3 smoothSample = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
                float3 blockSample = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv).rgb;
                float3 color = lerp(smoothSample, blockSample, _StoryPixelSnap);

                // 墨线：深度轮廓 + 明暗轮廓
                float2 o = _StorySourceTexel.xy * _StoryInkParams.y;
                float dc = EyeDepth(uv);
                float dl = EyeDepth(uv - float2(o.x, 0));
                float dr = EyeDepth(uv + float2(o.x, 0));
                float dd = EyeDepth(uv - float2(0, o.y));
                float du = EyeDepth(uv + float2(0, o.y));
                float depthDelta = max(max(abs(dl - dc), abs(dr - dc)), max(abs(dd - dc), abs(du - dc)));
                float depthEdge = saturate((depthDelta / max(dc, 1e-3) - _StoryInkParams.z) / max(_StoryInkParams.z, 1e-3));

                float lc = StoryLuma(color);
                float ll = StoryLuma(SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - float2(o.x, 0)).rgb);
                float lr = StoryLuma(SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(o.x, 0)).rgb);
                float ld = StoryLuma(SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - float2(0, o.y)).rgb);
                float lu = StoryLuma(SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(0, o.y)).rgb);
                float lumaDelta = max(max(abs(ll - lc), abs(lr - lc)), max(abs(ld - lc), abs(lu - lc)));
                float colorEdge = _StoryInkParams.w >= 0.999 ? 0 : saturate((lumaDelta - _StoryInkParams.w) / max(_StoryInkParams.w, 1e-3));

                float ink = saturate(max(depthEdge, colorEdge)) * _StoryInkParams.x;

                // 饱和度
                float lum = StoryLuma(color);
                color = lerp(lum.xxx, color, _StoryGradeParams.x);
                lum = StoryLuma(color);

                // 暗部色阶：在人眼亮度（近似 sRGB）上判断和分档，低于阈值的按档数取整并向墨色靠拢；高于阈值的保持原样
                float threshold = max(_StoryShadowParams.x, 1e-3);
                float steps = max(_StoryShadowParams.y, 1);
                float perceived = pow(saturate(lum), 1.0 / 2.2);
                // 档位分界处做一小段渐变，避免纹理在分界附近碎成噪点
                float scaled = saturate(perceived / threshold) * steps;
                float bandFloor = floor(scaled);
                float bandFrac = scaled - bandFloor;
                float edge = max(_StoryBandSoftness, 1e-3);
                float band = min(bandFloor + smoothstep(1.0 - edge, 1.0, bandFrac), steps - 1);
                // 最暗一档保留少许亮度，不压成纯黑
                float quantPerceived = (band + 0.3) / steps * threshold;
                float quantLum = pow(quantPerceived, 2.2);
                // 保留原有色相，但限制放大倍数，避免极暗像素被拉出噪色；不足的亮度用墨色补上
                float3 tint = _StoryShadowTint.rgb / max(StoryLuma(_StoryShadowTint.rgb), 1e-3);
                float3 quantColor = color * min(quantLum / max(lum, 1e-4), 3.0);
                quantColor += tint * max(quantLum - StoryLuma(quantColor), 0);
                quantColor = lerp(quantColor, tint * quantLum, _StoryShadowParams.w);
                float shadowMask = 1 - smoothstep(threshold - _StoryShadowParams.z, threshold + 1e-4, perceived);
                // 只按比例混入色块，保留一部分原有明暗细节
                color = lerp(color, quantColor, shadowMask * _StoryShadowMix);

                // 亮部向纸色靠拢
                float highlightMask = smoothstep(threshold, 1, perceived);
                color = lerp(color, color * _StoryPaperColor.rgb, _StoryGradeParams.y * (0.4 + 0.6 * highlightMask));

                // 墨线
                color = lerp(color, _StoryInkColor.rgb, ink);

                // 纸面与颜料颗粒（固定在屏幕上，不随时间闪烁）
                float2 pixel = uv * _StorySourceTexel.zw / max(_StoryGradeParams.w, 0.5);
                float fine = StoryValueNoise(pixel);
                float coarse = StoryValueNoise(pixel * 0.11 + 17.0);
                float paper = lerp(fine, coarse, 0.45);
                color *= lerp(1.0, 0.82 + 0.3 * paper, _StoryGradeParams.z);

                color = lerp(original, color, _StoryIntensity);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}

// CRT filter used by CrtRendererFeature.
// Reads the camera color after post-processing and treats it as a grid of game pixels
// (the Pixel Perfect reference resolution), then applies:
// 1. A sideways-only blur per row (melts 1-pixel checkerboard dithering)
// 2. Scanlines whose beam gets thicker on bright pixels
// 3. An optional red/green/blue aperture mask
// 4. A soft glow
Shader "Hidden/1000Suns/CrtFilter"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off
        Blend Off

        Pass
        {
            Name "CrtFilter"

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _CrtSourceSize;      // xy: camera color texture size in pixels, zw: 1 / size
            float4 _CrtGameResolution;  // xy: game-pixel grid (Pixel Perfect reference resolution), zw: 1 / size
            float _HorizontalBlur;      // Gaussian sigma, in low-res pixels
            float _ScanlineStrength;    // 0 = flat image, 1 = full scanlines
            float _ScanlineMinWidth;    // Beam width for dark pixels, in low-res rows
            float _ScanlineMaxWidth;    // Beam width for bright pixels, in low-res rows
            float _Brightness;          // Compensates for scanline darkening
            float _MaskStrength;        // 0 = no RGB mask
            float _GlowStrength;
            float _GlowRadius;          // In low-res pixels

            static const int BlurTapRadius = 2;
            static const float MinimumBlurSigma = 0.1;
            static const float MaskColumnCount = 3.0;
            static const float GlowWeightTotal = 16.0;

            // Loads the color at the center of one game pixel from the (possibly higher-res) camera texture.
            float3 LoadSource(int2 gameTexel)
            {
                int2 maxGameTexel = int2(_CrtGameResolution.xy) - 1;
                float2 gameTexelCenter = float2(clamp(gameTexel, int2(0, 0), maxGameTexel)) + 0.5;
                int2 sourceTexel = int2(gameTexelCenter * _CrtSourceSize.xy * _CrtGameResolution.zw);
                int2 maxSourceTexel = int2(_CrtSourceSize.xy) - 1;
                return LOAD_TEXTURE2D_X(_BlitTexture, clamp(sourceTexel, int2(0, 0), maxSourceTexel)).rgb;
            }

            // Step 1: blur one low-res row sideways only, at a continuous x position.
            float3 SampleRowBlurred(float sourceX, int row)
            {
                float centerX = sourceX - 0.5;
                int baseTexelX = (int)floor(centerX);
                float sigma = max(_HorizontalBlur, MinimumBlurSigma);
                float inverseTwoSigmaSquared = 1.0 / (2.0 * sigma * sigma);

                float3 colorSum = 0.0;
                float weightSum = 0.0;

                [unroll]
                for (int offset = -BlurTapRadius; offset <= BlurTapRadius + 1; offset++)
                {
                    int texelX = baseTexelX + offset;
                    float distanceToTexel = (float)texelX - centerX;
                    float weight = exp(-distanceToTexel * distanceToTexel * inverseTwoSigmaSquared);
                    colorSum += LoadSource(int2(texelX, row)) * weight;
                    weightSum += weight;
                }

                return colorSum / weightSum;
            }

            // Step 2: Gaussian beam profile. Each color channel's beam widens with its brightness.
            float3 ScanlineBeam(float3 rowColor, float distanceFromRowCenter)
            {
                float3 beamWidth = lerp(_ScanlineMinWidth, _ScanlineMaxWidth, sqrt(saturate(rowColor)));
                float3 normalizedDistance = distanceFromRowCenter / beamWidth;
                return rowColor * exp(-normalizedDistance * normalizedDistance);
            }

            // Step 3: vertical red/green/blue stripes at screen resolution.
            float3 ApertureMask(float2 screenPosition)
            {
                float column = fmod(floor(screenPosition.x), MaskColumnCount);
                float dimmed = 1.0 - _MaskStrength;
                if (column < 1.0) return float3(1.0, dimmed, dimmed);
                if (column < 2.0) return float3(dimmed, 1.0, dimmed);
                return float3(dimmed, dimmed, 1.0);
            }

            // Step 4: wide tent blur from bilinear taps on the low-res frame.
            float3 SampleGlow(float2 uv)
            {
                float2 tapStep = _CrtGameResolution.zw * _GlowRadius;
                float3 glowSum = 0.0;

                [unroll]
                for (int y = -1; y <= 1; y++)
                {
                    [unroll]
                    for (int x = -1; x <= 1; x++)
                    {
                        float weight = (2.0 - abs(x)) * (2.0 - abs(y));
                        float2 tapUv = uv + float2(x, y) * tapStep;
                        glowSum += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, tapUv, 0).rgb * weight;
                    }
                }

                return glowSum / GlowWeightTotal;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 sourcePosition = input.texcoord * _CrtGameResolution.xy;
                int row = (int)floor(sourcePosition.y);
                float offsetFromRowCenter = frac(sourcePosition.y) - 0.5;
                int neighborRow = row + (offsetFromRowCenter >= 0.0 ? 1 : -1);
                float distanceToNeighborCenter = 1.0 - abs(offsetFromRowCenter);

                float3 rowColor = SampleRowBlurred(sourcePosition.x, row);
                float3 neighborColor = SampleRowBlurred(sourcePosition.x, neighborRow);

                float3 scanlinedColor = ScanlineBeam(rowColor, abs(offsetFromRowCenter))
                                      + ScanlineBeam(neighborColor, distanceToNeighborCenter);
                float3 color = lerp(rowColor, scanlinedColor * _Brightness, _ScanlineStrength);

                if (_MaskStrength > 0.0)
                {
                    color *= ApertureMask(input.positionCS.xy);
                }

                if (_GlowStrength > 0.0)
                {
                    color += SampleGlow(input.texcoord) * _GlowStrength;
                }

                return float4(color, 1.0);
            }
            ENDHLSL
        }
    }
}

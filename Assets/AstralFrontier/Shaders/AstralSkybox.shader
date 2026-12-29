Shader "AstralFrontier/AstralSkybox"
{
    Properties
    {
        _ZenithColor ("Zenith Blue-Slate Sky", Color) = (0.231, 0.357, 0.510, 1)
        _MidColor ("Mid Sky Clear Blue", Color) = (0.408, 0.537, 0.659, 1)
        _HorizonColor ("Horizon Warm Peach-Gold", Color) = (0.851, 0.773, 0.639, 1)
        _NebulaColorA ("Cloud Lit Cream", Color) = (0.945, 0.906, 0.827, 1)
        _NebulaColorB ("Cloud Sunlit Gold Rim", Color) = (1.0, 0.918, 0.745, 1)
        _SunColor ("Golden Hour Sun Scatter", Color) = (1.0, 0.933, 0.796, 1)
        _SunDir ("Sun Direction", Vector) = (0.45, 0.69, 0.56, 0)
        _StarDensity ("High Altitude Haze Detail", Range(0.0, 2.0)) = 0.0
        _NebulaIntensity ("Cloud Coverage Intensity", Range(0.0, 2.0)) = 0.85
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            Name "DestinyGoldenHourSkyboxPass"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 dirWS : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _MidColor;
                half4 _HorizonColor;
                half4 _NebulaColorA;
                half4 _NebulaColorB;
                half4 _SunColor;
                float4 _SunDir;
                half _StarDensity;
                half _NebulaIntensity;
            CBUFFER_END

            float hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float noise3D(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float n000 = hash31(i + float3(0.0, 0.0, 0.0));
                float n100 = hash31(i + float3(1.0, 0.0, 0.0));
                float n010 = hash31(i + float3(0.0, 1.0, 0.0));
                float n110 = hash31(i + float3(1.0, 1.0, 0.0));
                float n001 = hash31(i + float3(0.0, 0.0, 1.0));
                float n101 = hash31(i + float3(1.0, 0.0, 1.0));
                float n011 = hash31(i + float3(0.0, 1.0, 1.0));
                float n111 = hash31(i + float3(1.0, 1.0, 1.0));

                float nx00 = lerp(n000, n100, f.x);
                float nx10 = lerp(n010, n110, f.x);
                float nx01 = lerp(n001, n101, f.x);
                float nx11 = lerp(n011, n111, f.x);

                float nxy0 = lerp(nx00, nx10, f.y);
                float nxy1 = lerp(nx01, nx11, f.y);
                return lerp(nxy0, nxy1, f.z);
            }

            // Fast 3-octave FBM for sunlit drifting clouds
            float fbm3(float3 p)
            {
                float v = 0.0;
                float a = 0.54;
                for (int i = 0; i < 3; i++)
                {
                    v += a * noise3D(p);
                    p = p * 2.08 + float3(13.1, 7.7, 5.3);
                    a *= 0.48;
                }
                return v;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.dirWS = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 dir = normalize(IN.dirWS);
                float h = dir.y;
                float3 sunDir = normalize(_SunDir.xyz + float3(0.0001, 0.0, 0.0));

                // 1. Clear Sunlit Destiny Cosmodrome / EDZ Golden-Hour Sky Gradient
                // Upper sky: crisp blue-slate (#3B5B82 -> #6889A8)
                // Horizon: bright sunlit warm peach-gold (#D9C5A3 -> #E8D4B0) blending into bright horizon fog (0.64, 0.68, 0.72)
                half3 horizonPeach = _HorizonColor.rgb;
                half3 horizonGold = half3(0.910h, 0.831h, 0.690h); // #E8D4B0
                float sunAzimuth = saturate(dot(normalize(float3(dir.x, 0.0, dir.z) + 0.0001), normalize(float3(sunDir.x, 0.0, sunDir.z) + 0.0001)) * 0.5 + 0.5);
                half3 horizonTint = lerp(horizonPeach, horizonGold, sunAzimuth * 0.65);

                half3 sky = lerp(horizonTint, _MidColor.rgb, saturate(pow(max(h, 0.0), 0.36)));
                sky = lerp(sky, _ZenithColor.rgb, saturate(pow(max(h, 0.0), 1.05)));

                // Below horizon: bright misty sky-haze matching distance fog (0.64, 0.68, 0.72)
                half3 fogMist = half3(0.64h, 0.68h, 0.72h);
                half3 valleyMist = half3(0.46h, 0.50h, 0.56h);
                half3 belowSky = lerp(fogMist, valleyMist, saturate(pow(max(-h, 0.0), 0.55)));
                sky = lerp(belowSky, sky, smoothstep(-0.08, 0.07, h));

                // 2. Warm Soft Golden-Hour Sun Glow (sunlit, clamped <= 1.15 so never blinding white)
                float sunDot = saturate(dot(dir, sunDir));
                float sunHalo = pow(sunDot, 4.0) * 0.22 + pow(sunDot, 24.0) * 0.28 + smoothstep(0.9965, 0.9992, sunDot) * 0.32;
                sky += _SunColor.rgb * sunHalo * smoothstep(-0.06, 0.10, h);

                // 3. Bright Sunlit Cream & Gold Drifting Clouds
                float cloudFade = smoothstep(0.02, 0.20, h) * smoothstep(0.96, 0.30, h);
                if (cloudFade > 0.001)
                {
                    float2 cloudUV = dir.xz / (max(h, 0.06) + 0.26);
                    float drift = _Time.y * 0.007;

                    float3 p1 = float3(cloudUV * 0.60 + float2(drift, drift * 0.32), 1.4);
                    float cBase = fbm3(p1);
                    float cDetail = noise3D(float3(cloudUV * 1.55 - float2(drift * 0.5, -drift * 0.25), 4.7));
                    float cloudDensity = smoothstep(0.44, 0.78, cBase * 0.72 + cDetail * 0.32);

                    float sunLit = saturate(0.45 + sunAzimuth * 0.45 + (1.0 - cDetail) * 0.25);
                    half3 cloudShadow = half3(0.68h, 0.73h, 0.79h);
                    half3 cloudCream = _NebulaColorA.rgb;
                    half3 cloudGold = _NebulaColorB.rgb;
                    half3 cloudCol = lerp(cloudShadow, cloudCream, smoothstep(0.20, 0.68, sunLit));
                    cloudCol = lerp(cloudCol, cloudGold, smoothstep(0.62, 0.96, sunLit) * 0.65);

                    sky = lerp(sky, cloudCol, cloudDensity * cloudFade * saturate(_NebulaIntensity) * 0.72);
                }

                // 4. Bright Horizon Mist Band (blends seamlessly into linear distance fog (0.64, 0.68, 0.72))
                float horizonMist = exp(-abs(h - 0.005) * 10.5);
                sky = lerp(sky, lerp(fogMist, horizonTint, 0.42), horizonMist * 0.58);

                // Safe sunlit radiance cap (<= 1.15, never blinding white)
                sky = clamp(sky, half3(0.0h, 0.0h, 0.0h), half3(1.15h, 1.12h, 1.06h));

                return half4(sky, 1.0);
            }
            ENDHLSL
        }
    }
}

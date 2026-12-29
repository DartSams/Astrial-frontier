Shader "AstralFrontier/AstralCelShader"
{
    Properties
    {
        _Color ("Base Color", Color) = (0.92, 0.90, 0.86, 1)
        _MainTex ("Albedo (RGB)", 2D) = "white" {}
        _BaseMap ("Base Map (URP Albedo)", 2D) = "white" {}
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Range(0.0, 2.5)) = 1.0
        _TriplanarScale ("Triplanar World Scale (0 = UV)", Range(0.0, 2.0)) = 0.0
        _TriplanarObjectSpace ("Triplanar In Object Space (moving guns/viewmodels)", Range(0.0, 1.0)) = 0.0
        _ShadowColor ("Shadow Tint", Color) = (0.38, 0.40, 0.44, 1)
        _RampThreshold ("Wrap Diffuse Bias", Range(0.0, 1.0)) = 0.42
        _RampSmooth ("Lighting Smoothness", Range(0.001, 0.25)) = 0.18
        _RimColor ("Rim Highlight Color", Color) = (1.0, 0.92, 0.76, 1)
        _RimPower ("Rim Power", Range(0.5, 8.0)) = 3.8
        _RimIntensity ("Rim Intensity", Range(0.0, 2.0)) = 0.28
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)
        _EmissionStrength ("Emission Strength", Range(0.0, 8.0)) = 0.0
        _Metallic ("Metallic", Range(0.0, 1.0)) = 0.18
        _Smoothness ("Smoothness", Range(0.05, 0.95)) = 0.36
        _WeatheringStrength ("Weathered Stone/Iron Grit", Range(0.0, 1.0)) = 0.35
    }

    // Unity 6 / URP 17 Fast Daylight PBR + Single-Sample / Triplanar Normal Mapping SubShader
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        LOD 250

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _BaseMap_ST;
                float4 _BumpMap_ST;
                half4 _Color;
                half _BumpScale;
                half _TriplanarScale;
                half _TriplanarObjectSpace;
                half4 _ShadowColor;
                half _RampThreshold;
                half _RampSmooth;
                half4 _RimColor;
                half _RimPower;
                half _RimIntensity;
                half4 _EmissionColor;
                half _EmissionStrength;
                half _Metallic;
                half _Smoothness;
                half _WeatheringStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                float fogFactor : TEXCOORD3;
                float4 tangentWS : TEXCOORD4;
                float3 positionOS : TEXCOORD5;
                float3 normalOS : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            half EvalGGXSpecular(half3 N, half3 V, half3 L, half roughness, half3 F0, out half3 F)
            {
                half3 H = normalize(V + L);
                half NdotL = max(dot(N, L), 0.001h);
                half NdotV = max(dot(N, V), 0.001h);
                half NdotH = max(dot(N, H), 0.0h);
                half VdotH = max(dot(V, H), 0.0h);

                half a = max(roughness * roughness, 0.02h);
                half a2 = a * a;
                half denom = (NdotH * NdotH * (a2 - 1.0h) + 1.0h);
                half D = a2 / max(3.14159265h * denom * denom, 0.0001h);

                half k = (roughness + 1.0h);
                k = (k * k) * 0.125h;
                half gV = NdotV / (NdotV * (1.0h - k) + k);
                half gL = NdotL / (NdotL * (1.0h - k) + k);
                half G = gV * gL;

                half oneMinusVdotH = 1.0h - VdotH;
                half oneMinus2 = oneMinusVdotH * oneMinusVdotH;
                F = F0 + (1.0h - F0) * (oneMinus2 * oneMinus2 * oneMinusVdotH);
                return min((D * G) / max(4.0h * NdotV * NdotL, 0.001h), 3.0h);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);

                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS, IN.tangentOS);

                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.tangentWS = float4(normInputs.tangentWS, IN.tangentOS.w * GetOddNegativeScale());
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.positionOS = IN.positionOS.xyz;
                OUT.normalOS = IN.normalOS;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                half3 geomN = normalize(IN.normalWS);
                half3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));
                half3 N = geomN;
                half4 tex = half4(1.0h, 1.0h, 1.0h, 1.0h);

                // Fast branch: UV-mapped models do ONE _BaseMap + ONE _BumpMap fetch (2 fetches total).
                // Only run triplanar when _TriplanarScale > 0.001 (procedural islands/bridges/UV-less props).
                if (_TriplanarScale > 0.001h)
                {
                    half3 triN = (_TriplanarObjectSpace > 0.5h) ? normalize(IN.normalOS) : geomN;
                    float3 triBasePos = (_TriplanarObjectSpace > 0.5h) ? IN.positionOS : IN.positionWS;
                    float3 triPos = triBasePos * _TriplanarScale;
                    half3 triW = abs(triN);
                    triW = triW * triW;
                    triW /= max(triW.x + triW.y + triW.z, 0.0001h);

                    float2 uvX = triPos.zy;
                    float2 uvY = triPos.xz;
                    float2 uvZ = triPos.xy;

                    half4 texX = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvX);
                    half4 texY = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvY);
                    half4 texZ = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvZ);
                    tex = (texX * triW.x + texY * triW.y + texZ * triW.z) * _Color;

                    half3 tnX = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvX), _BumpScale);
                    half3 tnY = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvY), _BumpScale);
                    half3 tnZ = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvZ), _BumpScale);

                    half3 nX = half3(tnX.xy + triN.zy, abs(tnX.z) * triN.x);
                    half3 nY = half3(tnY.xy + triN.xz, abs(tnY.z) * triN.y);
                    half3 nZ = half3(tnZ.xy + triN.xy, abs(tnZ.z) * triN.z);

                    half3 triBlended = nX.zyx * triW.x + nY.xzy * triW.y + nZ.xyz * triW.z;
                    if (_TriplanarObjectSpace > 0.5h)
                    {
                        triBlended = TransformObjectToWorldNormal(triBlended);
                    }
                    N = normalize(triBlended);
                }
                else
                {
                    tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv) * _Color;

                    float2 bumpUV = IN.uv * _BumpMap_ST.xy + _BumpMap_ST.zw;
                    half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, bumpUV), _BumpScale);

                    float tLenSq = dot(IN.tangentWS.xyz, IN.tangentWS.xyz);
                    if (tLenSq > 0.0001)
                    {
                        half3 T = normalize(IN.tangentWS.xyz);
                        float3 orthoT = T - geomN * dot(geomN, T);
                        float orthoLenSq = dot(orthoT, orthoT);
                        T = (orthoLenSq > 1e-8) ? (half3)(orthoT * rsqrt(orthoLenSq)) : T;
                        half tangentSign = (IN.tangentWS.w < 0.0h) ? -1.0h : 1.0h;
                        half3 B = cross(geomN, T) * tangentSign;
                        half3x3 TBN = half3x3(T, B, geomN);
                        N = normalize(mul(normalTS, TBN));
                    }
                }

                // Clean PBR material properties (zero expensive per-pixel procedural noise)
                half3 albedo = tex.rgb;
                half smoothness = saturate(_Smoothness);
                half roughness = clamp(1.0h - smoothness, 0.10h, 0.95h);
                half metallic = saturate(_Metallic);
                half3 F0 = lerp(half3(0.04h, 0.04h, 0.04h), albedo, metallic);

                // Main directional sunlight + URP shadows
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                float3 L = normalize(mainLight.direction);
                half atten = saturate(mainLight.shadowAttenuation * mainLight.distanceAttenuation);

                // Bright sunlit wrap-diffuse so shadow sides remain rich and readable
                half rawNdotL = dot(N, L);
                half wrapBias = lerp(0.18h, 0.32h, saturate(_RampThreshold));
                half wrapDiffuse = saturate((rawNdotL + wrapBias) / (1.0h + wrapBias));
                half litFactor = smoothstep(0.0h, 0.94h, wrapDiffuse) * lerp(0.32h, 1.0h, atten);

                // Bright Destiny daylight hemisphere ambient + Spherical Harmonics (ambientFloor >= 0.36)
                half hemi = saturate(N.y * 0.5h + 0.5h);
                half3 groundBounce = half3(0.36h, 0.34h, 0.31h);
                half3 skyBounce = half3(0.56h, 0.64h, 0.74h);
                half3 hemiAmbient = lerp(groundBounce, skyBounce, hemi);
                half3 shAmbient = max(SampleSH(N), half3(0.0h, 0.0h, 0.0h));
                half3 shadowTint = max(_ShadowColor.rgb, half3(0.36h, 0.36h, 0.38h));
                half3 ambientFloor = max(lerp(hemiAmbient, shAmbient, 0.50h), shadowTint * 0.95h);
                ambientFloor = max(ambientFloor, half3(0.36h, 0.36h, 0.36h));

                half3 kS;
                half specTerm = EvalGGXSpecular(N, V, L, roughness, F0, kS);
                half3 kD = (1.0h - kS) * (1.0h - metallic);

                half3 lightRadiance = min(mainLight.color, half3(3.2h, 3.0h, 2.8h));
                half3 directDiffuse = kD * albedo * lightRadiance * litFactor;
                half3 directSpec = kS * specTerm * lightRadiance * atten * 0.85h;
                half3 ambientContrib = albedo * ambientFloor;

                half3 color = ambientContrib + directDiffuse + directSpec;

                // Additional URP directional/point/spot lights (sky fill + warm landmark lights)
                #ifdef _ADDITIONAL_LIGHTS
                uint addCount = GetAdditionalLightsCount();
                for (uint li = 0u; li < addCount; li++)
                {
                    Light addLight = GetAdditionalLight(li, IN.positionWS);
                    float3 aL = normalize(addLight.direction);
                    half aAtten = saturate(addLight.distanceAttenuation * addLight.shadowAttenuation);
                    half aDiff = saturate(dot(N, aL) * 0.85h + 0.15h) * aAtten;
                    half3 aKS;
                    half aSpec = EvalGGXSpecular(N, V, aL, roughness, F0, aKS);
                    half3 aRad = min(addLight.color, half3(3.0h, 3.0h, 3.0h));
                    color += (kD * albedo * aDiff + aKS * aSpec * aAtten * 0.55h) * aRad;
                }
                #endif

                // Subtle golden-hour sunlit grazing rim highlight
                half fresnel = pow(1.0h - saturate(dot(V, N)), max(_RimPower, 1.5h));
                half3 goldenRimTint = lerp(_RimColor.rgb, half3(1.0h, 0.92h, 0.76h), 0.55h);
                half rimMask = saturate(rawNdotL * 0.45h + 0.55h) * lerp(0.40h, 1.0h, atten);
                half rimStrength = min(_RimIntensity, 0.55h) * 0.36h;
                half3 rimGlow = goldenRimTint * fresnel * rimMask * rimStrength;

                // Emission
                half emScale = (_EmissionStrength > 0.001h) ? _EmissionStrength : 1.0h;
                half3 emission = min(_EmissionColor.rgb * emScale, half3(2.2h, 2.2h, 2.2h));

                color += rimGlow + emission;
                color = clamp(color, half3(0.0h, 0.0h, 0.0h), half3(2.6h, 2.5h, 2.4h));
                color = MixFog(color, IN.fogFactor);

                return half4(color, tex.a);
            }
            ENDHLSL
        }

        // ShadowCaster Pass
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings ShadowPassVertex(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                float3 lightDirectionWS = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                output.positionCS = positionCS;
                return output;
            }

            half4 ShadowPassFragment(Varyings input) : SV_TARGET
            {
                return 0;
            }
            ENDHLSL
        }

        // DepthOnly Pass for URP Depth Prepass / SSAO
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }

            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings DepthOnlyVertex(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 DepthOnlyFragment(Varyings input) : SV_TARGET
            {
                return 0;
            }
            ENDHLSL
        }
    }

    // Built-in Render Pipeline Fallback SubShader (Bright Daylight PBR)
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200

        CGPROGRAM
        #pragma surface surf DestinyDaylight fullforwardshadows
        #pragma target 3.0

        sampler2D _MainTex;
        sampler2D _BaseMap;
        sampler2D _BumpMap;
        half _BumpScale;
        fixed4 _Color;
        fixed4 _ShadowColor;
        half _RampThreshold;
        half _RampSmooth;
        fixed4 _RimColor;
        half _RimPower;
        half _RimIntensity;
        fixed4 _EmissionColor;
        half _EmissionStrength;
        half _WeatheringStrength;

        struct Input
        {
            float2 uv_BaseMap;
            float2 uv_BumpMap;
            float3 viewDir;
        };

        half4 LightingDestinyDaylight(SurfaceOutput s, half3 lightDir, half3 viewDir, half atten)
        {
            half NdotL = dot(s.Normal, lightDir);
            half wrap = saturate((NdotL + 0.25h) / 1.25h);
            half lit = smoothstep(0.0h, 0.94h, wrap) * lerp(0.36h, 1.0h, atten);
            half3 h = normalize(lightDir + viewDir);
            half nh = saturate(dot(s.Normal, h));
            half spec = pow(nh, 28.0h) * 0.24h * atten;

            half3 shadowFloor = max(_ShadowColor.rgb, half3(0.36h, 0.36h, 0.38h));
            half3 litColor = lerp(shadowFloor, half3(1.0h, 1.0h, 1.0h), lit);

            half4 c;
            c.rgb = s.Albedo * _LightColor0.rgb * litColor + _LightColor0.rgb * spec;
            c.a = s.Alpha;
            return c;
        }

        void surf(Input IN, inout SurfaceOutput o)
        {
            fixed4 tex = tex2D(_BaseMap, IN.uv_BaseMap) * _Color;
            o.Albedo = tex.rgb;
            o.Alpha = tex.a;
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_BumpMap), _BumpScale);

            half rim = 1.0h - saturate(dot(normalize(IN.viewDir), o.Normal));
            half3 goldenRim = lerp(_RimColor.rgb, half3(1.0h, 0.92h, 0.76h), 0.55h);
            half3 rimGlow = goldenRim * pow(rim, max(_RimPower, 1.5h)) * min(_RimIntensity, 0.55h) * 0.35h;

            half emScale = (_EmissionStrength > 0.001h) ? _EmissionStrength : 1.0h;
            o.Emission = min(_EmissionColor.rgb * emScale + rimGlow, half3(2.2h, 2.2h, 2.2h));
        }
        ENDCG
    }

    Fallback "Universal Render Pipeline/Lit"
}

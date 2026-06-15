Shader "LightWalk/FloorLightMask"
{
    // 바닥 머티리얼: 등록된 광원들을 픽셀마다 "아날리틱하게" 평가해 그린다(텍스처 베이크 없음).
    // CoverageOf 수식은 C# LightSource2D.Coverage와 반드시 동일 — 단일 진실 소스.
    // 어둠(coverage < threshold) → clip()으로 폐기(검게가 아니라 비어 보이게). 경계는 픽셀 단위로 매끈.
    // URP 메인/추가 라이트를 받아 하드 터미네이터(밴드) 툰 음영을 입힌다.
    Properties
    {
        _LitColor ("Lit Color", Color) = (0.85, 0.82, 0.7, 1)
        _ShadowColor ("Shadow Tint", Color) = (0.30, 0.34, 0.45, 1)
        [Range] _ToonSteps ("Toon Steps", Range(1, 5)) = 2
        _ToonSmoothness ("Band Edge Smoothness", Range(0.001, 0.25)) = 0.03
        _ShadowStrength ("Received Shadow Strength", Range(0, 1)) = 1
        _RimColor ("Rim (Emissive) Color", Color) = (1.0, 0.92, 0.55, 1)
        _RimWidth ("Rim Width", Range(0.0, 0.3)) = 0.05
        _RimIntensity ("Rim Intensity", Range(1, 8)) = 3
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 200

        Pass
        {
            Name "FloorMaskForward"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            // URP 라이팅/그림자 키워드
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            #define LF_MAX_LIGHTS 32

            // LightField가 채우는 글로벌 — CPU와 동일한 광원 파라미터/임계값
            float4 _LFLightA[LF_MAX_LIGHTS];   // xy=pos, z=range, w=거리soft
            float4 _LFLightB[LF_MAX_LIGHTS];   // xy=dir, z=cosLimit, w=각도soft
            int    _LFLightCount;
            float  _LitThreshold;

            CBUFFER_START(UnityPerMaterial)
            float4 _LitColor;
            float4 _ShadowColor;
            float  _ToonSteps;
            float  _ToonSmoothness;
            float  _ShadowStrength;
            float4 _RimColor;
            float  _RimWidth;
            float  _RimIntensity;
            CBUFFER_END

            // 한 광원의 커버리지(0~1). C# LightSource2D.Coverage와 동일한 수식.
            float CoverageOf(float4 A, float4 B, float2 p)
            {
                float2 toP = p - A.xy;
                float dist = length(toP);
                float radial = saturate(1.0 - (dist - (A.z - A.w)) / max(A.w, 1e-4));
                if (radial <= 0.0) return 0.0;
                float c = dist > 1e-5 ? dot(toP / dist, B.xy) : 1.0;
                float ang = saturate((c - B.z) / max(B.w, 1e-4));
                return radial * ang;
            }

            float FieldCoverage(float2 p)
            {
                float best = 0.0;
                [loop]
                for (int i = 0; i < _LFLightCount; i++)
                {
                    best = max(best, CoverageOf(_LFLightA[i], _LFLightB[i], p));
                    if (best >= 1.0) break;
                }
                return best;
            }

            // 0~1 입력을 N개 밴드로 양자화(하드 터미네이터 + 경계 약간만 부드럽게)
            float ToonBand(float x)
            {
                float steps = max(1.0, _ToonSteps);
                float scaled = saturate(x) * steps;
                float lower = floor(scaled);
                float f = scaled - lower;
                float e = _ToonSmoothness * steps;
                float blend = smoothstep(0.5 - e, 0.5 + e, f);
                return (lower + blend) / steps;
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };
            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float  fogFactor   : TEXCOORD2;
            };

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs p = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs   n = GetVertexNormalInputs(IN.normalOS);
                OUT.positionHCS = p.positionCS;
                OUT.positionWS  = p.positionWS;
                OUT.normalWS    = n.normalWS;
                OUT.fogFactor   = ComputeFogFactor(p.positionCS.z);
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                // 광원들을 픽셀에서 직접 평가(게임플레이 Coverage와 동일)
                float coverage = FieldCoverage(IN.positionWS.xz);

                // 어둠 = 바닥 없음 → 폐기. 아날리틱이라 경계가 픽셀 단위로 매끈.
                clip(coverage - _LitThreshold);

                float3 N = normalize(IN.normalWS);
                half3 albedo = _LitColor.rgb;

                // 광량을 "연속값"으로 다 합친 뒤, 마지막에 한 번만 밴드화 → 또렷한 툰 계단.
                float  rawAmt  = 0.0;
                half3  tintSum = 0.0;

                // 메인 라이트(디렉셔널)
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                float ndl = dot(N, mainLight.direction) * 0.5 + 0.5;
                float shadowAtten = lerp(1.0, mainLight.shadowAttenuation, _ShadowStrength);
                float aMain = ndl * shadowAtten * mainLight.distanceAttenuation;
                rawAmt  += aMain;
                tintSum += mainLight.color * aMain;

                // 추가 라이트(포인트/스포트 등 UnityEngine.Light)
            #ifdef _ADDITIONAL_LIGHTS
                uint addCount = GetAdditionalLightsCount();
                for (uint li = 0u; li < addCount; li++)
                {
                    Light L = GetAdditionalLight(li, IN.positionWS);
                    float andl = dot(N, L.direction) * 0.5 + 0.5;
                    float aAmt = andl * L.shadowAttenuation * L.distanceAttenuation;
                    rawAmt  += aAmt;
                    tintSum += L.color * aAmt;
                }
            #endif

                half3 tint = rawAmt > 1e-4 ? tintSum / rawAmt : half3(1, 1, 1);
                float lightAmt = ToonBand(saturate(rawAmt));

                half3 color = lerp(_ShadowColor.rgb * albedo, albedo * saturate(tint), lightAmt);
                color = saturate(color);

                // 경계 emissive 림(가독성)
                float rim = smoothstep(_LitThreshold + _RimWidth, _LitThreshold, coverage);
                color = lerp(color, _RimColor.rgb * _RimIntensity, rim);

                color = MixFog(color, IN.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

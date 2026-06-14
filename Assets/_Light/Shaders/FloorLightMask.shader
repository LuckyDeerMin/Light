Shader "LightWalk/FloorLightMask"
{
    // 바닥 머티리얼: 게임플레이와 "정확히 같은" 마스크 데이터를 샘플해 그린다.
    // 어둠 = 바닥 없음 → clip()으로 프래그먼트 폐기(검게가 아니라 비어 보이게).
    Properties
    {
        _LitColor ("Lit Color", Color) = (0.85, 0.82, 0.7, 1)
        _RimColor ("Rim (Emissive) Color", Color) = (1.0, 0.92, 0.55, 1)
        _RimWidth ("Rim Width", Range(0.0, 0.3)) = 0.05
        _RimIntensity ("Rim Intensity", Range(1, 8)) = 3
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 100

        Pass
        {
            Name "FloorMask"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_LightMask);
            SAMPLER(sampler_LightMask);

            // LightField가 채우는 글로벌 — CPU와 동일한 매핑/임계값
            float4 _FloorMin;    // xy = world floorMin (X, Z)
            float4 _FloorSize;   // xy = world floorSize (X, Z)
            float  _LitThreshold;

            float4 _LitColor;
            float4 _RimColor;
            float  _RimWidth;
            float  _RimIntensity;

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
            };

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs p = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = p.positionCS;
                OUT.positionWS  = p.positionWS;
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                // 게임플레이(LightField.WorldToUV)와 동일한 매핑
                float2 uv = (IN.positionWS.xz - _FloorMin.xy) / _FloorSize.xy;
                float coverage = SAMPLE_TEXTURE2D(_LightMask, sampler_LightMask, uv).r;

                // 하드 터미네이터: 어둠은 폐기 → 바닥이 없는 허공(void)
                clip(coverage - _LitThreshold);

                // 경계 림(emissive)으로 빛 끝을 또렷하게
                float rim = smoothstep(_LitThreshold + _RimWidth, _LitThreshold, coverage);
                half3 col = lerp(_LitColor.rgb, _RimColor.rgb * _RimIntensity, rim);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

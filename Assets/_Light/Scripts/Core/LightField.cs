using System.Collections.Generic;
using UnityEngine;

namespace LightWalk.Core
{
    /// <summary>
    /// 빛의 단일 진실 소스 = 등록된 LightSource2D들의 집합.
    /// 두 소비자가 "같은 수식"으로 같은 광원 파라미터를 평가한다:
    ///   - CPU(게임플레이): IsLit/Coverage가 광원을 직접 max로 합산.
    ///   - GPU(비주얼): 광원 파라미터(A,B 배열)를 셰이더 글로벌로 넘기면 바닥 셰이더가
    ///     동일한 CoverageOf 수식으로 픽셀마다 평가.
    /// 텍스처 베이크가 없으므로 해상도/광원 수와 무관하게 가볍고 경계가 매끈하다.
    /// </summary>
    [ExecuteAlways]
    public class LightField : MonoBehaviour
    {
        public static LightField Instance { get; private set; }

        public const int MaxLights = 32;   // 셰이더 배열 크기와 일치해야 함

        [Header("판정")]
        [Range(0f, 1f), Tooltip("이 값 이상이면 '빛'으로 판정 = 밟을 수 있음")]
        public float litThreshold = 0.5f;

        readonly List<LightSource2D> _sources = new List<LightSource2D>();
        readonly Vector4[] _gpuA = new Vector4[MaxLights];
        readonly Vector4[] _gpuB = new Vector4[MaxLights];

        static readonly int LightAId = Shader.PropertyToID("_LFLightA");
        static readonly int LightBId = Shader.PropertyToID("_LFLightB");
        static readonly int LightCountId = Shader.PropertyToID("_LFLightCount");
        static readonly int ThresholdId = Shader.PropertyToID("_LitThreshold");

        void OnEnable() { Instance = this; }
        void OnDisable() { if (Instance == this) Instance = null; }

        public void Register(LightSource2D src)
        {
            if (!_sources.Contains(src)) _sources.Add(src);
        }

        public void Unregister(LightSource2D src)
        {
            _sources.Remove(src);
        }

        // 광원이 움직여도 매 프레임 globals만 갱신 → 거의 공짜. (이전의 MarkDirty/Build 불필요)
        void LateUpdate() => PushToGpu();

        void PushToGpu()
        {
            int n = 0;
            for (int i = 0; i < _sources.Count && n < MaxLights; i++)
            {
                var s = _sources[i];
                if (s == null || !s.isActiveAndEnabled) continue;
                s.GetParams(out Vector4 a, out Vector4 b);
                _gpuA[n] = a;
                _gpuB[n] = b;
                n++;
            }
            // 미사용 슬롯은 0으로(coverage 0). 배열 길이는 항상 MaxLights 고정.
            for (int i = n; i < MaxLights; i++) { _gpuA[i] = Vector4.zero; _gpuB[i] = Vector4.zero; }

            Shader.SetGlobalVectorArray(LightAId, _gpuA);
            Shader.SetGlobalVectorArray(LightBId, _gpuB);
            Shader.SetGlobalInt(LightCountId, n);
            Shader.SetGlobalFloat(ThresholdId, litThreshold);
        }

        /// <summary>월드 위치의 빛 커버리지(0~1) — 광원들을 직접 합산(가장 밝은 값).</summary>
        public float Coverage(Vector3 worldPos)
        {
            Vector2 xz = new Vector2(worldPos.x, worldPos.z);
            float best = 0f;
            for (int i = 0; i < _sources.Count; i++)
            {
                var s = _sources[i];
                if (s == null || !s.isActiveAndEnabled) continue;
                float c = s.Coverage(xz);
                if (c > best) best = c;
                if (best >= 1f) break;
            }
            return best;
        }

        /// <summary>이 월드 위치가 '빛 위'인가 = 밟을 수 있는가.</summary>
        public bool IsLit(Vector3 worldPos) => Coverage(worldPos) >= litThreshold;
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace LightWalk.Core
{
    /// <summary>
    /// 빛 마스크의 단일 진실 소스(single source of truth).
    /// 같은 마스크 데이터를 CPU(게임플레이 판정)와 GPU(바닥 셰이더)가 동시에 소비한다.
    /// → 둘이 같은 데이터를 읽으니 "눈으로 본 빛 끝"과 "실제 추락선"이 절대 어긋나지 않는다.
    ///
    /// 여러 개의 LightSource2D를 합쳐(max) 마스크를 만든다.
    /// 광원이 움직이면 MarkDirty() → 다음 프레임에 Build() 1회만.
    /// 정적이면 굽지 않는다(= 1주차 원칙 유지). GPU readback은 절대 쓰지 않는다.
    /// </summary>
    [ExecuteAlways]
    public class LightField : MonoBehaviour
    {
        public static LightField Instance { get; private set; }

        [Header("바닥 평면 (XZ)")]
        [Tooltip("바닥 사각형의 최소 모서리 (world X, Z)")]
        public Vector2 floorMin = new Vector2(-10f, -10f);
        [Tooltip("바닥 사각형의 크기 (world X, Z)")]
        public Vector2 floorSize = new Vector2(20f, 20f);
        [Tooltip("바닥 평면의 월드 Y 높이")]
        public float floorY = 0f;

        [Header("마스크")]
        [Tooltip("마스크 텍스처 한 변의 텍셀 수")]
        public int maskResolution = 256;
        [Range(0f, 1f), Tooltip("이 값 이상이면 '빛'으로 판정 = 밟을 수 있음")]
        public float litThreshold = 0.5f;

        // 등록된 광원들
        readonly List<LightSource2D> _sources = new List<LightSource2D>();

        // 같은 마스크의 두 표현
        float[] _coverage;    // CPU 소비자(게임플레이)
        Texture2D _maskTex;   // GPU 소비자(셰이더)
        bool _dirty = true;

        static readonly int MaskId = Shader.PropertyToID("_LightMask");
        static readonly int FloorMinId = Shader.PropertyToID("_FloorMin");
        static readonly int FloorSizeId = Shader.PropertyToID("_FloorSize");
        static readonly int ThresholdId = Shader.PropertyToID("_LitThreshold");

        void OnEnable()
        {
            Instance = this;
            _dirty = true;
        }

        void OnDisable()
        {
            if (Instance == this) Instance = null;
        }

        void OnValidate()
        {
            if (maskResolution < 4) maskResolution = 4;
            _dirty = true;
        }

        void LateUpdate()
        {
            // 광원이 움직였으면 이번 프레임에 한 번만 다시 굽는다.
            if (_dirty) Build();
        }

        public void Register(LightSource2D src)
        {
            if (!_sources.Contains(src)) { _sources.Add(src); _dirty = true; }
        }

        public void Unregister(LightSource2D src)
        {
            if (_sources.Remove(src)) _dirty = true;
        }

        /// <summary>광원이 움직이거나 파라미터가 바뀌면 호출. 다음 프레임에 Build 1회.</summary>
        public void MarkDirty() => _dirty = true;

        /// <summary>마스크 생성 → CPU 배열 + GPU 텍스처 + 셰이더 글로벌을 모두 채운다.</summary>
        public void Build()
        {
            _dirty = false;
            int res = maskResolution;
            if (_coverage == null || _coverage.Length != res * res)
                _coverage = new float[res * res];

            if (_maskTex == null || _maskTex.width != res)
            {
                _maskTex = new Texture2D(res, res, TextureFormat.R8, false, true)
                {
                    name = "LightMask",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
            }

            var pixels = new Color32[res * res];
            for (int y = 0; y < res; y++)
            {
                for (int x = 0; x < res; x++)
                {
                    // 텍셀 중심의 월드 XZ
                    Vector2 uv = new Vector2((x + 0.5f) / res, (y + 0.5f) / res);
                    Vector2 worldXZ = floorMin + Vector2.Scale(uv, floorSize);

                    float c = SampleCoverage(worldXZ);
                    int i = y * res + x;
                    _coverage[i] = c;
                    byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(c * 255f), 0, 255);
                    pixels[i] = new Color32(b, b, b, 255);
                }
            }
            _maskTex.SetPixels32(pixels);
            _maskTex.Apply(false, false);

            // 셰이더 글로벌 — 셰이더도 정확히 같은 매핑/임계값을 쓰게 한다
            Shader.SetGlobalTexture(MaskId, _maskTex);
            Shader.SetGlobalVector(FloorMinId, new Vector4(floorMin.x, floorMin.y, 0, 0));
            Shader.SetGlobalVector(FloorSizeId, new Vector4(floorSize.x, floorSize.y, 0, 0));
            Shader.SetGlobalFloat(ThresholdId, litThreshold);
        }

        /// <summary>모든 광원의 커버리지를 합친다(가장 밝은 값).</summary>
        float SampleCoverage(Vector2 worldXZ)
        {
            float best = 0f;
            for (int i = 0; i < _sources.Count; i++)
            {
                var s = _sources[i];
                if (s == null || !s.isActiveAndEnabled) continue;
                float c = s.Coverage(worldXZ);
                if (c > best) best = c;
            }
            return best;
        }

        // ---- 좌표 글루: 한 곳에 박아둔 유일한 매핑(셰이더와 동일) ----

        public Vector2 WorldToUV(Vector3 worldPos)
        {
            return new Vector2(
                (worldPos.x - floorMin.x) / floorSize.x,
                (worldPos.z - floorMin.y) / floorSize.y);
        }

        /// <summary>월드 위치의 빛 커버리지(0~1)를 CPU 마스크에서 읽는다.</summary>
        public float Coverage(Vector3 worldPos)
        {
            if (_coverage == null) Build();
            Vector2 uv = WorldToUV(worldPos);
            if (uv.x < 0f || uv.x > 1f || uv.y < 0f || uv.y > 1f) return 0f;

            int res = maskResolution;
            int tx = Mathf.Clamp((int)(uv.x * res), 0, res - 1);
            int ty = Mathf.Clamp((int)(uv.y * res), 0, res - 1);
            return _coverage[ty * res + tx];
        }

        /// <summary>이 월드 위치가 '빛 위'인가 = 밟을 수 있는가.</summary>
        public bool IsLit(Vector3 worldPos) => Coverage(worldPos) >= litThreshold;

        // 씬 뷰에서 바닥 영역 시각화
        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Vector3 a = new Vector3(floorMin.x, floorY, floorMin.y);
            Vector3 b = new Vector3(floorMin.x + floorSize.x, floorY, floorMin.y);
            Vector3 c = new Vector3(floorMin.x + floorSize.x, floorY, floorMin.y + floorSize.y);
            Vector3 d = new Vector3(floorMin.x, floorY, floorMin.y + floorSize.y);
            Gizmos.DrawLine(a, b); Gizmos.DrawLine(b, c);
            Gizmos.DrawLine(c, d); Gizmos.DrawLine(d, a);
        }
    }
}

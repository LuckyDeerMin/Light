using UnityEngine;

namespace LightWalk.Core
{
    /// <summary>
    /// 바닥(XZ) 평면에 투영된 2D 광원의 베이스.
    /// 광원은 통일된 파라미터(A,B 두 vec4)로 표현하고, 커버리지는 단 하나의 수식으로 계산한다.
    /// → 이 수식을 HLSL(FloorLightMask)에도 똑같이 두어, CPU(게임플레이)와 GPU(비주얼)가
    ///   같은 결과를 낸다. 텍스처 베이크 없이 매 프레임 아날리틱하게 평가하므로
    ///   해상도/광원 수와 무관하게 가볍고, 경계도 매끈하다.
    ///
    /// 통일 파라미터:
    ///   A.xy = 광원 위치(XZ), A.z = 반경/사거리, A.w = 거리 소프트니스
    ///   B.xy = 빔 방향(XZ, omni는 무시), B.z = cosLimit(omni는 -2 → 전방향), B.w = 각도 소프트니스
    /// </summary>
    [ExecuteAlways]
    public abstract class LightSource2D : MonoBehaviour
    {
        LightField _field;

        protected Vector2 PositionXZ => new Vector2(transform.position.x, transform.position.z);
        protected LightField Field => _field;

        /// <summary>GPU/CPU 공통 파라미터. 파생 타입이 자기 모양을 A,B로 인코딩한다.</summary>
        public abstract void GetParams(out Vector4 a, out Vector4 b);

        /// <summary>단일 커버리지 수식(0~1). HLSL CoverageOf와 반드시 동일해야 한다.</summary>
        public float Coverage(Vector2 worldXZ)
        {
            GetParams(out Vector4 a, out Vector4 b);
            Vector2 toP = worldXZ - new Vector2(a.x, a.y);
            float dist = toP.magnitude;

            // 거리 감쇠: dist <= range-soft → 1, dist >= range → 0
            float radial = Mathf.Clamp01(1f - (dist - (a.z - a.w)) / Mathf.Max(a.w, 1e-4f));
            if (radial <= 0f) return 0f;

            // 각도 감쇠: 빔 방향과의 코사인 비교 (omni는 cosLimit=-2라 항상 1)
            float c = dist > 1e-5f ? Vector2.Dot(toP / dist, new Vector2(b.x, b.y)) : 1f;
            float ang = Mathf.Clamp01((c - b.z) / Mathf.Max(b.w, 1e-4f));

            return radial * ang;
        }

        protected virtual void OnEnable()
        {
            Acquire();
            _field?.Register(this);
        }

        protected virtual void OnDisable()
        {
            _field?.Unregister(this);
        }

        // LightField보다 먼저 켜졌을 수 있으니 늦게라도 등록을 보장
        protected virtual void Update()
        {
            if (_field == null)
            {
                Acquire();
                _field?.Register(this);
            }
        }

        void Acquire()
        {
            if (_field == null)
                _field = LightField.Instance != null ? LightField.Instance : FindFirstObjectByType<LightField>();
        }
    }
}

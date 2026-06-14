using UnityEngine;

namespace LightWalk.Core
{
    /// <summary>
    /// 바닥(XZ) 평면에 투영된 2D 광원의 베이스.
    /// 자신의 Transform이 움직이면 LightField에 MarkDirty를 알려 마스크를 다시 굽게 한다.
    /// 파생 타입은 Coverage(worldXZ) 한 메서드만 구현하면 된다.
    /// </summary>
    [ExecuteAlways]
    public abstract class LightSource2D : MonoBehaviour
    {
        LightField _field;
        Vector3 _lastPos;
        Quaternion _lastRot;

        /// <summary>광원 위치의 XZ 투영.</summary>
        protected Vector2 PositionXZ => new Vector2(transform.position.x, transform.position.z);

        /// <summary>이 광원이 바닥 점(worldXZ)에 주는 빛 커버리지(0~1).</summary>
        public abstract float Coverage(Vector2 worldXZ);

        protected LightField Field => _field;

        void OnEnable()
        {
            Acquire();
            _field?.Register(this);
            CacheTransform();
        }

        void OnDisable()
        {
            _field?.Unregister(this);
        }

        void OnValidate()
        {
            Acquire();
            _field?.MarkDirty();
        }

        void Update()
        {
            if (_field == null) { Acquire(); _field?.Register(this); }
            if (_field == null) return;

            if (transform.position != _lastPos || transform.rotation != _lastRot)
            {
                CacheTransform();
                _field.MarkDirty();
            }
        }

        void Acquire()
        {
            if (_field == null)
                _field = LightField.Instance != null ? LightField.Instance : FindFirstObjectByType<LightField>();
        }

        void CacheTransform()
        {
            _lastPos = transform.position;
            _lastRot = transform.rotation;
        }
    }
}

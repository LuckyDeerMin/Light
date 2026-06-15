using UnityEngine;

namespace LightWalk.Gameplay
{
    /// <summary>
    /// 들 수 있는 물리 오브젝트(빛 구슬 등).
    /// 평소엔 Rigidbody 중력으로 바닥에 떨어져 있고,
    /// 들리면 kinematic으로 전환되어 PlayerCarry가 위치를 운전한다.
    /// 놓으면(Release) 다시 dynamic이 되어 중력으로 떨어진다. 던지기는 Release(velocity).
    ///
    /// 추락 복구: 발판 위에 안착(sleeping)할 때마다 그 지점을 안전 지점으로 기억하고,
    /// respawnY 아래로 떨어지면 마지막 안전 지점(없으면 플레이어 근처)으로 되돌린다.
    /// 구슬은 핵심 광원이라 void로 영영 잃어버리면 안 되기 때문.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Carryable : MonoBehaviour
    {
        [Tooltip("이 Y 아래로 떨어지면 안전 지점으로 복구")]
        public float respawnY = -15f;

        public bool IsHeld { get; private set; }

        Rigidbody _rb;
        Transform _player;
        Vector3 _lastSafePos;
        bool _hasSafe;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.useGravity = true;
            _lastSafePos = transform.position;   // 시작 위치는 유효한 자리로 간주
            _hasSafe = true;
        }

        void Start()
        {
            var pmc = FindFirstObjectByType<PlayerMaskController>();
            if (pmc != null) _player = pmc.transform;
        }

        void FixedUpdate()
        {
            if (IsHeld) return;

            // 발판 위에 완전히 안착(sleeping)했을 때를 안전 지점으로 기록
            if (!_rb.isKinematic && _rb.IsSleeping())
            {
                _lastSafePos = transform.position;
                _hasSafe = true;
            }

            if (transform.position.y < respawnY)
                RespawnToSafe();
        }

        void RespawnToSafe()
        {
            Vector3 target = _hasSafe ? _lastSafePos
                            : (_player != null ? _player.position + Vector3.up : Vector3.up);

            _rb.isKinematic = false;
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            transform.position = target + Vector3.up * 0.5f;   // 살짝 띄워 바닥 파고듦 방지
            _rb.WakeUp();
        }

        /// <summary>들기: 물리를 멈추고 PlayerCarry가 위치를 운전하게 한다.</summary>
        public void Hold()
        {
            IsHeld = true;
            _rb.isKinematic = true;
        }

        /// <summary>놓기/던지기: dynamic 복귀 + 속도 부여(0이면 그냥 떨어짐).</summary>
        public void Release(Vector3 velocity)
        {
            IsHeld = false;
            _rb.isKinematic = false;
            _rb.linearVelocity = velocity;
        }

        /// <summary>들린 동안 위치를 운전(kinematic이므로 MovePosition 사용).</summary>
        public void MoveTo(Vector3 worldPos)
        {
            _rb.MovePosition(worldPos);
        }
    }
}

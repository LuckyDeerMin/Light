using UnityEngine;
using LightWalk.Core;

namespace LightWalk.Gameplay
{
    /// <summary>
    /// 적. 빛/그림자와 무관하게 발판(Ground 등 콜라이더) 위를 물리로 돌아다닌다.
    /// 플레이어가 detectRange 안에 들면 달려들고(chase),
    ///   - startleRange 안 → 플레이어가 놀라 구슬을 떨어뜨림
    ///   - contactRange 안 + 몸 겹침 → 플레이어 사망(게임오버)
    ///   - 플레이어가 위에서 내려오며 닿음 → 적이 밟혀 죽고 플레이어는 튐
    /// 플레이어엔 콜라이더가 없으므로 플레이어와의 판정은 거리 기반(결정적).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Enemy : MonoBehaviour
    {
        [Header("감지 / 추적")]
        [Tooltip("이 거리 안에 플레이어가 들어오면 추격 시작")]
        public float detectRange = 9f;
        [Tooltip("추격 속도")]
        public float chaseSpeed = 6.5f;
        [Tooltip("플레이어가 놀라 구슬을 떨어뜨리는 거리")]
        public float startleRange = 4.5f;
        [Tooltip("죽음/밟기 판정 거리(수평)")]
        public float contactRange = 1.0f;

        [Header("몸체")]
        [Tooltip("밟기/겹침 판정용 대략 높이")]
        public float bodyHeight = 1.6f;

        [Header("은신")]
        [Tooltip("빛 밖(어둠)에 있으면 안 보이게 한다. 가까이 와도 어둠 속이면 눈에 안 띔")]
        public bool hideInDark = true;

        Rigidbody _rb;
        PlayerMaskController _player;
        PlayerCarry _carry;
        LightField _field;
        Renderer[] _renderers;
        bool _dead;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.useGravity = true;
            _rb.freezeRotation = true;   // 넘어지지 않게
            _renderers = GetComponentsInChildren<Renderer>();
        }

        void Start()
        {
            _player = FindFirstObjectByType<PlayerMaskController>();
            if (_player != null) _carry = _player.GetComponent<PlayerCarry>();
            _field = LightField.Instance != null ? LightField.Instance : FindFirstObjectByType<LightField>();
        }

        // 어둠 속이면 렌더러를 꺼서 안 보이게 (게임플레이 판정은 계속 동작)
        void UpdateVisibility()
        {
            if (_renderers == null) return;
            bool visible = !hideInDark || (_field != null && _field.IsLit(transform.position));
            for (int i = 0; i < _renderers.Length; i++)
                if (_renderers[i] != null) _renderers[i].enabled = visible;
        }

        void FixedUpdate()
        {
            if (_dead || _player == null) return;

            Vector3 flat = _player.transform.position - transform.position;
            flat.y = 0f;
            float distXZ = flat.magnitude;

            Vector3 vel = _rb.linearVelocity;
            if (distXZ <= detectRange && distXZ > 0.01f)
            {
                Vector3 dir = flat / distXZ;
                vel.x = dir.x * chaseSpeed;
                vel.z = dir.z * chaseSpeed;
                transform.rotation = Quaternion.LookRotation(dir, Vector3.up);  // 플레이어를 노려봄
            }
            else
            {
                vel.x = 0f; vel.z = 0f;
            }
            _rb.linearVelocity = vel;
        }

        void Update()
        {
            if (_dead || _player == null) return;

            UpdateVisibility();

            Vector3 flat = _player.transform.position - transform.position;
            flat.y = 0f;
            float distXZ = flat.magnitude;

            // 놀람 → 구슬 떨어뜨림 (들고 있을 때만 효과)
            if (distXZ <= startleRange) _carry?.ForceDrop();

            // 접촉 판정
            if (distXZ <= contactRange)
            {
                float center = transform.position.y;
                float enemyTop = center + bodyHeight * 0.5f;
                float enemyBottom = center - bodyHeight * 0.5f;
                float pf = _player.FeetY;
                float ph = pf + _player.BodyHeight;

                if (_player.IsAirborneDescending && pf > center)
                {
                    // 위에서 내려오며 머리 위 → 밟기
                    _player.StompBounce();
                    Die();
                }
                else if (pf < enemyTop && ph > enemyBottom)
                {
                    // 몸이 겹침 → 사망
                    _player.Die();
                }
            }
        }

        void Die()
        {
            if (_dead) return;
            _dead = true;
            Destroy(gameObject);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.3f, 0.2f, 1f);
            Gizmos.DrawWireSphere(transform.position, detectRange);
            Gizmos.color = new Color(1f, 0.7f, 0.2f, 1f);
            Gizmos.DrawWireSphere(transform.position, startleRange);
        }
    }
}

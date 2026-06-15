using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using LightWalk.Core;

namespace LightWalk.Gameplay
{
    /// <summary>
    /// 3D 발판 위를 걷는 컨트롤러. 발밑으로 스피어캐스트해 Ground 레이어 발판에 착지한다.
    /// "빛=실재" 게이트: 착지 지점의 XZ가 LightField에서 빛(기둥) 안일 때만 밟힌다.
    /// 빛 밖이면 발판이 있어도 통과/추락 → 빛 받는 발판만 밟힘.
    ///
    /// 점프(스페이스)와 추락을 하나의 "공중 상태"로 통합.
    /// 슈퍼마리오 느낌: 가변 점프 높이(누르는 시간) + 빠른 낙하 + 코요테 타임 + 점프 버퍼.
    /// 달리기(Shift)는 최대 속도를 올리고, 이동은 가속도 기반(관성)이다.
    /// 벽(Obstacle 레이어)은 캡슐 캐스트로 막고, 추락 시 마지막 안전 지점으로 부활.
    /// </summary>
    public class PlayerMaskController : MonoBehaviour
    {
        [Header("이동")]
        [Tooltip("기본 걷기 속도")]
        public float walkSpeed = 5f;
        [Tooltip("Shift 달리기 속도")]
        public float runSpeed = 9f;
        [Tooltip("목표 속도까지 붙는 가속도")]
        public float acceleration = 45f;
        [Tooltip("멈출 때 감속도")]
        public float deceleration = 60f;
        [Tooltip("입력 방향으로 도는 회전 속도(도/초)")]
        public float turnSpeed = 720f;

        [Header("점프 (마리오 느낌)")]
        [Tooltip("점프 목표 높이(월드 단위)")]
        public float jumpHeight = 2.5f;
        [Tooltip("중력 가속도")]
        public float gravity = 30f;
        [Tooltip("내려올 때 중력 배수(클수록 묵직하게 빨리 떨어짐)")]
        public float fallGravityMult = 1.8f;
        [Tooltip("상승 중 스페이스를 떼면 적용되는 중력 배수(가변 점프 높이)")]
        public float lowJumpGravityMult = 3f;
        [Tooltip("난간을 벗어난 직후에도 점프를 허용하는 시간")]
        public float coyoteTime = 0.1f;
        [Tooltip("착지 직전에 누른 점프를 기억하는 시간")]
        public float jumpBufferTime = 0.1f;
        [Tooltip("적을 밟았을 때 튀어오르는 높이")]
        public float stompBounceHeight = 2f;

        [Header("접지 (3D 발판 — Ground 레이어)")]
        [Tooltip("밟을 수 있는 발판이 속한 레이어")]
        public LayerMask groundMask;
        [Tooltip("발 아래 이 거리까지 발판을 잡아 스냅(작은 단차/계단)")]
        public float groundSnap = 0.35f;

        [Header("추락")]
        [Tooltip("이 Y 아래로 떨어지면 리스폰")]
        public float respawnY = -10f;

        [Header("벽 충돌 (장애물 레이어에만 적용 — 바닥은 무시)")]
        [Tooltip("막을 장애물이 속한 레이어")]
        public LayerMask obstacleMask;
        [Tooltip("플레이어 충돌 반경")]
        public float bodyRadius = 0.5f;
        [Tooltip("플레이어 충돌 높이")]
        public float bodyHeight = 2f;
        [Tooltip("벽에서 띄울 여유(파고듦 방지)")]
        public float skin = 0.05f;

        LightField _field;
        Vector3 _lastSafePos;   // 빛 위에 접지했던 마지막 위치(추락 시 여기로 부활)
        Vector2 _horizVel;      // XZ 속도(관성)
        float _vy;              // 수직 속도
        bool _grounded = true;
        float _coyote;          // 남은 코요테 시간
        float _jumpBuffer;      // 남은 점프 버퍼

        /// <summary>true면 수평 이동 입력을 무시(예: 조준 중). 접지/중력·방향 회전은 계속 적용.</summary>
        [System.NonSerialized] public bool SuppressMovement;

        Vector3 _facing = Vector3.forward;
        /// <summary>현재 바라보는 수평 방향(정규화 XZ). 던지기 등이 '앞방향'으로 사용.</summary>
        public Vector3 Facing => _facing;

        bool _dead;

        // 적 상호작용용 노출
        public float BodyHeight => bodyHeight;
        public float FeetY => transform.position.y - bodyHeight * 0.5f;
        public bool IsAirborneDescending => !_grounded && _vy < 0f;

        /// <summary>적을 밟았을 때 위로 튀어오른다.</summary>
        public void StompBounce()
        {
            _vy = Mathf.Sqrt(2f * gravity * Mathf.Max(0.01f, stompBounceHeight));
            _grounded = false;
            _coyote = 0f;
        }

        /// <summary>사망 → 게임오버. 씬을 리로드해 처음부터 다시.</summary>
        public void Die()
        {
            if (_dead) return;
            _dead = true;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        void Start()
        {
            _field = LightField.Instance != null ? LightField.Instance : FindFirstObjectByType<LightField>();
            _lastSafePos = transform.position;
        }

        void Update()
        {
            if (_dead || _field == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Vector2 rawInput = ReadMove();
            Vector2 input = SuppressMovement ? Vector2.zero : rawInput;
            bool runHeld = ReadRun();
            bool jumpPressed = ReadJumpPressed();
            bool jumpHeld = ReadJumpHeld();

            _jumpBuffer = jumpPressed ? jumpBufferTime : _jumpBuffer - dt;

            // 방향: 입력이 있으면 그쪽으로 회전(조준 중에도 rawInput으로 방향만 돌릴 수 있게)
            if (rawInput.sqrMagnitude > 0.01f)
            {
                Vector3 desired = new Vector3(rawInput.x, 0f, rawInput.y).normalized;
                _facing = Vector3.RotateTowards(_facing, desired, turnSpeed * Mathf.Deg2Rad * dt, 0f);
                if (_facing.sqrMagnitude > 1e-6f)
                    transform.rotation = Quaternion.LookRotation(_facing, Vector3.up);
            }

            // --- 수평: 가속도 기반 이동 + 벽 충돌 ---
            float targetSpeed = runHeld ? runSpeed : walkSpeed;
            Vector2 targetVel = input * targetSpeed;
            float rate = input.sqrMagnitude > 0.01f ? acceleration : deceleration;
            _horizVel = Vector2.MoveTowards(_horizVel, targetVel, rate * dt);

            Vector3 pos = transform.position;
            Vector3 delta = new Vector3(_horizVel.x, 0f, _horizVel.y) * dt;
            pos = CollideAndSlide(pos, delta);

            // --- 접지 유지: 발밑 groundSnap 안에 빛 받는 발판이 있으면 그 위로 스냅(계단 내려가기) ---
            if (_grounded)
            {
                if (ProbeGround(pos, groundSnap, out RaycastHit gh) && _field.IsLit(gh.point))
                {
                    pos.y = gh.point.y + bodyHeight * 0.5f;
                    _vy = 0f;
                    _coyote = coyoteTime;
                }
                else
                {
                    _grounded = false;   // 발판 벗어남 또는 빛 꺼짐 → 추락
                    _vy = 0f;
                }
            }

            // --- 점프(접지 또는 코요테 + 버퍼된 입력) ---
            if ((_grounded || _coyote > 0f) && _jumpBuffer > 0f)
            {
                _vy = Mathf.Sqrt(2f * gravity * Mathf.Max(0.01f, jumpHeight));
                _grounded = false;
                _coyote = 0f;
                _jumpBuffer = 0f;
            }

            // --- 공중: 중력 + 착지 ---
            if (!_grounded)
            {
                _coyote -= dt;

                float g = gravity;
                if (_vy > 0f && !jumpHeld) g *= lowJumpGravityMult;  // 떼면 상승 끊기(가변 높이)
                else if (_vy < 0f) g *= fallGravityMult;             // 내려올 땐 묵직하게
                _vy -= g * dt;

                if (_vy <= 0f)
                {
                    // 내려오는 중: 발이 이번 프레임에 지나갈 거리 안에 발판이 있을 때만 착지(정확히 닿는 순간)
                    float fall = -_vy * dt;
                    if (ProbeGround(pos, fall + 0.04f, out RaycastHit lh) && _field.IsLit(lh.point))
                    {
                        pos.y = lh.point.y + bodyHeight * 0.5f;   // 발이 발판 표면에 딱 닿게
                        _vy = 0f;
                        _grounded = true;
                        _coyote = coyoteTime;
                    }
                    else
                    {
                        pos.y += _vy * dt;   // 발판 없음/어둠 → 통과해 계속 낙하
                    }
                }
                else
                {
                    pos.y += _vy * dt;       // 상승
                }

                if (pos.y < respawnY) { Respawn(); return; }
            }

            transform.position = pos;

            // 빛 위에 접지해 있는 동안 안전 지점을 갱신 → 추락 직전 위치가 남는다
            if (_grounded) _lastSafePos = pos;
        }

        /// <summary>
        /// 수평 이동을 장애물 레이어에만 캡슐 캐스트로 막고, 벽을 따라 미끄러진다.
        /// 바닥은 obstacleMask에 없으므로 캐스트되지 않아 추락 메커니즘은 그대로다.
        /// </summary>
        Vector3 CollideAndSlide(Vector3 pos, Vector3 delta)
        {
            if (obstacleMask == 0) return pos + delta;   // 레이어 미지정이면 그냥 이동

            const int maxIterations = 3;
            for (int i = 0; i < maxIterations && delta.sqrMagnitude > 1e-8f; i++)
            {
                float dist = delta.magnitude;
                Vector3 dir = delta / dist;

                // 플레이어 위치를 중심으로 한 세로 캡슐
                float half = Mathf.Max(bodyRadius, bodyHeight * 0.5f);
                Vector3 p1 = pos + Vector3.up * (-half + bodyRadius);
                Vector3 p2 = pos + Vector3.up * (half - bodyRadius);

                if (Physics.CapsuleCast(p1, p2, bodyRadius, dir, out RaycastHit hit,
                                        dist + skin, obstacleMask, QueryTriggerInteraction.Ignore))
                {
                    float allowed = Mathf.Max(0f, hit.distance - skin);
                    pos += dir * allowed;

                    // 남은 이동을 벽면(수평)에 투영해 미끄러짐
                    Vector3 remainder = delta - dir * allowed;
                    Vector3 normal = hit.normal; normal.y = 0f;
                    delta = Vector3.ProjectOnPlane(remainder, normal.normalized);
                    delta.y = 0f;
                }
                else
                {
                    pos += delta;
                    delta = Vector3.zero;
                }
            }
            return pos;
        }

        /// <summary>
        /// 발(=중심 - 키/2) 바로 위에서 아래로 스피어캐스트해 발판 표면을 찾는다.
        /// probeBelowFeet = 발 아래로 얼마나 더 탐색할지. 스피어를 발 높이에 두므로
        /// "발이 닿는 순간"에만 잡혀, 중심 기준일 때 생기던 자석 스냅이 사라진다.
        /// </summary>
        bool ProbeGround(Vector3 pos, float probeBelowFeet, out RaycastHit hit)
        {
            hit = default;
            if (groundMask == 0) return false;

            float r = bodyRadius * 0.9f;
            const float startAboveFeet = 0.05f;   // 발 살짝 위에서 시작(초기 겹침 방지)
            Vector3 origin = new Vector3(pos.x, pos.y - bodyHeight * 0.5f + r + startAboveFeet, pos.z);
            float maxDist = probeBelowFeet + startAboveFeet;
            return Physics.SphereCast(origin, r, Vector3.down, out hit,
                                      maxDist, groundMask, QueryTriggerInteraction.Ignore);
        }

        void Respawn()
        {
            _vy = 0f;
            _horizVel = Vector2.zero;
            _grounded = true;                       // 안전 지점은 빛 받는 발판 위라 바로 접지
            transform.position = _lastSafePos;
        }

        // 키보드(WASD/방향키) + 엑박패드(왼쪽 스틱/D패드) 병행. 조준 시 PlayerCarry가 재사용.
        public static Vector2 ReadMove()
        {
            Vector2 v = Vector2.zero;

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v.y -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) v.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) v.x -= 1f;
            }

            var gp = Gamepad.current;
            if (gp != null)
            {
                v += gp.leftStick.ReadValue();   // 아날로그(가변 속도)
                v += gp.dpad.ReadValue();
            }

            return Vector2.ClampMagnitude(v, 1f);
        }

        // 달리기: Shift 또는 패드 X(buttonWest)
        static bool ReadRun()
        {
            var kb = Keyboard.current;
            if (kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed)) return true;
            var gp = Gamepad.current;
            return gp != null && gp.buttonWest.isPressed;
        }

        // 점프 눌림: Space 또는 패드 A(buttonSouth)
        static bool ReadJumpPressed()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.spaceKey.wasPressedThisFrame) return true;
            var gp = Gamepad.current;
            return gp != null && gp.buttonSouth.wasPressedThisFrame;
        }

        // 점프 유지(가변 높이): Space 또는 패드 A
        static bool ReadJumpHeld()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.spaceKey.isPressed) return true;
            var gp = Gamepad.current;
            return gp != null && gp.buttonSouth.isPressed;
        }
    }
}

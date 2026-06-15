using UnityEngine;
using UnityEngine.InputSystem;

namespace LightWalk.Gameplay
{
    /// <summary>
    /// 들기/놓기(F·B 토글) + 던지기(R1·마우스 좌클릭).
    /// 구슬을 든 상태에서 던지기 버튼을 누르고 있으면 조준 모드:
    ///   - 이동키가 착지 타겟을 움직이고 플레이어는 정지(SuppressMovement)
    ///   - 포물선 점선으로 궤적 미리보기
    ///   - 버튼을 떼면 그 궤적 속도로 Release → 날아감
    /// </summary>
    public class PlayerCarry : MonoBehaviour
    {
        [Header("들기")]
        [Tooltip("들기/놓기 토글 키")]
        public Key toggleKey = Key.F;
        [Tooltip("집을 수 있는 거리")]
        public float pickupRange = 2.5f;
        [Tooltip("들었을 때 캐릭터 기준 오프셋(머리 위 등)")]
        public Vector3 carryOffset = new Vector3(0f, 1.6f, 0f);
        [Tooltip("따라오는 속도(클수록 즉각적)")]
        public float followSharpness = 18f;

        [Header("던지기")]
        [Tooltip("앞방향으로 던지는 거리(착지 지점까지 수평 거리)")]
        public float throwDistance = 7f;
        [Tooltip("타겟에 도달하는 비행 시간(클수록 더 높이 띄움)")]
        public float throwArcTime = 0.9f;
        [Tooltip("궤적 점 개수")]
        public int trajectoryDots = 28;
        [Tooltip("궤적 점 크기")]
        public float dotSize = 0.18f;
        public Color aimColor = new Color(1f, 0.85f, 0.35f, 1f);

        Carryable _held;
        PlayerMaskController _move;
        bool _aiming;
        Vector3 _aimTarget;
        Transform[] _dots;

        void Start()
        {
            _move = GetComponent<PlayerMaskController>();
            BuildDots();
        }

        void Update()
        {
            // --- 들기/놓기 토글 (조준 중이 아닐 때만) ---
            if (!_aiming)
            {
                bool toggle = false;
                var kb = Keyboard.current;
                if (kb != null && kb[toggleKey].wasPressedThisFrame) toggle = true;
                var gp = Gamepad.current;
                if (gp != null && gp.buttonEast.wasPressedThisFrame) toggle = true;
                if (toggle)
                {
                    if (_held != null) Drop();
                    else TryPickup();
                }
            }

            // --- 던지기 조준 ---
            bool throwHeld = ReadThrowHeld();
            if (_held != null && throwHeld)
            {
                if (!_aiming) BeginAim();
                UpdateAim();
            }
            else if (_aiming)
            {
                if (_held != null) DoThrow();   // 버튼 떼면 발사
                EndAim();
            }
        }

        void FixedUpdate()
        {
            if (_held == null) return;
            Vector3 target = transform.position + carryOffset;
            float t = 1f - Mathf.Exp(-followSharpness * Time.fixedDeltaTime);
            _held.MoveTo(Vector3.Lerp(_held.transform.position, target, t));
        }

        // ---- 들기 ----

        void TryPickup()
        {
            Carryable best = null;
            float bestSq = pickupRange * pickupRange;
            foreach (var c in FindObjectsByType<Carryable>(FindObjectsSortMode.None))
            {
                if (c.IsHeld) continue;
                float sq = (c.transform.position - transform.position).sqrMagnitude;
                if (sq <= bestSq) { bestSq = sq; best = c; }
            }
            if (best != null) { best.Hold(); _held = best; }
        }

        void Drop()
        {
            _held.Release(Vector3.zero);
            _held = null;
        }

        /// <summary>외부(적 등)가 강제로 구슬을 떨어뜨리게 함. 조준 중이면 취소.</summary>
        public void ForceDrop()
        {
            if (_aiming) EndAim();
            if (_held != null) Drop();
        }

        // ---- 던지기 ----

        static bool ReadThrowHeld()
        {
            var gp = Gamepad.current;
            if (gp != null && gp.rightShoulder.isPressed) return true;   // R1
            var m = Mouse.current;
            return m != null && m.leftButton.isPressed;                  // 마우스 좌클릭
        }

        void BeginAim()
        {
            _aiming = true;
            UpdateTarget();
        }

        void UpdateAim()
        {
            // 플레이어는 정지(이동 억제). 단, 이동키로 방향(facing)은 계속 돌릴 수 있다(컨트롤러가 처리).
            if (_move != null) _move.SuppressMovement = true;
            UpdateTarget();
            DrawTrajectory(ThrowVelocity());
        }

        // 타겟 = 플레이어 앞방향(facing) * 거리. 앞쪽으로 던진다.
        void UpdateTarget()
        {
            Vector3 fwd = _move != null ? _move.Facing : transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; else fwd.Normalize();
            _aimTarget = transform.position + fwd * throwDistance;
            _aimTarget.y = GroundY();
        }

        void DoThrow()
        {
            _held.Release(ThrowVelocity());
            _held = null;
        }

        void EndAim()
        {
            _aiming = false;
            if (_move != null) _move.SuppressMovement = false;
            HideDots();
        }

        float GroundY() => transform.position.y - 1f;   // 캡슐 중심 기준 발(=지면) 높이

        Vector3 ThrowOrigin() => _held != null ? _held.transform.position : transform.position + carryOffset;

        /// <summary>origin에서 _aimTarget에 throwArcTime 후 도달하는 포물선 초기 속도.</summary>
        Vector3 ThrowVelocity()
        {
            Vector3 g = Physics.gravity;
            float T = Mathf.Max(0.05f, throwArcTime);
            Vector3 disp = _aimTarget - ThrowOrigin();
            return disp / T - 0.5f * g * T;
        }

        // ---- 궤적 점선 ----

        void BuildDots()
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.SetColor("_BaseColor", aimColor);
            mat.color = aimColor;

            _dots = new Transform[Mathf.Max(2, trajectoryDots)];
            for (int i = 0; i < _dots.Length; i++)
            {
                var d = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                d.name = "AimDot";
                var col = d.GetComponent<Collider>();
                if (col != null) Destroy(col);
                d.transform.SetParent(transform, false);
                d.transform.localScale = Vector3.one * dotSize;
                d.GetComponent<Renderer>().sharedMaterial = mat;
                d.SetActive(false);
                _dots[i] = d.transform;
            }
        }

        void DrawTrajectory(Vector3 v)
        {
            Vector3 origin = ThrowOrigin();
            Vector3 g = Physics.gravity;
            float T = Mathf.Max(0.05f, throwArcTime);
            int n = _dots.Length;
            for (int i = 0; i < n; i++)
            {
                float t = (i / (float)(n - 1)) * T;
                Vector3 p = origin + v * t + 0.5f * g * t * t;
                _dots[i].position = p;
                _dots[i].gameObject.SetActive(true);
            }
        }

        void HideDots()
        {
            if (_dots == null) return;
            for (int i = 0; i < _dots.Length; i++)
                if (_dots[i] != null) _dots[i].gameObject.SetActive(false);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(transform.position, pickupRange);
        }
    }
}

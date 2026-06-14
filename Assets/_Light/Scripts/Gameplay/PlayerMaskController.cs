using UnityEngine;
using UnityEngine.InputSystem;
using LightWalk.Core;

namespace LightWalk.Gameplay
{
    /// <summary>
    /// 마스크 주도 컨트롤러. 물리 콜라이더로 빛 모양을 흉내내지 않는다.
    /// 매 틱 발밑 XZ를 LightField.IsLit()로 샘플 →
    ///   빛이면 Grounded(바닥 Y에 스냅, 정상 이동),
    ///   어둠이면 Falling(중력 적용, respawnY 아래로 떨어지면 리스폰).
    /// 바닥은 "어디에나 있는" 평면이고, 밟히냐 추락하냐는 오직 마스크가 결정한다.
    /// </summary>
    public class PlayerMaskController : MonoBehaviour
    {
        [Header("이동")]
        public float moveSpeed = 5f;

        [Header("추락")]
        public float gravity = 20f;
        [Tooltip("이 Y 아래로 떨어지면 리스폰")]
        public float respawnY = -10f;
        [Range(0f, 1f), Tooltip("추락 중 수평 제어 비율")]
        public float airControl = 0.3f;

        LightField _field;
        Vector3 _spawnPoint;
        float _verticalVel;
        bool _falling;

        void Start()
        {
            _field = LightField.Instance != null ? LightField.Instance : FindFirstObjectByType<LightField>();
            _spawnPoint = transform.position;
        }

        void Update()
        {
            if (_field == null) return;

            Vector2 input = ReadMove();
            Vector3 pos = transform.position;

            if (!_falling)
            {
                // XZ 자유 이동
                pos.x += input.x * moveSpeed * Time.deltaTime;
                pos.z += input.y * moveSpeed * Time.deltaTime;

                if (_field.IsLit(pos))
                {
                    pos.y = _field.floorY;   // 빛 위 → 바닥에 스냅
                }
                else
                {
                    _falling = true;          // 빛 벗어남 → 추락 시작
                    _verticalVel = 0f;
                }
                transform.position = pos;
            }
            else
            {
                // 추락 중: 중력 + 약한 수평 제어
                _verticalVel -= gravity * Time.deltaTime;
                pos.x += input.x * moveSpeed * airControl * Time.deltaTime;
                pos.z += input.y * moveSpeed * airControl * Time.deltaTime;
                pos.y += _verticalVel * Time.deltaTime;
                transform.position = pos;

                if (pos.y < respawnY) Respawn();
            }
        }

        void Respawn()
        {
            _falling = false;
            _verticalVel = 0f;
            transform.position = _spawnPoint;
        }

        static Vector2 ReadMove()
        {
            var kb = Keyboard.current;
            if (kb == null) return Vector2.zero;

            Vector2 v = Vector2.zero;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v.y += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v.y -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) v.x += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) v.x -= 1f;
            return v.sqrMagnitude > 1f ? v.normalized : v;
        }
    }
}

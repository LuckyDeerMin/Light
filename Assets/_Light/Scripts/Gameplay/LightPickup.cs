using UnityEngine;
using UnityEngine.InputSystem;
using LightWalk.Core;

namespace LightWalk.Gameplay
{
    /// <summary>
    /// 마우스 오른쪽 클릭으로 광원(구슬)을 들었다 놓는다.
    /// 든 상태에서는 커서를 바닥(XZ) 평면에 투영한 위치로 구슬이 따라온다.
    /// 광원이 움직이면 LightSource2D 베이스가 LightField를 다시 굽는다.
    /// 픽업 판정용 Collider가 필요하다(빛 모양과 무관, 순수 마우스 레이용).
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class LightPickup : MonoBehaviour
    {
        [Tooltip("드는 동안 구슬을 띄울 높이(바닥 위)")]
        public float carryHeight = 1.5f;

        LightField _field;
        Camera _cam;
        Plane _floorPlane;
        bool _held;

        void Start()
        {
            _field = LightField.Instance != null ? LightField.Instance : FindFirstObjectByType<LightField>();
            _cam = Camera.main;
        }

        void Update()
        {
            var mouse = Mouse.current;
            if (mouse == null || _cam == null) return;

            float floorY = _field != null ? _field.floorY : 0f;
            _floorPlane = new Plane(Vector3.up, new Vector3(0f, floorY, 0f));

            if (mouse.rightButton.wasPressedThisFrame)
            {
                if (_held) _held = false;                 // 들고 있으면 → 놓기
                else if (IsCursorOnThis(mouse)) _held = true; // 구슬을 가리키면 → 들기
            }

            if (_held && ProjectCursorToFloor(mouse, out Vector3 hit))
            {
                transform.position = new Vector3(hit.x, floorY + carryHeight, hit.z);
            }
        }

        bool IsCursorOnThis(Mouse mouse)
        {
            Ray ray = _cam.ScreenPointToRay(mouse.position.ReadValue());
            return Physics.Raycast(ray, out RaycastHit h, 1000f) && h.collider.gameObject == gameObject;
        }

        bool ProjectCursorToFloor(Mouse mouse, out Vector3 point)
        {
            Ray ray = _cam.ScreenPointToRay(mouse.position.ReadValue());
            if (_floorPlane.Raycast(ray, out float enter))
            {
                point = ray.GetPoint(enter);
                return true;
            }
            point = default;
            return false;
        }
    }
}

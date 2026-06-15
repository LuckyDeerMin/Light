using UnityEngine;

namespace LightWalk.Gameplay
{
    /// <summary>
    /// 쿼터뷰 카메라가 타깃(플레이어)을 부드럽게 따라간다.
    /// 시작 시점의 카메라-타깃 오프셋과 회전을 그대로 유지한다.
    /// </summary>
    public class CameraFollow : MonoBehaviour
    {
        [Tooltip("따라갈 대상(보통 Player)")]
        public Transform target;
        [Tooltip("타깃 기준 카메라 오프셋. 비워두면 시작 시 현재 위치차로 자동 설정")]
        public Vector3 offset;
        [Tooltip("따라가는 부드러움(클수록 즉각적)")]
        public float followSharpness = 8f;
        [Tooltip("추락 등 수직 움직임을 부드럽게 무시할지")]
        public bool ignoreTargetY = true;

        Vector3 _vel;

        void Start()
        {
            if (target == null)
            {
                var p = FindFirstObjectByType<PlayerMaskController>();
                if (p != null) target = p.transform;
            }
            if (offset == Vector3.zero && target != null)
                offset = transform.position - target.position;
        }

        void LateUpdate()
        {
            if (target == null) return;

            Vector3 focus = target.position;
            if (ignoreTargetY) focus.y = 0f;   // 점프/추락 때 카메라가 출렁이지 않게

            Vector3 desired = focus + offset;
            float t = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, desired, t);
        }
    }
}

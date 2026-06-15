using UnityEngine;

namespace LightWalk.Core
{
    /// <summary>
    /// 구슬형 옴니 라이트. 바닥 평면에 원형 빛을 드리운다(전방향).
    /// 들고 이동 가능 — 위치가 바뀌면 베이스 수식이 그대로 반영된다(베이크 없음).
    /// </summary>
    public class OmniLight2D : LightSource2D
    {
        [Tooltip("빛 반경(월드 단위)")]
        public float radius = 5f;
        [Range(0.0001f, 4f), Tooltip("경계 부드러움. 작을수록 칼같은 경계")]
        public float softness = 0.4f;

        public override void GetParams(out Vector4 a, out Vector4 b)
        {
            Vector2 p = PositionXZ;
            a = new Vector4(p.x, p.y, radius, Mathf.Max(softness, 1e-4f));
            b = new Vector4(0f, 0f, -2f, 1f);   // dir 무시, cosLimit=-2 → 항상 전방향
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}

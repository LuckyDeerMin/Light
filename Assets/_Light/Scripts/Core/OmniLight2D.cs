using UnityEngine;

namespace LightWalk.Core
{
    /// <summary>
    /// 구슬형 옴니 라이트. 바닥 평면에 원형 빛을 드리운다.
    /// 들고 이동 가능(LightPickup이 Transform을 움직이면 베이스가 마스크를 다시 굽는다).
    /// </summary>
    public class OmniLight2D : LightSource2D
    {
        [Tooltip("빛 반경(월드 단위)")]
        public float radius = 5f;
        [Range(0.0001f, 4f), Tooltip("경계 부드러움. 작을수록 칼같은 경계")]
        public float softness = 0.4f;

        public override float Coverage(Vector2 worldXZ)
        {
            float d = Vector2.Distance(worldXZ, PositionXZ);
            float t = Mathf.InverseLerp(radius - softness, radius, d);
            return Mathf.Clamp01(1f - t);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            float y = Field != null ? Field.floorY : transform.position.y;
            Gizmos.DrawWireSphere(new Vector3(transform.position.x, y, transform.position.z), radius);
        }
    }
}

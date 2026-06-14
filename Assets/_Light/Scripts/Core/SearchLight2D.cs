using UnityEngine;

namespace LightWalk.Core
{
    /// <summary>
    /// 서치라이트. 바닥 평면에 부채꼴 빔을 드리운다.
    /// 빔 방향 = 오브젝트 forward의 XZ 투영. Y축 회전으로 빔을 돌릴 수 있다.
    /// </summary>
    public class SearchLight2D : LightSource2D
    {
        [Tooltip("빔 도달 거리(월드 단위)")]
        public float range = 12f;
        [Range(1f, 179f), Tooltip("빔 전체 각도(도)")]
        public float coneAngle = 35f;
        [Range(0.0001f, 4f), Tooltip("거리 경계 부드러움")]
        public float rangeSoftness = 0.5f;
        [Range(0.0001f, 0.5f), Tooltip("각도 경계 부드러움(코사인 단위)")]
        public float edgeSoftness = 0.06f;

        Vector2 DirXZ
        {
            get
            {
                Vector3 f = transform.forward;
                Vector2 d = new Vector2(f.x, f.z);
                return d.sqrMagnitude > 1e-6f ? d.normalized : Vector2.up;
            }
        }

        public override float Coverage(Vector2 worldXZ)
        {
            Vector2 toPoint = worldXZ - PositionXZ;
            float dist = toPoint.magnitude;
            if (dist < 1e-5f) return 1f;

            // 거리 감쇠
            float distT = Mathf.InverseLerp(range - rangeSoftness, range, dist);
            float distCov = Mathf.Clamp01(1f - distT);
            if (distCov <= 0f) return 0f;

            // 각도 감쇠: 빔 방향과의 코사인 비교
            float cos = Vector2.Dot(toPoint / dist, DirXZ);
            float cosLimit = Mathf.Cos(coneAngle * 0.5f * Mathf.Deg2Rad);
            float angCov = Mathf.Clamp01((cos - cosLimit) / edgeSoftness);

            return distCov * angCov;
        }

        void OnDrawGizmosSelected()
        {
            float y = Field != null ? Field.floorY : transform.position.y;
            Vector3 origin = new Vector3(transform.position.x, y, transform.position.z);
            Vector2 d = DirXZ;
            float half = coneAngle * 0.5f;
            Quaternion qL = Quaternion.AngleAxis(-half, Vector3.up);
            Quaternion qR = Quaternion.AngleAxis(half, Vector3.up);
            Vector3 dir3 = new Vector3(d.x, 0f, d.y);
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(origin, origin + qL * dir3 * range);
            Gizmos.DrawLine(origin, origin + qR * dir3 * range);
        }
    }
}

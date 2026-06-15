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

        public override void GetParams(out Vector4 a, out Vector4 b)
        {
            Vector2 p = PositionXZ;
            Vector2 d = DirXZ;
            float cosLimit = Mathf.Cos(coneAngle * 0.5f * Mathf.Deg2Rad);
            a = new Vector4(p.x, p.y, range, Mathf.Max(rangeSoftness, 1e-4f));
            b = new Vector4(d.x, d.y, cosLimit, Mathf.Max(edgeSoftness, 1e-4f));
        }

        void OnDrawGizmosSelected()
        {
            Vector3 origin = transform.position;
            Vector2 d = DirXZ;
            Vector3 dir3 = new Vector3(d.x, 0f, d.y);
            float half = coneAngle * 0.5f;
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(origin, origin + Quaternion.AngleAxis(-half, Vector3.up) * dir3 * range);
            Gizmos.DrawLine(origin, origin + Quaternion.AngleAxis(half, Vector3.up) * dir3 * range);
        }
    }
}

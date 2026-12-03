using UnityEngine;
using DG.Tweening;


namespace Hyper_Casuel_Obstacle
{
    public class VerticalHammer : MonoBehaviour
    {
        [SerializeField] private Transform hammer;
        [Tooltip("配置時の姿勢から片側へ振る角度（度）。")]
        [SerializeField] private float rotationZ = 45f;
        [Tooltip("振り子が一方の端から反対側に到達するまでの時間（秒）。")]
        [SerializeField, Min(0.01f)] private float rotateDuration = 0.6f;
        [Tooltip("ハンマーのローカル座標で指定する回転軸。既定値はZ軸。")]
        [SerializeField] private Vector3 swingAxis = Vector3.forward;
        [Tooltip("ハンマーの原点から支点までのオフセット。ハンマーのローカル座標で指定。")]
        [SerializeField] private Vector3 pivotOffset;

        private void Start()
        {
            if (hammer == null || Mathf.Approximately(rotationZ, 0f)) return;

            // 配置時の姿勢を中心に、度数で指定した両端の角度を往復させる。
            Quaternion restRotation = hammer.localRotation;
            Vector3 axis = swingAxis.sqrMagnitude > 0.000001f ? swingAxis : Vector3.forward;
            Vector3 scaledOffset = Vector3.Scale(hammer.localScale, pivotOffset);
            Vector3 pivotInParent = hammer.localPosition + restRotation * scaledOffset;
            bool useOffsetPivot = pivotOffset != Vector3.zero;
            ApplySwingAngle(-rotationZ);
            DOVirtual.Float(-rotationZ, rotationZ, Mathf.Max(0.01f, rotateDuration), ApplySwingAngle)
                .SetEase(Ease.InOutQuad)
                .SetLoops(-1, LoopType.Yoyo)
                .SetLink(gameObject);

            void ApplySwingAngle(float angle)
            {
                Quaternion rotation = restRotation * Quaternion.AngleAxis(angle, axis);
                hammer.localRotation = rotation;
                // 原点以外を支点とするモデルでは、支点の位置がずれないように補正する。
                if (useOffsetPivot) hammer.localPosition = pivotInParent - rotation * scaledOffset;
            }
        }
    }
}

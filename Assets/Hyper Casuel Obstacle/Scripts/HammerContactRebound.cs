using UnityEngine;

namespace Hyper_Casuel_Obstacle
{
    public sealed class HammerContactRebound : MonoBehaviour
    {
        [Tooltip("接触時の追加の反発を有効にします。")]
        [SerializeField] private bool reboundEnabled = true;
        [Tooltip("接触したRigidbodyを横に押し返す速度（m/s）。")]
        [SerializeField, Min(0f)] private float reboundSpeed = 1.2f;

        private void OnTriggerEnter(Collider other) => ApplyRebound(other.attachedRigidbody);

        private void OnCollisionEnter(Collision collision) => ApplyRebound(collision.rigidbody);

        private void ApplyRebound(Rigidbody target)
        {
            if (!isActiveAndEnabled || !reboundEnabled || reboundSpeed <= 0f || target == null || target.isKinematic)
                return;

            // ハンマーの長手方向（ローカルZ軸）の中心線から、接触した側を求める。
            Vector3 toBody = target.worldCenterOfMass - transform.position;
            Vector3 outward = Vector3.ProjectOnPlane(
                Vector3.ProjectOnPlane(toBody, transform.forward), Vector3.up);
            Vector3 velocity = target.linearVelocity;
            if (outward.sqrMagnitude < 0.000001f)
                outward = Vector3.ProjectOnPlane(-velocity, Vector3.up);
            if (outward.sqrMagnitude < 0.000001f)
                outward = Vector3.ProjectOnPlane(transform.right, Vector3.up);

            outward.Normalize();
            // 入ってくる速度だけを反発に置き換え、上下方向や接線方向の速度を保つ。
            float outwardSpeed = Vector3.Dot(velocity, outward);
            if (outwardSpeed < reboundSpeed)
                target.linearVelocity = velocity + outward * (reboundSpeed - outwardSpeed);
        }
    }
}

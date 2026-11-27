using UnityEngine;

/// <summary>このオブジェクトの位置を動かさず、一定の速さで回転させます。</summary>
[DisallowMultipleComponent]
public sealed class SelfRotation : MonoBehaviour
{
    [SerializeField, Tooltip("オブジェクトのローカル回転軸です。Y軸なら (0, 1, 0) を指定します。")]
    private Vector3 localAxis = Vector3.up;

    [SerializeField, Tooltip("中心をずらす場合は、回転させるモデルを直下の子にして指定します。未指定なら自身の原点を中心に回ります。")]
    private Transform rotationTarget;

    [SerializeField, Tooltip("このオブジェクトのローカル座標で指定する、子の回転中心です。Rotation Target を指定した場合に使います。")]
    private Vector3 localPivot = Vector3.zero;

    [SerializeField, Tooltip("1秒あたりの回転角度です。負の値にすると逆回転します。")]
    private float degreesPerSecond = 45f;

    private Rigidbody body;

    private void Awake()
    {
        if (rotationTarget != null && rotationTarget.parent != transform)
        {
            Debug.LogWarning("Self Rotation の Rotation Target には直下の子オブジェクトを指定してください。", this);
            enabled = false;
            return;
        }

        Transform target = rotationTarget != null ? rotationTarget : transform;
        target.TryGetComponent(out body);
        if (body == null && HasSolidCollider(target))
        {
            // 床のColliderを回転先の物理ボディに所属させ、接触と追従を同じ物理更新で処理する。
            body = target.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
        }

        if (body != null && body.isKinematic && body.interpolation == RigidbodyInterpolation.None)
        {
            body.interpolation = RigidbodyInterpolation.Interpolate;
        }
    }

    private static bool HasSolidCollider(Transform target)
    {
        foreach (Collider collider in target.GetComponentsInChildren<Collider>(true))
        {
            Rigidbody attachedBody = collider.attachedRigidbody;
            if (!collider.isTrigger && (attachedBody == null || target.IsChildOf(attachedBody.transform)))
            {
                return true;
            }
        }

        return false;
    }

    private void Update()
    {
        if (body != null || localAxis.sqrMagnitude <= 0.000001f)
        {
            return;
        }

        Quaternion step = GetRotationStep(Time.deltaTime);
        if (rotationTarget == null)
        {
            transform.localRotation *= step;
            return;
        }

        rotationTarget.localPosition = RotateTargetPosition(rotationTarget.localPosition, step);
        rotationTarget.localRotation = step * rotationTarget.localRotation;
    }

    private void FixedUpdate()
    {
        if (body == null || localAxis.sqrMagnitude <= 0.000001f)
        {
            return;
        }

        GetNextBodyPose(out Vector3 position, out Quaternion rotation);
        if (rotationTarget == null)
        {
            body.MoveRotation(rotation);
            return;
        }

        body.Move(position, rotation);
    }

    /// <summary>床上の点と向きが次の物理更新でどう変化するかを求めます。</summary>
    internal bool TryGetSupportMotion(Rigidbody supportBody, Vector3 point, out Vector3 velocity, out Quaternion rotationDelta)
    {
        velocity = Vector3.zero;
        rotationDelta = Quaternion.identity;
        if (!isActiveAndEnabled || body == null || supportBody != body || !body.isKinematic
            || localAxis.sqrMagnitude <= 0.000001f)
        {
            return false;
        }

        GetNextBodyPose(out Vector3 nextPosition, out Quaternion nextRotation);
        rotationDelta = nextRotation * Quaternion.Inverse(body.rotation);
        Vector3 nextPoint = nextPosition + rotationDelta * (point - body.position);
        velocity = (nextPoint - point) / Time.fixedDeltaTime;
        return true;
    }

    private void GetNextBodyPose(out Vector3 position, out Quaternion rotation)
    {
        Quaternion step = GetRotationStep(Time.fixedDeltaTime);
        if (rotationTarget == null)
        {
            position = body.position;
            rotation = body.rotation * step;
            return;
        }

        // 親を動かさず、子の物理姿勢だけを親の座標上で回転させる。
        Quaternion parentRotation = transform.rotation;
        Vector3 localPosition = transform.InverseTransformPoint(body.position);
        Quaternion worldStep = parentRotation * step * Quaternion.Inverse(parentRotation);
        position = transform.TransformPoint(RotateTargetPosition(localPosition, step));
        rotation = worldStep * body.rotation;
    }

    private Vector3 RotateTargetPosition(Vector3 localPosition, Quaternion step)
    {
        return localPivot + step * (localPosition - localPivot);
    }

    private Quaternion GetRotationStep(float deltaTime)
    {
        return Quaternion.AngleAxis(degreesPerSecond * deltaTime, localAxis.normalized);
    }
}

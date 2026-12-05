using UnityEngine;

/// <summary>モデル全体の中心を固定したまま、一定の速さで回転させます。</summary>
[DisallowMultipleComponent]
public sealed class SelfRotation : MonoBehaviour
{
    [SerializeField, Tooltip("このオブジェクトのローカル回転軸です。Y軸ならコマのように、X軸やZ軸なら観覧車のように回ります。")]
    private Vector3 localAxis = Vector3.up;

    [SerializeField, Tooltip("親を固定して子だけ回転させる場合は、直下の子を指定します。未指定なら自身とその子を回転させます。")]
    private Transform rotationTarget;

    [SerializeField, Tooltip("(0, 0, 0) なら回転対象のモデル全体から中心を求めます。子を指定している場合は、親のローカル座標で中心を指定することもできます。")]
    private Vector3 localPivot = Vector3.zero;

    [SerializeField, Tooltip("1秒あたりの回転角度です。負の値にすると逆回転します。")]
    private float degreesPerSecond = 45f;

    private Transform target;
    private Rigidbody body;
    // 回転対象のローカル座標で、モデルと一緒に動く中心点を保持する。
    private Vector3 targetLocalCenter;

    private void Awake()
    {
        if (rotationTarget != null && rotationTarget.parent != transform)
        {
            Debug.LogWarning("Self Rotation の Rotation Target には直下の子オブジェクトを指定してください。", this);
            enabled = false;
            return;
        }

        target = rotationTarget != null ? rotationTarget : transform;
        targetLocalCenter = rotationTarget != null && !localPivot.Equals(Vector3.zero)
            ? target.InverseTransformPoint(transform.TransformPoint(localPivot))
            : GetModelCenter();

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

    private Vector3 GetModelCenter()
    {
        // 子メッシュの境界を回転対象の座標系に集め、組み立てた形状全体の中心を求める。
        Vector3 min = Vector3.positiveInfinity;
        Vector3 max = Vector3.negativeInfinity;
        Matrix4x4 worldToTarget = target.worldToLocalMatrix;
        foreach (Renderer renderer in target.GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled || !(renderer is MeshRenderer || renderer is SkinnedMeshRenderer || renderer is SpriteRenderer))
            {
                continue;
            }

            Bounds bounds = renderer.localBounds;
            Matrix4x4 toTarget = worldToTarget * renderer.localToWorldMatrix;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 point = toTarget.MultiplyPoint3x4(new Vector3(
                    (corner & 1) == 0 ? bounds.min.x : bounds.max.x,
                    (corner & 2) == 0 ? bounds.min.y : bounds.max.y,
                    (corner & 4) == 0 ? bounds.min.z : bounds.max.z));
                min = Vector3.Min(min, point);
                max = Vector3.Max(max, point);
            }
        }

        return float.IsPositiveInfinity(min.x) ? Vector3.zero : (min + max) * 0.5f;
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

        GetNextPose(target.position, target.rotation, Time.deltaTime,
            out Vector3 position, out Quaternion rotation);
        target.SetPositionAndRotation(position, rotation);
    }

    private void FixedUpdate()
    {
        if (body == null || localAxis.sqrMagnitude <= 0.000001f)
        {
            return;
        }

        GetNextPose(body.position, body.rotation, Time.fixedDeltaTime,
            out Vector3 position, out Quaternion rotation);
        if (targetLocalCenter.Equals(Vector3.zero))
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

        GetNextPose(body.position, body.rotation, Time.fixedDeltaTime,
            out Vector3 nextPosition, out Quaternion nextRotation);
        rotationDelta = nextRotation * Quaternion.Inverse(body.rotation);
        Vector3 nextPoint = nextPosition + rotationDelta * (point - body.position);
        velocity = (nextPoint - point) / Time.fixedDeltaTime;
        return true;
    }

    private void GetNextPose(Vector3 currentPosition, Quaternion currentRotation, float deltaTime,
        out Vector3 position, out Quaternion rotation)
    {
        Vector3 worldAxis = rotationTarget == null ? currentRotation * localAxis : transform.TransformDirection(localAxis);
        Quaternion step = Quaternion.AngleAxis(degreesPerSecond * deltaTime, worldAxis.normalized);
        rotation = step * currentRotation;

        // 原点と中心の距離を回転前後で補正し、ワールド上の中心位置を保つ。
        position = currentPosition + (GetCenterOffset(currentRotation) - GetCenterOffset(rotation));
    }

    private Vector3 GetCenterOffset(Quaternion rotation)
    {
        Vector3 scaledCenter = Vector3.Scale(targetLocalCenter, target.localScale);
        Transform parent = target.parent;
        return parent == null
            ? rotation * scaledCenter
            : parent.TransformVector(Quaternion.Inverse(parent.rotation) * rotation * scaledCenter);
    }
}

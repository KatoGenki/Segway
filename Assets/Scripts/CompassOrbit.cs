using UnityEngine;

/// <summary>支点を中心に、コンパスの先端のような円軌道でオブジェクトを回します。</summary>
[DisallowMultipleComponent]
public sealed class CompassOrbit : MonoBehaviour
{
    // 円の中心に置くオブジェクト。開始位置と支点の距離で半径が決まる。
    [SerializeField, Tooltip("円の中心に置くオブジェクトを指定します。")]
    private Transform pivot;

    // 支点のローカル座標で指定する回転軸。Y軸なら支点に対して水平に回る。
    [SerializeField, Tooltip("支点のローカル回転軸です。通常は (0, 1, 0) を使います。")]
    private Vector3 rotationAxis = Vector3.up;

    // 1秒あたりの回転角度。負の値なら逆向きになる。
    [SerializeField, Tooltip("1秒あたりの回転角度です。負の値で逆方向に回ります。")]
    private float degreesPerSecond = 30f;

    // 円軌道に沿って、モデルの向きも支点の周りに回すかどうか。
    [SerializeField, Tooltip("オンにするとモデルの向きも回転します。")]
    private bool rotateWithOrbit = true;

    // 接触する物体に足場の移動が伝わるよう、必要なインスタンスだけ物理で動かす。
    [SerializeField, Tooltip("摩擦のある移動足場では、同じオブジェクトのキネマティック Rigidbody を指定します。")]
    private Rigidbody kinematicBody;

    private void Awake()
    {
        if (kinematicBody != null && kinematicBody.isKinematic && kinematicBody.interpolation == RigidbodyInterpolation.None)
        {
            kinematicBody.interpolation = RigidbodyInterpolation.Interpolate;
        }
    }

    /// <summary>接地点が次の物理更新で移動する距離から、足場の速度を求めます。</summary>
    public bool TryGetSupportVelocity(Vector3 worldPoint, out Vector3 velocity)
    {
        velocity = Vector3.zero;
        if (!isActiveAndEnabled || kinematicBody == null || !kinematicBody.isKinematic || !CanOrbit())
        {
            return false;
        }

        Vector3 position = kinematicBody.position;
        Quaternion orientation = kinematicBody.rotation;
        GetNextPose(position, orientation, Time.fixedDeltaTime, out Vector3 nextPosition, out Quaternion nextOrientation);
        Vector3 offset = worldPoint - position;
        Vector3 nextPoint = nextPosition + (nextOrientation * Quaternion.Inverse(orientation)) * offset;
        velocity = (nextPoint - worldPoint) / Time.fixedDeltaTime;
        return true;
    }

    private void Update()
    {
        if (kinematicBody == null && CanOrbit())
        {
            GetNextPose(transform.position, transform.rotation, Time.deltaTime,
                out Vector3 position, out Quaternion orientation);
            transform.SetPositionAndRotation(position, orientation);
        }
    }

    private void FixedUpdate()
    {
        if (kinematicBody == null || !kinematicBody.isKinematic || !CanOrbit())
        {
            return;
        }

        // 物理シミュレーションが接触時の足場速度を扱えるよう、Rigidbody の移動先を設定する。
        GetNextPose(kinematicBody.position, kinematicBody.rotation, Time.fixedDeltaTime,
            out Vector3 position, out Quaternion orientation);
        kinematicBody.MovePosition(position);
        if (rotateWithOrbit)
        {
            kinematicBody.MoveRotation(orientation);
        }
    }

    private bool CanOrbit()
    {
        return pivot != null && pivot != transform && !pivot.IsChildOf(transform)
            && rotationAxis.sqrMagnitude >= 0.000001f;
    }

    private void GetNextPose(Vector3 currentPosition, Quaternion currentRotation, float deltaTime,
        out Vector3 position, out Quaternion orientation)
    {
        // 支点からの位置ベクトルを回すと、距離を保ったまま円軌道を描く。
        Vector3 worldAxis = pivot.TransformDirection(rotationAxis.normalized);
        Quaternion step = Quaternion.AngleAxis(degreesPerSecond * deltaTime, worldAxis);
        position = pivot.position + step * (currentPosition - pivot.position);
        orientation = rotateWithOrbit ? step * currentRotation : currentRotation;
    }
}

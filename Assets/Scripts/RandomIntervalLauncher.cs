using UnityEngine;
using UnityEngine.Serialization;

/// <summary>一定の方向へ、射出するたびに待ち時間を抽選してオブジェクトを飛ばします。</summary>
[DisallowMultipleComponent]
public sealed class RandomIntervalLauncher : MonoBehaviour
{
    [SerializeField, Tooltip("射出するPrefabの、ルートに付いた非キネマティックの Rigidbody を指定します。")]
    private Rigidbody projectilePrefab;

    [SerializeField, Tooltip("射出位置と方向の基準です。空欄の場合は、このオブジェクトを基準にします。")]
    private Transform launchPoint;

    [SerializeField, Tooltip("射出位置のローカル座標で指定する方向です。有効化した時点のワールド方向で固定します。")]
    private Vector3 localLaunchDirection = Vector3.forward;

    [SerializeField, Min(0.02f), Tooltip("射出から次の射出までの最短時間（秒）です。")]
    private float minInterval = 1f;

    [SerializeField, Min(0.02f), Tooltip("射出から次の射出までの最長時間（秒）です。")]
    private float maxInterval = 3f;

    [SerializeField, Min(0.01f), Tooltip("射出時に抽選する初速の最小値（Unity単位／秒）です。")]
    private float minLaunchSpeed = 5f;

    // 既存の初速設定は、範囲の上限として引き継ぐ。
    [FormerlySerializedAs("launchSpeed")]
    [SerializeField, Min(0.01f), Tooltip("射出時に抽選する初速の最大値（Unity単位／秒）です。")]
    private float maxLaunchSpeed = 10f;

    [SerializeField, Min(0.1f), Tooltip("射出したオブジェクトが消えるまでの時間（秒）です。")]
    private float projectileLifetime = 8f;

    private Transform origin;
    private Vector3 launchDirection;
    private Quaternion launchRotation;
    private float remainingTime;

    private void OnValidate()
    {
        minInterval = Mathf.Max(0.02f, minInterval);
        maxInterval = Mathf.Max(minInterval, maxInterval);
        maxLaunchSpeed = Mathf.Max(0.01f, maxLaunchSpeed);
        minLaunchSpeed = Mathf.Clamp(minLaunchSpeed, 0.01f, maxLaunchSpeed);
        projectileLifetime = Mathf.Max(0.1f, projectileLifetime);
    }

    private void OnEnable()
    {
        if (projectilePrefab == null || projectilePrefab.isKinematic || localLaunchDirection.sqrMagnitude < 0.000001f)
        {
            Debug.LogWarning("Random Interval Launcher に非キネマティックの Rigidbody を持つ Prefab と、ゼロ以外の射出方向を指定してください。", this);
            enabled = false;
            return;
        }

        // 位置は各射出時に参照し、方向と初期姿勢は有効化時に固定する。
        origin = launchPoint != null ? launchPoint : transform;
        launchDirection = origin.TransformDirection(localLaunchDirection.normalized);
        launchRotation = Quaternion.FromToRotation(origin.forward, launchDirection) * origin.rotation;
        remainingTime = Random.Range(minInterval, maxInterval);
    }

    private void Update()
    {
        remainingTime -= Time.deltaTime;
        if (remainingTime > 0f)
        {
            return;
        }

        Rigidbody projectile = Instantiate(projectilePrefab, origin.position, launchRotation);
        // 発射ごとに初速だけを抽選し、有効化時に決めた方向に適用する。
        float speed = Random.Range(minLaunchSpeed, maxLaunchSpeed);
        projectile.linearVelocity = launchDirection * speed;

        // 長時間プレイしても射出物が残り続けないようにする。
        Destroy(projectile.gameObject, projectileLifetime);
        remainingTime = Random.Range(minInterval, maxInterval);
    }
}

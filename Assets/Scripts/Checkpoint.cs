using UnityEngine;

/// <summary>プレイヤーが接触したとき、復帰先を登録します。</summary>
[DisallowMultipleComponent]
public sealed class Checkpoint : MonoBehaviour
{
    [SerializeField, Tooltip("R キーまたはゲームパッドのメニューボタンで戻る位置です。空欄なら直下の RespawnPoint を使います。")]
    private Transform respawnPoint;

    private void Awake()
    {
        if (respawnPoint == null)
            respawnPoint = transform.Find("RespawnPoint");
    }

    private void OnTriggerEnter(Collider other) => Register(other.attachedRigidbody);

    private void OnCollisionEnter(Collision collision) => Register(collision.rigidbody);

    private void Register(Rigidbody otherBody)
    {
        if (isActiveAndEnabled && respawnPoint != null && otherBody != null
            && otherBody.TryGetComponent(out PlayerController player))
        {
            player.RegisterCheckpoint(respawnPoint);
        }
    }
}

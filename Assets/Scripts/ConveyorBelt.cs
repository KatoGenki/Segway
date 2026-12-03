using System.Collections.Generic;
using UnityEngine;

/// <summary>ベルトの模様を流し、ベルト上に接地した物体を搬送します。</summary>
[RequireComponent(typeof(BoxCollider), typeof(MeshRenderer))]
public sealed class ConveyorBelt : MonoBehaviour
{
    [Tooltip("ベルトの搬送速度（m/s）。負の値で逆方向、0で停止。")]
    [SerializeField] private float beltSpeed = 1.5f;
    [Tooltip("ベルトとの速度差を縮める最大加速度（m/s²）。")]
    [SerializeField, Min(0f)] private float carryAcceleration = 12f;
    [Tooltip("モデルのローカルZが1増えたときの、ベルト面のUVのV方向の増分。")]
    [SerializeField] private float vPerLocalMeter = 0.5222f;

    private static readonly int BaseMapTransform = Shader.PropertyToID("_BaseMap_ST");
    private readonly HashSet<Rigidbody> carriedThisStep = new();
    private BoxCollider beltCollider;
    private MeshRenderer beltRenderer;
    private MaterialPropertyBlock beltProperties;
    private Vector4 baseTextureTransform;
    private float scrollPhase;

    /// <summary>配置したベルトの向きと現在の設定から、ワールド空間の表面速度を返します。</summary>
    public Vector3 SurfaceVelocity => isActiveAndEnabled ? transform.forward * beltSpeed : Vector3.zero;

    public float CarryAcceleration => carryAcceleration;

    private void Awake()
    {
        beltCollider = GetComponent<BoxCollider>();
        beltRenderer = GetComponent<MeshRenderer>();
        beltProperties = new MaterialPropertyBlock();
        Material material = beltRenderer.sharedMaterial;
        Vector2 tiling = material.GetTextureScale("_BaseMap");
        Vector2 offset = material.GetTextureOffset("_BaseMap");
        baseTextureTransform = new Vector4(tiling.x, tiling.y, offset.x, offset.y);
    }

    private void Update()
    {
        // UVオフセットを搬送方向と逆にずらすと、見える模様は物体と同じ方向へ移動する。
        float metersPerLocalUnit = transform.TransformVector(Vector3.forward).magnitude;
        if (metersPerLocalUnit <= 0.0001f) return;
        float localDistance = beltSpeed * Time.deltaTime / metersPerLocalUnit;
        scrollPhase = Mathf.Repeat(scrollPhase - localDistance * vPerLocalMeter * baseTextureTransform.y, 1f);
        Vector4 uv = baseTextureTransform;
        uv.w += scrollPhase;
        beltRenderer.GetPropertyBlock(beltProperties);
        beltProperties.SetVector(BaseMapTransform, uv);
        beltRenderer.SetPropertyBlock(beltProperties);
    }

    private void FixedUpdate() => carriedThisStep.Clear();

    private void OnCollisionEnter(Collision collision) => CarryOnBelt(collision);

    private void OnCollisionStay(Collision collision) => CarryOnBelt(collision);

    private void CarryOnBelt(Collision collision)
    {
        Rigidbody target = collision.rigidbody;
        // Segwayは自前の接地処理で表面速度を取り込むため、同じ物体を二重に加速しない。
        if (!isActiveAndEnabled || target == null || target.isKinematic ||
            target.TryGetComponent<PlayerController>(out _) || carriedThisStep.Contains(target))
            return;

        for (int i = 0; i < collision.contactCount; i++)
        {
            ContactPoint contact = collision.GetContact(i);
            // ベルトの側面や裏面に触れただけの物体は搬送しない。
            if (contact.thisCollider != beltCollider || Vector3.Dot(contact.normal, -transform.up) < 0.65f)
                continue;

            carriedThisStep.Add(target);
            Vector3 direction = transform.forward;
            float currentSpeed = Vector3.Dot(target.linearVelocity, direction);
            float maxChange = carryAcceleration * Time.fixedDeltaTime;
            float change = Mathf.Clamp(beltSpeed - currentSpeed, -maxChange, maxChange);
            target.AddForce(direction * change, ForceMode.VelocityChange);
            break;
        }
    }
}

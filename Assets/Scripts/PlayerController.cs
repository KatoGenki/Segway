using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// セグウェイ風の慣性移動を行うプレイヤー用コントローラーです。
/// マウスまたはゲームパッド左スティックで、前後加速だけを操作します。
/// カメラ操作はこのスクリプトでは扱わず、別コンポーネントに任せます。
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public sealed class PlayerController : MonoBehaviour
{
    [Header("References")]
    // 物理移動・衝突判定を担当するプレイヤー本体のRigidbody。
    [SerializeField] private Rigidbody body;
    // 本体の物理姿勢とは分けて、クリック旋回とリーン演出を表示する子モデル。
    [SerializeField] private Transform visualRoot;
    // 人物モデルの停止・前進・後退アニメーションへ前後入力を渡すコンポーネント。
    [SerializeField] private SegwayRiderAnimation riderAnimation;

    [Header("Movement")]
    // 前進時に到達できる最高速度。
    [SerializeField, Min(0f)] private float maxForwardSpeed = 5f;
    // 左右クリックを押している間に変化する見出し角度の速さ（度/秒）。
    [SerializeField, Min(0f)] private float clickTurnSpeed = 120f;
    // Inputが最大値のときに加える前後の駆動力。Inputは0.05刻みでこの力へ反映される。
    [SerializeField, Min(0f)] private float maxDriveForce = 20f;
    // 同じ前後方向のままInputを弱めたとき、目標速度まで一定で加える減速力。
    [SerializeField, Min(0f)] private float inputReductionDecelerationForce = 10f;
    // デッドゾーン内で前後の水平速度を落とす強さ。駆動中より強めに設定する。
    [SerializeField, Min(0f)] private float deadZoneDeceleration = 8f;

    [Header("Jump")]
    // 地面から押し出すジャンプの瞬間的な力。
    [SerializeField, Min(0f)] private float jumpImpulse = 6.5f;
    // 着地直前に押したジャンプ入力を受け付ける猶予時間。
    [SerializeField, Min(0f)] private float jumpBufferSeconds = 0.12f;

    [Header("Mouse input")]
    // 相対マウス移動を仮想スティック最大入力へ変換するための移動距離。小さいほど敏感。
    [SerializeField, Min(1f)] private float mouseAccelerationSensitivity = 18f;
    // この範囲内の前後入力は速度0として扱う安全圏。入力の微小な揺れを移動へ反映しない。
    [SerializeField, Range(0f, 0.95f)] private float forwardInputDeadZone = 0.12f;
    // マウスを画面外へ出さず、連続した軌跡入力を受け取るための設定。
    [SerializeField] private bool lockCursorForMouseSteering = true;

    [Header("Visual lean")]
    // 前後入力でプレイヤーが傾く最大角度。Inspectorで0〜30度の範囲を調整できる。
    [SerializeField, Range(0f, 30f)] private float maxLeanAngle = 30f;
    // 見た目の傾きが目標角度へ追従する速さ。
    [SerializeField, Min(0f)] private float leanResponse = 12f;

    [Header("Virtual stick display")]
    // 再生中に画面左下へ、現在の操作用スティック入力を表示するかどうか。
    [SerializeField] private bool showVirtualStick = true;
    // 画面上へ描画する仮想スティック外周の直径（ピクセル）。
    [SerializeField, Min(64f)] private float virtualStickDisplaySize = 150f;
    // 画面左下から仮想スティック外周までの余白（ピクセル）。
    [SerializeField] private Vector2 virtualStickDisplayMargin = new(24f, 24f);

    // 現在フレームで物理移動へ渡す、前後方向だけの入力値。
    private float forwardInput;
    // デッドゾーン適用前の前後入力。UIで実際のマウス／スティック位置を表示する。
    private float rawForwardInput;
    // 現在フレームで見出し角を変える、左クリック=-1・右クリック=1の旋回入力値。
    private float turnInput;
    // 物理接触の回転と切り離した、前後移動に使うプレイヤーの見出し角度。
    private float headingYaw;
    // モデルに設定済みの向きや傾きを失わないため、開始時に保存するローカル回転。
    private Quaternion visualRootBaseLocalRotation;
    // visualRoot が未指定の既存Prefabで、表示モデルだけを傾ける対象の直下Transform群。
    private Transform[] automaticVisualRoots;
    // 表示モデルを傾ける前の、各Transformのローカル位置。
    private Vector3[] automaticVisualRootBaseLocalPositions;
    // 表示モデルを傾ける前の、各Transformのローカル回転。
    private Quaternion[] automaticVisualRootBaseLocalRotations;
    // フレームごとの相対マウス移動を積み上げた、前後用の仮想スティック入力。
    private float relativeMouseForwardInput;
    // ジャンプボタンが押された後に残る入力受付時間。
    private float bufferedJumpTime;
    // ジャンプ中は壁へ押し付ける前後駆動を停止するための状態。
    private bool isJumping;
    // 子タイヤから取得する、現在ジャンプ可能かどうかの状態。
    private TireController[] tires;
    // 直近の物理更新で接触した、移動を妨げる壁面の法線。
    private Vector3 blockingWallNormal;
    // 壁面に触れた物理時刻。停止時に壁へ力を加えない判定に使う。
    private float lastWallContactFixedTime = float.NegativeInfinity;
    // 外周円を描くために実行時だけ生成する半透明テクスチャ。
    private Texture2D virtualStickBaseTexture;
    // 入力位置を示すノブを描くために実行時だけ生成するテクスチャ。
    private Texture2D virtualStickKnobTexture;

    // 前後入力を駆動力へ換算するときの固定刻み幅。
    private const float ForwardInputSpeedStep = 0.05f;
    // これ以下の水平速度なら、壁に押し付けて停止しているとみなす。
    private const float WallBlockSpeedThreshold = 0.1f;
    // この値より水平に近い接触面を壁として扱う。
    private const float WallContactMaxUpDot = 0.35f;

    /// <summary>Inspectorから追加した直後に必要なRigidbody参照を自動設定します。</summary>
    private void Reset()
    {
        body = GetComponent<Rigidbody>();
    }

    /// <summary>必要な参照を補完し、物理的に倒れないプレイヤー本体を設定します。</summary>
    private void Awake()
    {
        if (body == null)
        {
            body = GetComponent<Rigidbody>();
        }

        // 衝突で発生する角速度は全軸で固定し、旋回は下のコードからY軸角度だけを明示的に設定する。
        body.constraints |= RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY | RigidbodyConstraints.FreezeRotationZ;
        body.angularVelocity = Vector3.zero;
        body.rotation = Quaternion.identity;
        headingYaw = 0f;
        if (visualRoot != null)
        {
            visualRootBaseLocalRotation = visualRoot.localRotation;
        }
        else
        {
            CacheAutomaticVisualRoots();
        }

        if (riderAnimation == null)
        {
            riderAnimation = GetComponentInChildren<SegwayRiderAnimation>(true);
        }

        if (riderAnimation == null)
        {
            riderAnimation = FindAnyObjectByType<SegwayRiderAnimation>();
        }

        tires = GetComponentsInChildren<TireController>(true);

        //SetCursorLock(lockCursorForMouseSteering);
    }

    /// <summary>前後入力と旋回入力を読み取り、ジャンプの入力バッファと見た目のリーンを更新します。</summary>
    private void Update()
    {
        UpdateCursorLockState();
        forwardInput = ReadForwardInput();
        Gamepad gamepad = Gamepad.current;
        turnInput = ReadTurnInput(gamepad);
        riderAnimation?.SetForwardInput(forwardInput);

        bool jumpPressed = Keyboard.current?.spaceKey.wasPressedThisFrame == true
            || gamepad?.buttonSouth.wasPressedThisFrame == true; // XboxパッドのAボタン。
        if (jumpPressed)
        {
            bufferedJumpTime = jumpBufferSeconds;
        }
        else
        {
            bufferedJumpTime -= Time.deltaTime;
        }

        UpdateVisualLean();
    }

    /// <summary>物理更新のタイミングで旋回、前後移動、ジャンプを適用します。</summary>
    private void FixedUpdate()
    {
        ResolveTireGroundPenetration();
        ApplyTurn();
        TryJump();
        ApplyForwardMovement();
    }

    /// <summary>左スティックまたは相対マウス移動を、前後入力として読み取ります。</summary>
    private float ReadForwardInput()
    {
        Vector2 gamepadInput = Gamepad.current != null ? Gamepad.current.leftStick.ReadValue() : Vector2.zero;

        // 実機の左スティックを前後へ倒している間は、その縦軸入力を優先する。
        if (Mathf.Abs(gamepadInput.y) > 0.0001f)
        {
            rawForwardInput = Mathf.Clamp(gamepadInput.y, -1f, 1f);
            return ApplyForwardInputDeadZone(rawForwardInput);
        }

        if (Mouse.current == null)
        {
            rawForwardInput = 0f;
            return 0f;
        }

        // 毎フレームの相対移動量を積み上げるため、ゲーム開始時の画面座標を基準にしない。
        float relativeVerticalMovement = Mouse.current.delta.ReadValue().y;
        relativeMouseForwardInput = Mathf.Clamp(
            relativeMouseForwardInput + relativeVerticalMovement / mouseAccelerationSensitivity,
            -1f,
            1f);
        rawForwardInput = relativeMouseForwardInput;
        return ApplyForwardInputDeadZone(rawForwardInput);
    }

    /// <summary>前後入力の安全圏を適用し、範囲外の入力は最大値1まで滑らかに再スケールします。</summary>
    private float ApplyForwardInputDeadZone(float input)
    {
        float clampedInput = Mathf.Clamp(input, -1f, 1f);
        float absoluteInput = Mathf.Abs(clampedInput);
        if (absoluteInput <= forwardInputDeadZone)
        {
            return 0f;
        }

        float rescaledInput = (absoluteInput - forwardInputDeadZone) / (1f - forwardInputDeadZone);
        return Mathf.Sign(clampedInput) * rescaledInput;
    }

    /// <summary>左クリックまたはLBで左旋回、右クリックまたはRBで右旋回。左右同時入力は相殺します。</summary>
    private static float ReadTurnInput(Gamepad gamepad)
    {
        Mouse mouse = Mouse.current;
        bool turnLeft = mouse?.leftButton.isPressed == true || gamepad?.leftShoulder.isPressed == true;
        bool turnRight = mouse?.rightButton.isPressed == true || gamepad?.rightShoulder.isPressed == true;
        return turnLeft == turnRight ? 0f : (turnLeft ? -1f : 1f);
    }

    /// <summary>Escでカーソルを解放し、意図しないゲーム操作を停止します。</summary>
    private void UpdateCursorLockState()
    {
        if (!lockCursorForMouseSteering || Keyboard.current == null)
        {
            return;
        }

        if (Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            SetCursorLock(false);
        }
    }

    /// <summary>マウス軌跡を連続して取得できるように、カーソルの表示とロック状態を切り替えます。</summary>
    private static void SetCursorLock(bool shouldLock)
    {
        Cursor.lockState = shouldLock ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !shouldLock;
    }

    /// <summary>旋回に使う見出し角度を更新し、Colliderを持つ物理本体はY軸だけ回転させます。</summary>
    private void ApplyTurn()
    {
        headingYaw += turnInput * clickTurnSpeed * Time.fixedDeltaTime;
        body.rotation = Quaternion.Euler(0f, headingYaw, 0f);
    }

    /// <summary>左右どちらかのタイヤが接地中なら、0.05刻みの前後入力に応じた駆動力を加えます。</summary>
    private void ApplyForwardMovement()
    {
        if (isJumping)
        {
            // 上昇中、または空中にいる間は前後駆動を止めて壁登りを防ぐ。
            if (body.linearVelocity.y > 0f || !HasGroundedTire())
            {
                return;
            }

            // 下降してタイヤが再び地面へ触れた時点で、通常の前後駆動を再開する。
            isJumping = false;
        }

        // 空中では新しい移動速度を与えず、現在の慣性だけを維持する。
        if (!HasGroundedTire())
        {
            return;
        }

        Vector3 headingForward = Quaternion.Euler(0f, headingYaw, 0f) * Vector3.forward;
        // 前後入力を0.05刻みに丸め、その刻みに対応する駆動力だけを使用する。
        float quantizedForwardInput = QuantizeForwardInput(forwardInput);
        if (Mathf.Abs(quantizedForwardInput) <= 0.0001f)
        {
            ApplyDeadZoneDeceleration();
            return;
        }

        float currentForwardSpeed = Vector3.Dot(body.linearVelocity, headingForward);
        if (IsStoppedAgainstWall(headingForward, quantizedForwardInput))
        {
            // 停止したまま壁を押す入力では、接触解決による上方向への押し出しを発生させない。
            return;
        }

        float targetForwardSpeed = quantizedForwardInput * maxForwardSpeed;
        bool inputOpposesCurrentMotion = currentForwardSpeed * quantizedForwardInput < 0f;
        bool inputRequestsLowerSameDirectionSpeed = currentForwardSpeed * quantizedForwardInput > 0f
            && Mathf.Abs(currentForwardSpeed) > Mathf.Abs(targetForwardSpeed);

        if (inputOpposesCurrentMotion)
        {
            // 前後を切り替える場合も、前進加速と同じくInputに比例した駆動力を使う。
            body.AddForce(headingForward * (quantizedForwardInput * maxDriveForce), ForceMode.Force);
            return;
        }

        if (inputRequestsLowerSameDirectionSpeed)
        {
            // 同方向のままInputを戻したときは、速度の向きと反対へ一定の減速力を加える。
            body.AddForce(headingForward * (-Mathf.Sign(currentForwardSpeed) * inputReductionDecelerationForce), ForceMode.Force);
            return;
        }

        bool isAtRequestedSpeed = Mathf.Sign(quantizedForwardInput) == Mathf.Sign(currentForwardSpeed)
            && Mathf.Abs(currentForwardSpeed) >= Mathf.Abs(targetForwardSpeed);
        if (!isAtRequestedSpeed)
        {
            // 0.05ごとに変化するInputを、前後へ加える駆動力へ変換する。
            body.AddForce(headingForward * (quantizedForwardInput * maxDriveForce), ForceMode.Force);
        }
    }

    /// <summary>入力を0.05刻みへ丸め、刻みごとの安定した目標速度を作ります。</summary>
    private static float QuantizeForwardInput(float input)
    {
        return Mathf.Clamp(
            Mathf.Round(input / ForwardInputSpeedStep) * ForwardInputSpeedStep,
            -1f,
            1f);
    }

    /// <summary>デッドゾーン内では駆動せず、水平速度へ強めの減速を掛けます。</summary>
    private void ApplyDeadZoneDeceleration()
    {
        Vector3 horizontalVelocity = new(body.linearVelocity.x, 0f, body.linearVelocity.z);
        Vector3 nextHorizontalVelocity = Vector3.MoveTowards(
            horizontalVelocity,
            Vector3.zero,
            deadZoneDeceleration * Time.fixedDeltaTime);
        body.linearVelocity = nextHorizontalVelocity + Vector3.up * body.linearVelocity.y;
    }

    /// <summary>タイヤが床面へ沈んだ分だけ上へ戻し、壁面では補正しません。</summary>
    private void ResolveTireGroundPenetration()
    {
        if (isJumping || body.linearVelocity.y > 0f)
        {
            return;
        }

        float largestPenetration = 0f;
        foreach (TireController tire in tires)
        {
            largestPenetration = Mathf.Max(largestPenetration, tire.GetGroundPenetration());
        }

        if (largestPenetration <= 0.0001f)
        {
            return;
        }

        body.position += Vector3.up * largestPenetration;
        if (body.linearVelocity.y < 0f)
        {
            body.linearVelocity = new Vector3(body.linearVelocity.x, 0f, body.linearVelocity.z);
        }
    }

    /// <summary>停止状態で前方または後方の壁を押している場合にtrueを返します。</summary>
    private bool IsStoppedAgainstWall(Vector3 headingForward, float input)
    {
        if (Time.fixedTime - lastWallContactFixedTime > Time.fixedDeltaTime * 1.5f)
        {
            return false;
        }

        Vector3 horizontalVelocity = new(body.linearVelocity.x, 0f, body.linearVelocity.z);
        if (horizontalVelocity.magnitude > WallBlockSpeedThreshold)
        {
            return false;
        }

        Vector3 driveDirection = headingForward * Mathf.Sign(input);
        return Vector3.Dot(driveDirection, -blockingWallNormal) > 0.5f;
    }

    /// <summary>壁に当たった事実だけを記録し、次の物理更新で壁へ押す駆動力を止めます。</summary>
    private void OnCollisionStay(Collision collision)
    {
        foreach (ContactPoint contact in collision.contacts)
        {
            if (Mathf.Abs(Vector3.Dot(contact.normal, Vector3.up)) > WallContactMaxUpDot)
            {
                continue;
            }

            blockingWallNormal = contact.normal;
            lastWallContactFixedTime = Time.fixedTime;
            return;
        }
    }

    /// <summary>左右いずれかのタイヤが接地中かつ、バッファ中のジャンプ入力があるときだけジャンプします。</summary>
    private void TryJump()
    {
        if (isJumping || !HasGroundedTire() || bufferedJumpTime <= 0f)
        {
            return;
        }

        bufferedJumpTime = 0f;
        isJumping = true;
        // ジャンプ前の水平速度を維持し、走行中の慣性を空中へ引き継ぐ。
        body.AddForce(Vector3.up * jumpImpulse, ForceMode.Impulse);
    }

    /// <summary>左右どちらかのタイヤが接地しているときだけ true を返します。</summary>
    private bool HasGroundedTire()
    {
        foreach (TireController tire in tires)
        {
            if (tire.IsGrounded)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>物理本体を倒さず、子モデルへクリック旋回と前後リーンを反映します。</summary>
    private void UpdateVisualLean()
    {
        // Y軸旋回は物理本体の親回転で済ませ、子モデルには前後リーンだけを加える。
        Quaternion visualRotation = Quaternion.Euler(forwardInput * maxLeanAngle, 0f, 0f);

        if (visualRoot != null)
        {
            Quaternion targetLean = visualRotation * visualRootBaseLocalRotation;
            visualRoot.localRotation = Quaternion.Slerp(
                visualRoot.localRotation,
                targetLean,
                1f - Mathf.Exp(-leanResponse * Time.deltaTime));
            return;
        }

        for (int i = 0; i < automaticVisualRoots.Length; i++)
        {
            Transform modelRoot = automaticVisualRoots[i];
            modelRoot.localPosition = Vector3.Lerp(
                modelRoot.localPosition,
                visualRotation * automaticVisualRootBaseLocalPositions[i],
                1f - Mathf.Exp(-leanResponse * Time.deltaTime));
            modelRoot.localRotation = Quaternion.Slerp(
                modelRoot.localRotation,
                visualRotation * automaticVisualRootBaseLocalRotations[i],
                1f - Mathf.Exp(-leanResponse * Time.deltaTime));
        }
    }

    /// <summary>未設定のvisualRootの代わりに、タイヤ以外の表示用直下モデルを記録します。</summary>
    private void CacheAutomaticVisualRoots()
    {
        int visualRootCount = 0;
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child.GetComponent<TireController>() == null && child.GetComponent<WheelCollider>() == null)
            {
                visualRootCount++;
            }
        }

        automaticVisualRoots = new Transform[visualRootCount];
        automaticVisualRootBaseLocalPositions = new Vector3[visualRootCount];
        automaticVisualRootBaseLocalRotations = new Quaternion[visualRootCount];

        int visualRootIndex = 0;
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child.GetComponent<TireController>() != null || child.GetComponent<WheelCollider>() != null)
            {
                continue;
            }

            automaticVisualRoots[visualRootIndex] = child;
            automaticVisualRootBaseLocalPositions[visualRootIndex] = child.localPosition;
            automaticVisualRootBaseLocalRotations[visualRootIndex] = child.localRotation;
            visualRootIndex++;
        }
    }

    /// <summary>再生画面の左下に、マウスまたは左スティックから得た現在の仮想入力を描画します。</summary>
    private void OnGUI()
    {
        if (!showVirtualStick)
        {
            return;
        }

        EnsureVirtualStickTextures();

        float size = virtualStickDisplaySize;
        Rect baseRect = new(
            virtualStickDisplayMargin.x,
            Screen.height - virtualStickDisplayMargin.y - size,
            size,
            size);
        GUI.DrawTexture(baseRect, virtualStickBaseTexture);

        // 前後入力だけを、仮想スティックの縦方向ノブ位置へ反映する。
        Vector2 virtualStickInput = new(0f, forwardInput);
        float knobSize = size * 0.28f;
        float movableRadius = (size - knobSize) * 0.5f;
        Vector2 center = baseRect.center;
        Vector2 knobCenter = center + new Vector2(virtualStickInput.x, -virtualStickInput.y) * movableRadius;
        Rect knobRect = new(knobCenter.x - knobSize * 0.5f, knobCenter.y - knobSize * 0.5f, knobSize, knobSize);
        GUI.DrawTexture(knobRect, virtualStickKnobTexture);

        float currentForwardSpeed = body == null
            ? 0f
            : Vector3.Dot(
                body.linearVelocity,
                Quaternion.Euler(0f, headingYaw, 0f) * Vector3.forward);
        Rect infoRect = new(baseRect.x, baseRect.y - 88f, size, 84f);
        GUI.Box(infoRect, GUIContent.none);
        GUI.Label(new Rect(infoRect.x + 6f, infoRect.y + 4f, size - 12f, 20f), "Mouse / Left Stick");
        GUI.Label(new Rect(infoRect.x + 6f, infoRect.y + 24f, size - 12f, 20f), $"Input: {rawForwardInput:F2}");
        GUI.Label(new Rect(infoRect.x + 6f, infoRect.y + 44f, size - 12f, 20f), $"Dead Zone: +/-{forwardInputDeadZone:F2}");
        GUI.Label(new Rect(infoRect.x + 6f, infoRect.y + 64f, size - 12f, 20f), $"Speed: {currentForwardSpeed:F2}");
    }

    /// <summary>仮想スティック描画に必要な円形テクスチャを、最初の描画時だけ生成します。</summary>
    private void EnsureVirtualStickTextures()
    {
        if (virtualStickBaseTexture == null)
        {
            virtualStickBaseTexture = CreateCircleTexture(128, new Color(0.08f, 0.08f, 0.08f, 0.62f));
        }

        if (virtualStickKnobTexture == null)
        {
            virtualStickKnobTexture = CreateCircleTexture(128, new Color(0.9f, 0.95f, 1f, 0.9f));
        }
    }

    /// <summary>GUIで使う単色の円形テクスチャを生成します。</summary>
    private static Texture2D CreateCircleTexture(int size, Color color)
    {
        Texture2D texture = new(size, size, TextureFormat.RGBA32, false)
        {
            hideFlags = HideFlags.DontSave,
            filterMode = FilterMode.Bilinear
        };
        Color transparent = new(color.r, color.g, color.b, 0f);
        float radius = size * 0.5f;
        Vector2 center = new(radius - 0.5f, radius - 0.5f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                texture.SetPixel(x, y, Vector2.Distance(new Vector2(x, y), center) <= radius ? color : transparent);
            }
        }

        texture.Apply();
        return texture;
    }

    /// <summary>実行時に生成した仮想スティック用テクスチャを破棄します。</summary>
    private void OnDestroy()
    {
        Destroy(virtualStickBaseTexture);
        Destroy(virtualStickKnobTexture);
    }

}

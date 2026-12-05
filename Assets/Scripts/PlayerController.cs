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
    [SerializeField, Tooltip("移動や衝突の計算に使うプレイヤー本体の Rigidbody です。空欄なら同じオブジェクトから取得します。")] private Rigidbody body;
    // 指定した場合は、このカプセルの床との接触で移動とジャンプを許可する。
    [SerializeField, Tooltip("指定時はカプセル接地、未指定時は子の TireController と WheelCollider を使用します。")]
    private CapsuleCollider movementCapsule;
    // 本体の物理姿勢とは分けて、クリック旋回とリーン演出を表示する子モデル。
    [SerializeField, Tooltip("前後入力に合わせて傾ける表示モデルの親です。")] private Transform visualRoot;
    // 人物モデルの停止・前進・後退アニメーションへ前後入力を渡すコンポーネント。
    [SerializeField, Tooltip("前進・後退・停止の入力を人物の Animator に渡すコンポーネントです。")] private SegwayRiderAnimation riderAnimation;

    [Header("Movement")]
    // 前進時に到達できる最高速度。
    [SerializeField, Min(0f), Tooltip("前進・後退で使う基準の最高速度です（m/s）。")] private float maxForwardSpeed = 5f;
    // 左右クリックを押している間に変化する見出し角度の速さ（度/秒）。
    [SerializeField, Min(0f), Tooltip("左右クリックまたは LB／RB で旋回する速さです（度/秒）。")] private float clickTurnSpeed = 120f;
    // Inputが最大値のときに加える前後の駆動力。Inputは0.05刻みでこの力へ反映される。
    [SerializeField, Min(0f), Tooltip("前後入力が最大のときの駆動力です。入力は 0.05 刻みで反映されます。")] private float maxDriveForce = 20f;
    [SerializeField, Min(0f), Tooltip("下り坂で後退を始めたときに、速度の上限を増やす速さ（m/s²）。0で制限なし。")]
    private float reverseDownhillAcceleration;
    // 同じ前後方向のままInputを弱めたとき、目標速度まで一定で加える減速力。
    [SerializeField, Min(0f), Tooltip("同じ進行方向のまま入力を弱めたときにかかる減速力です。")] private float inputReductionDecelerationForce = 10f;
    // デッドゾーン内で前後の水平速度を落とす強さ。駆動中より強めに設定する。
    [SerializeField, Min(0f), Tooltip("前後入力がデッドゾーン内にあるときの減速の強さです。")] private float deadZoneDeceleration = 8f;
    // 接地中に乗り越えられる低い段差の高さ。0 で段差補正を無効にする。
    [SerializeField, Min(0f), Tooltip("乗り越えを補助する段差の最大高さです。0 で補助を無効にします。")] private float maxStepHeight = 0.12f;

    [Header("Jump")]
    // 地面から押し出すジャンプの瞬間的な力。
    [SerializeField, Min(0f), Tooltip("ジャンプ開始時に上向きに加える瞬間的な力です。")] private float jumpImpulse = 6.5f;
    // 着地直前に押したジャンプ入力を受け付ける猶予時間。
    [SerializeField, Min(0f), Tooltip("着地前に押したジャンプ入力を覚えておく時間です（秒）。")] private float jumpBufferSeconds = 0.12f;
    // カプセル接地として扱う床面の最大傾斜角度。
    [SerializeField, Range(0f, 89f), Tooltip("カプセルが床として扱う面の最大傾斜です（度）。")] private float maxCapsuleGroundAngle = 55f;

    [Header("Mouse input")]
    // 相対マウス移動を仮想スティック最大入力へ変換するための移動距離。小さいほど敏感。
    [SerializeField, Min(1f), Tooltip("前後入力が最大になるまでのマウス縦移動量です。小さいほど敏感になります。")] private float mouseAccelerationSensitivity = 18f;
    // この範囲内の前後入力は速度0として扱う安全圏。入力の微小な揺れを移動へ反映しない。
    [SerializeField, Range(0f, 0.95f), Tooltip("前後入力を中立として扱う範囲です。値を上げると中立の範囲が広がります。")] private float forwardInputDeadZone = 0.12f;
    // マウスを画面外へ出さず、連続した軌跡入力を受け取るための設定。
    [SerializeField, Tooltip("オンにすると、Esc キーでマウスカーソルのロックを解除できます。")] private bool lockCursorForMouseSteering = true;

    [Header("Visual lean")]
    // 前後入力でプレイヤーが傾く最大角度。Inspectorで0〜30度の範囲を調整できる。
    [SerializeField, Range(0f, 30f), Tooltip("前後入力で表示モデルを傾ける最大角度です（度）。")] private float maxLeanAngle = 30f;
    // 見た目の傾きが目標角度へ追従する速さ。
    [SerializeField, Min(0f), Tooltip("表示モデルが目標の傾きへ追従する速さです。")] private float leanResponse = 12f;

    [Header("Virtual stick display")]
    // 再生中に画面左下へ、現在の操作用スティック入力を表示するかどうか。
    [SerializeField, Tooltip("画面左下の入力・デッドゾーン・速度の表示を切り替えます。")] private bool showVirtualStick = true;
    // 画面上へ描画する仮想スティック外周の直径（ピクセル）。
    [SerializeField, Min(64f), Tooltip("画面左下の仮想スティックの大きさです（ピクセル）。")] private float virtualStickDisplaySize = 150f;
    // 画面左下から仮想スティック外周までの余白（ピクセル）。
    [SerializeField, Tooltip("画面左下からの余白です。X が左、Y が下の余白です（ピクセル）。")] private Vector2 virtualStickDisplayMargin = new(24f, 24f);

    // 現在フレームで物理移動へ渡す、前後方向だけの入力値。
    private float forwardInput;
    // 下りで始まった後退の速度上限。路面の継ぎ目を通過しても同じ後退入力の間は維持する。
    private float reverseDownhillSpeedLimit = -1f;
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
    // 最後に触れたチェックポイントと、物理更新に渡すRキーの入力。
    private Transform checkpointRespawnPoint;
    private bool respawnRequested;
    // ジャンプ中は壁へ押し付ける前後駆動を停止するための状態。
    private bool isJumping;
    // カプセルを指定していないプレイヤーで使う接地判定。
    private TireController[] tires;
    // カプセルが床に接触した最後の物理時刻。
    private float lastCapsuleGroundContactTime = float.NegativeInfinity;
    // 段差の高さを測るため、直近の接地面の高さを記録する。
    private float capsuleGroundHeight;
    private Rigidbody capsuleGroundBody;
    private Collider capsuleGroundCollider;
    // 回転足場の接地点の速度。空中や静止床ではゼロ。
    private Vector3 movingGroundVelocity;
    private ConveyorBelt conveyorSupport;
    // 停止した位置を皿の座標で保持し、固定の解除時に元の衝突検出方式へ戻す。
    private Rigidbody movingGroundBody;
    private Rigidbody stoppedGroundBody;
    private Vector3 stoppedGroundOffset;
    private CollisionDetectionMode collisionModeBeforeHold;
    // 直近の物理更新で接触した、移動を妨げる壁面の法線。
    private Vector3 blockingWallNormal;
    // 進行を妨げた面の上に、乗れる床があるかを調べるための接触情報。
    private Vector3 blockingWallPoint;
    private Collider blockingWallCollider;
    // 壁面に触れた物理時刻。停止時に壁へ力を加えない判定に使う。
    private float lastWallContactFixedTime = float.NegativeInfinity;
    // 実際に駆動を続けている間だけ、発進できない時間を測る。
    private float stalledDriveTime;
    private float lastDriveForceTime = float.NegativeInfinity;
    private float lastDriveForceDirection;
    private WheelCollider[] stallDriveWheels;
    private float[] originalWheelDriveGrip;
    private bool stallGripReleased;
    // 外周円を描くために実行時だけ生成する半透明テクスチャ。
    private Texture2D virtualStickBaseTexture;
    // 入力位置を示すノブを描くために実行時だけ生成するテクスチャ。
    private Texture2D virtualStickKnobTexture;

    // 前後入力を駆動力へ換算するときの固定刻み幅。
    private const float ForwardInputSpeedStep = 0.05f;
    // これ以下の水平速度なら、壁に押し付けて停止しているとみなす。
    private const float WallBlockSpeedThreshold = 0.1f;
    private const float StallAssistDelay = 0.14f;
    private const float StallAssistClearance = 0.06f;
    // この値より水平に近い接触面を壁として扱う。
    private const float WallContactMaxUpDot = 0.35f;
    // 段差の上面を測る位置は、側面から少し内側にずらす。
    private const float StepProbeInset = 0.04f;
    private const float StepClearance = 0.01f;
    // 接地の補助は路面直近だけに限り、隙間を埋める追加の下降速度も抑える。
    private const float DownhillGroundGap = 0.06f;
    private const float MaxDownhillGapCorrectionSpeed = 0.6f;
    // 接触ソルバーで支えられる微小な沈みでは、車体位置を毎ステップ書き換えない。
    private const float TirePenetrationTolerance = 0.008f;
    // ベルトへ入った直後から、搬送方向の速度を目標へ寄せる。
    private const float ConveyorSpeedResponse = 35f;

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
        // シーンで設定された本体の向きから、前後移動に使う水平角度を読み取る。
        headingYaw = body.rotation.eulerAngles.y;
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

        if (movementCapsule != null)
        {
            // 静止中も接触通知を受け取り、次の移動・ジャンプ入力を受け付ける。
            body.sleepThreshold = 0f;
        }
        else
        {
            tires = GetComponentsInChildren<TireController>(true);
            if (body.interpolation == RigidbodyInterpolation.None)
            {
                body.interpolation = RigidbodyInterpolation.Interpolate;
            }
        }

        //SetCursorLock(lockCursorForMouseSteering);
    }

    /// <summary>前後入力と旋回入力を読み取り、ジャンプの入力バッファと見た目のリーンを更新します。</summary>
    private void Update()
    {
        UpdateCursorLockState();
        Gamepad gamepad = Gamepad.current;
        if (checkpointRespawnPoint != null
            && (Keyboard.current?.rKey.wasPressedThisFrame == true || gamepad?.startButton.wasPressedThisFrame == true))
        {
            respawnRequested = true;
        }

        forwardInput = ReadForwardInput();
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
        if (respawnRequested)
        {
            respawnRequested = false;
            if (checkpointRespawnPoint != null)
            {
                RespawnAtCheckpoint();
                return;
            }
        }

        float driveInput = QuantizeForwardInput(forwardInput);
        if (driveInput != 0f && body.IsSleeping())
        {
            // 停止中にスリープしても、入力を受けたら床との接触を再取得できるようにする。
            body.WakeUp();
        }

        if (stoppedGroundBody != null && driveInput == 0f && bufferedJumpTime <= 0f
            && TryFollowStoppedGround(out float platformYaw))
        {
            ApplyTurn(platformYaw);
            return;
        }

        ReleaseStoppedGround();
        movingGroundVelocity = Vector3.zero;
        movingGroundBody = null;
        conveyorSupport = null;
        RaycastHit tireSupport = default;
        float tirePenetration = 0f;
        if (movementCapsule == null)
        {
            ResolveTireGroundPenetration(out tireSupport, out tirePenetration);
        }
        else if (IsGrounded())
        {
            TrySetMovingGround(capsuleGroundBody, capsuleGroundCollider);
        }

        if (conveyorSupport == null && HasRecentCapsuleGroundContact()
            && TryGetConveyor(capsuleGroundCollider, out ConveyorBelt belt))
        {
            conveyorSupport = belt;
        }

        if (stallGripReleased && (driveInput == 0f || Mathf.Sign(driveInput) != lastDriveForceDirection
            || conveyorSupport != null || (!IsGrounded() && !HasRecentCapsuleGroundContact())))
        {
            RestoreWheelDriveGrip();
        }

        ApplyTurn();
        if (!TryJump())
        {
            if (!TryApplyConveyorMotion(driveInput, tireSupport.collider))
            {
                ApplyForwardMovement(driveInput, tireSupport.normal);
            }

            FollowDownhillGround(tireSupport, Mathf.Max(-tirePenetration, 0f));
        }
        else
        {
            RestoreWheelDriveGrip();
        }
    }

    private void OnDisable()
    {
        respawnRequested = false;
        RestoreWheelDriveGrip();
        ReleaseStoppedGround();
    }

    /// <summary>最後に触れたチェックポイントを、このプレイヤーの復帰先にします。</summary>
    public void RegisterCheckpoint(Transform point)
    {
        if (point != null)
            checkpointRespawnPoint = point;
    }

    private void RespawnAtCheckpoint()
    {
        // 足場への固定を解除してから移動し、直前の衝突・駆動状態を持ち越さない。
        ReleaseStoppedGround();
        RestoreWheelDriveGrip();
        body.position = checkpointRespawnPoint.position;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        bufferedJumpTime = 0f;
        isJumping = false;
        forwardInput = 0f;
        rawForwardInput = 0f;
        relativeMouseForwardInput = 0f;
        turnInput = 0f;
        capsuleGroundCollider = null;
        capsuleGroundBody = null;
        lastCapsuleGroundContactTime = float.NegativeInfinity;
        blockingWallCollider = null;
        lastWallContactFixedTime = float.NegativeInfinity;
        movingGroundBody = null;
        movingGroundVelocity = Vector3.zero;
        conveyorSupport = null;
        stalledDriveTime = 0f;
        lastDriveForceTime = float.NegativeInfinity;
        reverseDownhillSpeedLimit = -1f;
    }

    /// <summary>車体を皿と同じ物理ステップで動かし、停止した相対位置を保ちます。</summary>
    private bool TryFollowStoppedGround(out float platformYaw)
    {
        platformYaw = 0f;
        if (!stoppedGroundBody.gameObject.activeInHierarchy)
        {
            return false;
        }

        Vector3 stoppedPosition = stoppedGroundBody.position + stoppedGroundBody.rotation * stoppedGroundOffset;
        if (!TryGetGroundMotion(stoppedGroundBody, stoppedPosition, out Vector3 supportVelocity, out Quaternion rotationDelta))
        {
            return false;
        }

        movingGroundVelocity = supportVelocity;
        body.MovePosition(stoppedPosition + supportVelocity * Time.fixedDeltaTime);
        Vector3 heading = Quaternion.Euler(0f, headingYaw, 0f) * Vector3.forward;
        Vector3 nextHeading = Vector3.ProjectOnPlane(rotationDelta * heading, Vector3.up);
        platformYaw = Vector3.SignedAngle(heading, nextHeading, Vector3.up);
        if (movementCapsule != null)
        {
            // 固定中はキネマティック同士なので、解除直後に使う接地状態を追従処理から維持する。
            capsuleGroundBody = stoppedGroundBody;
            capsuleGroundCollider = null;
            lastCapsuleGroundContactTime = Time.fixedTime;
        }
        return true;
    }

    /// <summary>自転する床と円軌道を移動する足場から、次の物理更新の移動量を取得します。</summary>
    private static bool TryGetGroundMotion(Rigidbody supportBody, Vector3 point,
        out Vector3 velocity, out Quaternion rotationDelta)
    {
        velocity = Vector3.zero;
        rotationDelta = Quaternion.identity;
        if (supportBody == null || !supportBody.isKinematic)
        {
            return false;
        }

        if (supportBody.TryGetComponent(out CompassOrbit orbit) && orbit.TryGetSupportVelocity(point, out velocity))
        {
            return true;
        }

        SelfRotation selfRotation = supportBody.GetComponentInParent<SelfRotation>();
        return selfRotation != null && selfRotation.TryGetSupportMotion(supportBody, point, out velocity, out rotationDelta);
    }

    /// <summary>固定を解除し、皿の移動速度を引き継いで走行やジャンプに戻ります。</summary>
    private void ReleaseStoppedGround()
    {
        // Unityでは破棄された参照もnullと等しくなるため、固定状態の判定には実参照を使う。
        if (ReferenceEquals(stoppedGroundBody, null))
        {
            return;
        }

        stoppedGroundBody = null;
        if (body != null)
        {
            body.isKinematic = false;
            body.collisionDetectionMode = collisionModeBeforeHold;
            body.linearVelocity = movingGroundVelocity;
        }
    }

    /// <summary>左スティックまたは相対マウス移動を、前後入力として読み取ります。</summary>
    private float ReadForwardInput()
    {
        Vector2 gamepadInput = Gamepad.current != null ? Gamepad.current.leftStick.ReadValue() : Vector2.zero;

        // デッドゾーンと駆動の丸めを通るスティック入力だけを優先する。
        // 中立付近のノイズで、マウスの前後入力を上書きしない。
        float gamepadForward = ApplyForwardInputDeadZone(gamepadInput.y);
        if (QuantizeForwardInput(gamepadForward) != 0f)
        {
            rawForwardInput = Mathf.Clamp(gamepadInput.y, -1f, 1f);
            return gamepadForward;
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
    private void ApplyTurn(float platformYaw = 0f)
    {
        RotateHeading(platformYaw + turnInput * clickTurnSpeed * Time.fixedDeltaTime);
    }

    private void RotateHeading(float yawStep)
    {
        if (yawStep == 0f)
        {
            return;
        }

        // 現在の姿勢にワールドY軸の旋回を加え、シーンで設定した傾きも維持する。
        headingYaw += yawStep;
        Quaternion nextRotation = Quaternion.AngleAxis(yawStep, Vector3.up) * body.rotation;
        if (body.isKinematic)
        {
            body.MoveRotation(nextRotation);
        }
        else
        {
            body.rotation = nextRotation;
        }
    }

    /// <summary>接地中なら、0.05刻みの前後入力に応じた駆動力を加えます。</summary>
    private void ApplyForwardMovement(float quantizedForwardInput, Vector3 groundNormal)
    {
        if (quantizedForwardInput >= 0f || isJumping)
        {
            reverseDownhillSpeedLimit = -1f;
        }

        bool grounded = IsGrounded();
        // 車輪のRayが端から外れても、車体が床に支えられていれば入力で抜け出せる。
        bool hasDriveSupport = grounded || (quantizedForwardInput != 0f && HasRecentCapsuleGroundContact());
        if (isJumping)
        {
            // 上昇中、または空中にいる間は前後駆動を止めて壁登りを防ぐ。
            if (body.linearVelocity.y - movingGroundVelocity.y > 0f || !hasDriveSupport)
            {
                return;
            }

            // 下降して再び地面へ触れた時点で、通常の前後駆動を再開する。
            isJumping = false;
        }

        // 空中では新しい移動速度を与えず、現在の慣性だけを維持する。
        if (!hasDriveSupport)
        {
            return;
        }

        Vector3 headingForward = Quaternion.Euler(0f, headingYaw, 0f) * Vector3.forward;
        if (quantizedForwardInput == 0f)
        {
            ApplyDeadZoneDeceleration();
            return;
        }

        Vector3 velocity = body.linearVelocity;
        Vector3 relativeVelocity = velocity - movingGroundVelocity;
        if (turnInput == 0f && !body.isKinematic)
        {
            // 接地して直進する間は、足場に対する横速度だけを除き、前後速度と上下速度を保つ。
            Vector3 headingRight = Vector3.Cross(Vector3.up, headingForward);
            Vector3 lateralVelocity = Vector3.Project(relativeVelocity, headingRight);
            body.linearVelocity = velocity - lateralVelocity;
        }

        float currentForwardSpeed = Vector3.Dot(relativeVelocity, headingForward);
        if (IsStoppedAgainstWall(headingForward, quantizedForwardInput) && !TryStepOver())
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
            reverseDownhillSpeedLimit = -1f;
            ApplyDriveForce(headingForward, quantizedForwardInput, currentForwardSpeed, targetForwardSpeed);
            return;
        }

        if (inputRequestsLowerSameDirectionSpeed)
        {
            // 同方向のままInputを戻したときは、速度の向きと反対へ一定の減速力を加える。
            if (reverseDownhillSpeedLimit >= 0f)
            {
                reverseDownhillSpeedLimit = Mathf.Min(reverseDownhillSpeedLimit, -targetForwardSpeed);
            }

            body.AddForce(headingForward * (-Mathf.Sign(currentForwardSpeed) * inputReductionDecelerationForce), ForceMode.Force);
            return;
        }

        if (quantizedForwardInput < 0f && reverseDownhillAcceleration > 0f
            && (reverseDownhillSpeedLimit >= 0f || Vector3.Dot(-headingForward, groundNormal) > 0.03f))
        {
            // 下り坂で重力や床との接触によって増えた後退速度も、次の駆動更新で制限する。
            float reverseSpeed = -currentForwardSpeed;
            float input = -quantizedForwardInput;
            float acceleration = reverseDownhillAcceleration * input;
            if (reverseDownhillSpeedLimit < 0f)
            {
                // 発進直後の速度の立ち上がりを、前進時の実測に合わせる。
                reverseDownhillSpeedLimit = reverseSpeed + acceleration * 0.25f;
            }

            reverseDownhillSpeedLimit = Mathf.Min(-targetForwardSpeed,
                reverseDownhillSpeedLimit + acceleration * Time.fixedDeltaTime);
            float driveStep = maxDriveForce * input / body.mass * Time.fixedDeltaTime;
            float nextSpeed = Mathf.Min(reverseDownhillSpeedLimit, reverseSpeed + driveStep);
            body.linearVelocity += headingForward * (reverseSpeed - nextSpeed);
            return;
        }

        bool isAtRequestedSpeed = Mathf.Sign(quantizedForwardInput) == Mathf.Sign(currentForwardSpeed)
            && Mathf.Abs(currentForwardSpeed) >= Mathf.Abs(targetForwardSpeed);
        if (!isAtRequestedSpeed)
        {
            // 0.05ごとに変化するInputを、前後へ加える駆動力へ変換する。
            ApplyDriveForce(headingForward, quantizedForwardInput, currentForwardSpeed, targetForwardSpeed);
        }
    }

    /// <summary>接地中の駆動で動けない場合だけ、入力に応じた速度まで発進を補助します。</summary>
    private void ApplyDriveForce(Vector3 heading, float input, float currentSpeed, float targetSpeed)
    {
        float direction = Mathf.Sign(input);
        float dt = Time.fixedDeltaTime;
        if (Time.fixedTime - lastDriveForceTime > dt * 1.5f || direction != lastDriveForceDirection)
            stalledDriveTime = 0f;

        lastDriveForceTime = Time.fixedTime;
        lastDriveForceDirection = direction;
        float assistSpeed = Mathf.Abs(targetSpeed);
        float speedAlongInput = currentSpeed * direction;
        if (Mathf.Abs(currentSpeed) < WallBlockSpeedThreshold)
        {
            stalledDriveTime += dt;
        }
        else if (stalledDriveTime < StallAssistDelay)
        {
            stalledDriveTime = 0f;
        }

        Vector3 driveDirection = heading * direction;
        if (!stallGripReleased && stalledDriveTime >= StallAssistDelay && speedAlongInput < assistSpeed)
        {
            // 位置を移さず、既存の駆動力相当の増分で水平速度だけを補う。
            float step = Mathf.Abs(input) * maxDriveForce / body.mass * dt;
            float nextSpeed = Mathf.MoveTowards(speedAlongInput, assistSpeed, step);
            if (IsStallAssistPathClear(driveDirection, nextSpeed))
            {
                ReleaseWheelDriveGrip();
                body.linearVelocity += driveDirection * (nextSpeed - speedAlongInput);
                return;
            }
        }

        body.AddForce(heading * (input * maxDriveForce), ForceMode.Force);
    }

    private void ReleaseWheelDriveGrip()
    {
        if (stallDriveWheels == null)
        {
            stallDriveWheels = GetComponentsInChildren<WheelCollider>();
            originalWheelDriveGrip = new float[stallDriveWheels.Length];
        }

        for (int i = 0; i < stallDriveWheels.Length; i++)
        {
            WheelCollider wheel = stallDriveWheels[i];
            if (wheel == null) continue;
            WheelFrictionCurve grip = wheel.forwardFriction;
            originalWheelDriveGrip[i] = grip.stiffness;
            // 通常の駆動で動けなかった場合だけ、車体を止める前後摩擦を一時的に解除する。
            grip.stiffness = 0f;
            wheel.forwardFriction = grip;
        }

        stallGripReleased = true;
    }

    private void RestoreWheelDriveGrip()
    {
        if (!stallGripReleased) return;
        for (int i = 0; i < stallDriveWheels.Length; i++)
        {
            WheelCollider wheel = stallDriveWheels[i];
            if (wheel == null) continue;
            WheelFrictionCurve grip = wheel.forwardFriction;
            grip.stiffness = originalWheelDriveGrip[i];
            wheel.forwardFriction = grip;
        }

        stallGripReleased = false;
    }

    private bool IsStallAssistPathClear(Vector3 direction, float nextSpeed)
    {
        float distance = Mathf.Max(StallAssistClearance, nextSpeed * Time.fixedDeltaTime);
        foreach (RaycastHit hit in body.SweepTestAll(direction, distance, QueryTriggerInteraction.Ignore))
        {
            // 床の上向きの法線は許容し、進行方向を塞ぐ面には発進補助を掛けない。
            if (hit.normal.y < 0.5f && Vector3.Dot(hit.normal, direction) < -0.35f)
                return false;
        }

        return true;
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
        Vector3 groundHorizontalVelocity = new(movingGroundVelocity.x, 0f, movingGroundVelocity.z);
        float decelerationStep = deadZoneDeceleration * Time.fixedDeltaTime;
        if (movingGroundBody != null && !body.isKinematic
            && (horizontalVelocity - groundHorizontalVelocity).sqrMagnitude <= decelerationStep * decelerationStep)
        {
            stoppedGroundBody = movingGroundBody;
            stoppedGroundOffset = Quaternion.Inverse(stoppedGroundBody.rotation)
                * (body.position - stoppedGroundBody.position);
            collisionModeBeforeHold = body.collisionDetectionMode;
            // キネマティック中も衝突判定を有効にし、接触で車体が押し流されるのを防ぐ。
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.isKinematic = true;
            if (TryFollowStoppedGround(out float platformYaw))
            {
                RotateHeading(platformYaw);
                return;
            }

            ReleaseStoppedGround();
        }

        Vector3 nextHorizontalVelocity = Vector3.MoveTowards(horizontalVelocity, groundHorizontalVelocity, decelerationStep);
        body.linearVelocity = nextHorizontalVelocity + Vector3.up * body.linearVelocity.y;
    }

    /// <summary>タイヤの沈みを補正し、回転足場に乗っている間は接地点の速度に合わせます。</summary>
    private void ResolveTireGroundPenetration(out RaycastHit support, out float largestPenetration)
    {
        largestPenetration = float.NegativeInfinity;
        float bestBeltContact = -0.03f;
        support = default;
        foreach (TireController tire in tires)
        {
            if (!tire.TryGetGroundSupport(out RaycastHit hit, out float penetration))
            {
                continue;
            }

            if (penetration > largestPenetration)
            {
                largestPenetration = penetration;
                support = hit;
            }

            // 高さを支えるタイヤとは別に、ベルトに接地したタイヤを記録する。
            if (penetration >= bestBeltContact && TryGetConveyor(hit.collider, out ConveyorBelt belt))
            {
                conveyorSupport = belt;
                bestBeltContact = penetration;
            }
        }

        // 足場へ着地するまでは通常の落下を続け、上昇中はジャンプの速度を優先する。
        if (largestPenetration >= -0.03f && TrySetMovingGround(support.rigidbody, support.collider))
        {
            if (movingGroundBody == null)
            {
                return;
            }

            // 高さの誤差は速度で戻し、毎ステップの位置の押し戻しによる震えを避ける。
            float correctionSpeed = Mathf.Clamp(largestPenetration * 15f, -0.5f, 0.5f);
            Vector3 velocity = body.linearVelocity;
            velocity.y = movingGroundVelocity.y + correctionSpeed;
            body.linearVelocity = velocity;
            return;
        }

        if (isJumping || body.linearVelocity.y > 0f || largestPenetration <= TirePenetrationTolerance)
        {
            return;
        }

        body.position += Vector3.up * largestPenetration;
        if (body.linearVelocity.y < 0f)
        {
            body.linearVelocity = new Vector3(body.linearVelocity.x, 0f, body.linearVelocity.z);
        }
    }

    private bool TrySetMovingGround(Rigidbody supportBody, Collider supportCollider)
    {
        if (TryGetConveyor(supportCollider, out ConveyorBelt belt))
        {
            conveyorSupport = belt;
            return true;
        }

        if (!TryGetGroundMotion(supportBody, body.position, out movingGroundVelocity, out _))
        {
            return false;
        }

        if (!isJumping || body.linearVelocity.y <= movingGroundVelocity.y)
        {
            movingGroundBody = supportBody;
        }
        return true;
    }

    private static bool TryGetConveyor(Collider supportCollider, out ConveyorBelt belt)
    {
        belt = null;
        return supportCollider != null && supportCollider.TryGetComponent(out belt) && belt.isActiveAndEnabled;
    }

    private bool TryApplyConveyorMotion(float driveInput, Collider tireGround)
    {
        if (conveyorSupport == null || conveyorSupport.CarryAcceleration <= 0f || movingGroundBody != null
            || (!IsGrounded() && !HasRecentCapsuleGroundContact())
            || (isJumping && body.linearVelocity.y > 0f))
        {
            return false;
        }

        Vector3 beltAxis = Vector3.ProjectOnPlane(conveyorSupport.transform.forward, Vector3.up).normalized;
        if (beltAxis == Vector3.zero) return false;

        isJumping = false;
        reverseDownhillSpeedLimit = -1f;
        Vector3 heading = Quaternion.Euler(0f, headingYaw, 0f) * Vector3.forward;
        Vector3 requestedVelocity = heading * (driveInput * maxForwardSpeed);
        float requestedAlong = Vector3.Dot(requestedVelocity, beltAxis);
        float beltSpeed = Vector3.Dot(conveyorSupport.SurfaceVelocity, beltAxis);

        // 入力なしならベルト速度。操作中はベルト方向だけを入力側の速度と補間する。
        float targetAlong = Mathf.Lerp(beltSpeed, requestedAlong, 0.5f * Mathf.Abs(driveInput));
        Vector3 targetVelocity = requestedVelocity + beltAxis * (targetAlong - requestedAlong);
        targetVelocity = Vector3.ClampMagnitude(targetVelocity, Mathf.Max(requestedVelocity.magnitude, Mathf.Abs(beltSpeed)));
        if (targetVelocity.sqrMagnitude > 0.0001f
            && IsStoppedAgainstWall(targetVelocity.normalized, 1f) && !TryStepOver())
        {
            Vector3 wallNormal = Vector3.ProjectOnPlane(blockingWallNormal, Vector3.up).normalized;
            targetVelocity = Vector3.ProjectOnPlane(targetVelocity, wallNormal);
        }

        Vector3 velocity = body.linearVelocity;
        Vector3 horizontalVelocity = Vector3.ProjectOnPlane(velocity, Vector3.up);
        float along = Vector3.Dot(horizontalVelocity, beltAxis);
        targetAlong = Vector3.Dot(targetVelocity, beltAxis);
        float dt = Time.fixedDeltaTime;
        float response = 1f - Mathf.Exp(-ConveyorSpeedResponse * dt);
        float alongStep = Mathf.Max(conveyorSupport.CarryAcceleration * dt, Mathf.Abs(targetAlong - along) * response);
        float nextAlong = Mathf.MoveTowards(along, targetAlong, alongStep);
        float crossAcceleration = driveInput == 0f ? deadZoneDeceleration : maxDriveForce * Mathf.Abs(driveInput) / body.mass;
        Vector3 nextCross = Vector3.MoveTowards(horizontalVelocity - beltAxis * along,
            targetVelocity - beltAxis * targetAlong, crossAcceleration * dt);
        Vector3 nextHorizontal = nextCross + beltAxis * nextAlong;
        float verticalSpeed = velocity.y;
        // 傾いたベルトが車体を支えている間だけ、上り方向の速度をベルト面に沿わせる。
        bool beltSupportsBody = tireGround != null ? tireGround.transform == conveyorSupport.transform
            : HasRecentCapsuleGroundContact() && capsuleGroundCollider != null
                && capsuleGroundCollider.transform == conveyorSupport.transform;
        bool movingIntoWall = blockingWallCollider != null
            && Time.fixedTime - lastWallContactFixedTime <= Time.fixedDeltaTime * 1.5f
            && Vector3.Dot(nextHorizontal, blockingWallNormal) < -0.05f;
        Vector3 beltNormal = conveyorSupport.transform.up;
        if (beltSupportsBody && !movingIntoWall && beltNormal.y > 0.5f)
        {
            float uphillSpeed = -Vector3.Dot(beltNormal, nextHorizontal) / beltNormal.y;
            if (uphillSpeed > 0f) verticalSpeed = Mathf.Max(verticalSpeed, uphillSpeed);
        }

        body.linearVelocity = nextHorizontal + Vector3.up * verticalSpeed;
        return true;
    }

    /// <summary>下り方向へ走行しているときだけ、近くの路面の傾きに上下速度を合わせます。</summary>
    private void FollowDownhillGround(RaycastHit tireSupport, float tireGroundGap)
    {
        if (isJumping || body.isKinematic || movingGroundBody != null)
        {
            return;
        }

        Vector3 velocity = body.linearVelocity;
        Vector3 horizontalVelocity = new(velocity.x, 0f, velocity.z);
        if (horizontalVelocity.sqrMagnitude < 0.25f)
        {
            return;
        }

        Vector3 normal;
        float gap;
        if (movementCapsule != null)
        {
            // 直近まで接地していた場合だけ、カプセルのすぐ下に続く路面を探す。
            if (!IsGrounded()
                || !body.SweepTest(Vector3.down, out RaycastHit hit, DownhillGroundGap, QueryTriggerInteraction.Ignore)
                || hit.normal.y < Mathf.Cos(maxCapsuleGroundAngle * Mathf.Deg2Rad))
            {
                return;
            }

            normal = hit.normal;
            gap = hit.distance;
        }
        else
        {
            if (tireSupport.collider == null || tireGroundGap > DownhillGroundGap)
            {
                return;
            }

            normal = tireSupport.normal;
            gap = tireGroundGap;
        }

        // 路面に沿う上下速度を求め、平地・上り坂・路面を横切る走行では補助しない。
        float slopeVerticalSpeed = -Vector3.Dot(normal, horizontalVelocity) / normal.y;
        if (slopeVerticalSpeed >= -0.05f)
        {
            return;
        }

        float gapCorrectionSpeed = Mathf.Min(gap / Time.fixedDeltaTime, MaxDownhillGapCorrectionSpeed);
        float targetVerticalSpeed = slopeVerticalSpeed - gapCorrectionSpeed;
        if (velocity.y > targetVerticalSpeed)
        {
            velocity.y = targetVerticalSpeed;
            body.linearVelocity = velocity;
        }
    }

    /// <summary>停止状態で前方または後方の壁を押している場合にtrueを返します。</summary>
    private bool IsStoppedAgainstWall(Vector3 headingForward, float input)
    {
        if (blockingWallCollider == null || Time.fixedTime - lastWallContactFixedTime > Time.fixedDeltaTime * 1.5f)
        {
            return false;
        }

        Vector3 relativeVelocity = body.linearVelocity - movingGroundVelocity;
        Vector3 horizontalVelocity = new(relativeVelocity.x, 0f, relativeVelocity.z);
        if (horizontalVelocity.magnitude > WallBlockSpeedThreshold)
        {
            return false;
        }

        Vector3 driveDirection = headingForward * Mathf.Sign(input);
        Vector3 outward = Vector3.ProjectOnPlane(blockingWallNormal, Vector3.up).normalized;
        if (Vector3.Dot(driveDirection, -outward) <= 0.5f
            || !TryGetStepGroundHeight(out float groundHeight))
        {
            return false;
        }

        // 床の継ぎ目にも横向きの接触が出る。路面より上に側面が実在するときだけ駆動を止める。
        Vector3 probeOrigin = blockingWallPoint + outward * StepProbeInset;
        probeOrigin.y = Mathf.Max(blockingWallPoint.y, groundHeight + StepClearance);
        return blockingWallCollider.Raycast(new Ray(probeOrigin, -outward), out RaycastHit side, StepProbeInset * 2f)
            && Mathf.Abs(side.normal.y) <= WallContactMaxUpDot;
    }

    /// <summary>進行を妨げた低い段差に乗れる上面があり、上方に空間があれば本体を持ち上げます。</summary>
    private bool TryStepOver()
    {
        if (maxStepHeight <= 0f || blockingWallCollider == null || !TryGetStepGroundHeight(out float groundHeight))
        {
            return false;
        }

        Vector3 inward = -Vector3.ProjectOnPlane(blockingWallNormal, Vector3.up).normalized;
        Vector3 probeOrigin = blockingWallPoint + inward * StepProbeInset;
        probeOrigin.y = groundHeight + maxStepHeight + StepClearance;
        float minGroundUpDot = Mathf.Cos(maxCapsuleGroundAngle * Mathf.Deg2Rad);
        if (!blockingWallCollider.Raycast(new Ray(probeOrigin, Vector3.down),
                out RaycastHit top, maxStepHeight + StepClearance)
            || Vector3.Dot(top.normal, Vector3.up) < minGroundUpDot)
        {
            return false;
        }

        float stepHeight = top.point.y - groundHeight;
        if (stepHeight <= StepClearance || stepHeight > maxStepHeight)
        {
            return false;
        }

        float lift = stepHeight + StepClearance;
        if (body.SweepTest(Vector3.up, out _, lift, QueryTriggerInteraction.Ignore))
        {
            return false;
        }

        // 横方向は通常の駆動と衝突判定に任せ、小さな段差の高さだけを補正する。
        body.position += Vector3.up * lift;
        return true;
    }

    /// <summary>カプセルの接触点、またはタイヤの真下にある床面の高さを返します。</summary>
    private bool TryGetStepGroundHeight(out float groundHeight)
    {
        if (movementCapsule != null)
        {
            groundHeight = capsuleGroundHeight;
            return IsGrounded();
        }

        groundHeight = float.NegativeInfinity;
        foreach (TireController tire in tires)
        {
            if (tire.TryGetGroundHeight(out float tireGroundHeight))
            {
                groundHeight = Mathf.Max(groundHeight, tireGroundHeight);
            }
        }

        if (float.IsNegativeInfinity(groundHeight) && HasRecentCapsuleGroundContact())
        {
            groundHeight = capsuleGroundHeight;
        }

        return !float.IsNegativeInfinity(groundHeight);
    }

    private void OnCollisionEnter(Collision collision) => RecordContacts(collision);

    private void OnCollisionStay(Collision collision) => RecordContacts(collision);

    /// <summary>カプセルの床接触と、駆動を妨げる壁面を記録します。</summary>
    private void RecordContacts(Collision collision)
    {
        float minGroundUpDot = Mathf.Cos(maxCapsuleGroundAngle * Mathf.Deg2Rad);
        bool recordedWall = false;
        for (int i = 0; i < collision.contactCount; i++)
        {
            ContactPoint contact = collision.GetContact(i);
            float upDot = Vector3.Dot(contact.normal, Vector3.up);
            // 車輪のRayが外れても、車体側の底面を支える床接触を復帰用に記録する。
            Collider ownCollider = contact.thisCollider;
            bool canSupportBody = ownCollider is CapsuleCollider
                || (movementCapsule == null && ownCollider is BoxCollider && contact.separation <= 0.01f);
            if (upDot >= minGroundUpDot
                && canSupportBody && ownCollider.attachedRigidbody == body)
            {
                if (lastCapsuleGroundContactTime != Time.fixedTime || contact.point.y >= capsuleGroundHeight)
                {
                    capsuleGroundHeight = contact.point.y;
                    capsuleGroundCollider = contact.otherCollider;
                    capsuleGroundBody = capsuleGroundCollider.attachedRigidbody;
                }
                lastCapsuleGroundContactTime = Time.fixedTime;
            }

            if (!recordedWall && Mathf.Abs(upDot) <= WallContactMaxUpDot)
            {
                blockingWallNormal = contact.normal;
                blockingWallPoint = contact.point;
                blockingWallCollider = contact.otherCollider;
                lastWallContactFixedTime = Time.fixedTime;
                recordedWall = true;
            }
        }
    }

    /// <summary>接地中かつ、バッファ中のジャンプ入力があるときだけジャンプします。</summary>
    private bool TryJump()
    {
        if (isJumping || !IsGrounded() || bufferedJumpTime <= 0f)
        {
            return false;
        }

        bufferedJumpTime = 0f;
        isJumping = true;
        // ジャンプ前の水平速度を維持し、走行中の慣性を空中へ引き継ぐ。
        body.AddForce(Vector3.up * jumpImpulse, ForceMode.Impulse);
        return true;
    }

    /// <summary>カプセルが指定されていれば直前の物理ステップの床接触、その他はタイヤの接地を使います。</summary>
    private bool IsGrounded()
    {
        if (movementCapsule != null)
        {
            return HasRecentCapsuleGroundContact();
        }

        foreach (TireController tire in tires)
        {
            if (tire.IsGrounded)
            {
                return true;
            }
        }

        return false;
    }

    private bool HasRecentCapsuleGroundContact() =>
        Time.fixedTime - lastCapsuleGroundContactTime <= Time.fixedDeltaTime * 1.5f;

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

    /// <summary>未設定のvisualRootの代わりに、Colliderを含まない直下の表示モデルを記録します。</summary>
    private void CacheAutomaticVisualRoots()
    {
        int visualRootCount = 0;
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child.GetComponentInChildren<Collider>(true) == null)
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
            if (child.GetComponentInChildren<Collider>(true) != null)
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

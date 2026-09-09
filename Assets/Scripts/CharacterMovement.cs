using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Brotato 風格角色移動控制器
/// 需要在 Inspector 中為 Character GameObject 加入 Rigidbody2D
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(SpriteRenderer))]
public class CharacterMovement : MonoBehaviour
{
    [Header("移動設定")]
    [Tooltip("角色基本移動速度")]
    [SerializeField] private float moveSpeed = 5f;

    [Tooltip("加速平滑係數（越小越滑順、越大越靈敏）")]
    [SerializeField] private float acceleration = 10f;

    [Tooltip("減速平滑係數（停止時的摩擦感）")]
    [SerializeField] private float deceleration = 15f;

    [Header("衝刺設定")]
    [Tooltip("是否啟用衝刺功能")]
    [SerializeField] private bool enableDash = true;

    [Tooltip("衝刺速度倍率")]
    [SerializeField] private float dashSpeedMultiplier = 3f;

    [Tooltip("衝刺持續時間（秒）")]
    [SerializeField] private float dashDuration = 0.15f;

    [Tooltip("衝刺冷卻時間（秒）")]
    [SerializeField] private float dashCooldown = 1f;

    [Header("精靈翻轉")]
    [Tooltip("是否根據移動方向翻轉精靈")]
    [SerializeField] private bool flipSpriteOnMove = true;

    // ── 元件參考 ────────────────────────────────────────────
    private Rigidbody2D _rb;
    private SpriteRenderer _spriteRenderer;

    // ── 輸入狀態 ────────────────────────────────────────────
    private Vector2 _inputDirection;
    private Vector2 _currentVelocity;

    // ── 衝刺狀態 ────────────────────────────────────────────
    private bool _isDashing;
    private float _dashTimer;
    private float _dashCooldownTimer;
    private Vector2 _dashDirection;

    // ── Input System Actions ─────────────────────────────────
    private InputAction _moveAction;
    private InputAction _dashAction;

    // ── 唯讀屬性（供其他腳本查詢） ──────────────────────────
    public Vector2 MoveDirection => _inputDirection;
    public bool IsDashing => _isDashing;
    public float CurrentSpeed => _currentVelocity.magnitude;

    // ────────────────────────────────────────────────────────
    #region Unity 生命週期

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _spriteRenderer = GetComponent<SpriteRenderer>();

        SetupRigidbody();
        SetupInputActions();
    }

    private void OnEnable()
    {
        _moveAction.Enable();
        _dashAction.Enable();
    }

    private void OnDisable()
    {
        _moveAction.Disable();
        _dashAction.Disable();
    }

    private void Update()
    {
        ReadInput();
        UpdateDashCooldown();
    }

    private void FixedUpdate()
    {
        if (_isDashing)
        {
            HandleDashMovement();
        }
        else
        {
            HandleNormalMovement();
        }

        UpdateSpriteFlip();
    }

    #endregion

    // ────────────────────────────────────────────────────────
    #region 初始化

    /// <summary>
    /// 設定 Rigidbody2D 為 Top-Down 2D 適合的參數
    /// </summary>
    private void SetupRigidbody()
    {
        _rb.gravityScale = 0f;          // 俯視角不需要重力
        _rb.linearDamping = 0f;                 // 手動處理摩擦
        _rb.angularDamping = 0f;
        _rb.constraints = RigidbodyConstraints2D.FreezeRotation; // 禁止旋轉
        _rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
    }

    /// <summary>
    /// 使用 Input System 建立移動與衝刺的 InputAction
    /// 支援鍵盤 WASD / 方向鍵 與 手把搖桿
    /// </summary>
    private void SetupInputActions()
    {
        // 移動：WASD、方向鍵、手把左搖桿
        _moveAction = new InputAction("Move", InputActionType.Value, binding: "<Gamepad>/leftStick");
        _moveAction.AddCompositeBinding("2DVector")
            .With("Up",    "<Keyboard>/w")
            .With("Down",  "<Keyboard>/s")
            .With("Left",  "<Keyboard>/a")
            .With("Right", "<Keyboard>/d");
        _moveAction.AddCompositeBinding("2DVector")
            .With("Up",    "<Keyboard>/upArrow")
            .With("Down",  "<Keyboard>/downArrow")
            .With("Left",  "<Keyboard>/leftArrow")
            .With("Right", "<Keyboard>/rightArrow");

        // 衝刺：Shift 鍵 / 手把 South 鍵（PS: ×, Xbox: A）
        _dashAction = new InputAction("Dash", InputActionType.Button);
        _dashAction.AddBinding("<Keyboard>/leftShift");
        _dashAction.AddBinding("<Keyboard>/rightShift");
        _dashAction.AddBinding("<Gamepad>/buttonSouth");

        // 監聽衝刺按下事件
        _dashAction.performed += _ => TryDash();
    }

    #endregion

    // ────────────────────────────────────────────────────────
    #region 輸入處理

    private void ReadInput()
    {
        _inputDirection = _moveAction.ReadValue<Vector2>();

        // 正規化（避免斜向比直向快）
        if (_inputDirection.magnitude > 1f)
            _inputDirection.Normalize();
    }

    #endregion

    // ────────────────────────────────────────────────────────
    #region 一般移動

    private void HandleNormalMovement()
    {
        Vector2 targetVelocity = _inputDirection * moveSpeed;

        // 根據是否有輸入選擇加速或減速係數
        float lerpFactor = (_inputDirection.sqrMagnitude > 0.01f)
            ? acceleration
            : deceleration;

        _currentVelocity = Vector2.Lerp(
            _currentVelocity,
            targetVelocity,
            lerpFactor * Time.fixedDeltaTime
        );

        _rb.linearVelocity = _currentVelocity;
    }

    #endregion

    // ────────────────────────────────────────────────────────
    #region 衝刺

    private void TryDash()
    {
        if (!enableDash) return;
        if (_isDashing) return;
        if (_dashCooldownTimer > 0f) return;

        // 衝刺方向：優先用目前輸入方向，否則用面向方向
        _dashDirection = (_inputDirection.sqrMagnitude > 0.01f)
            ? _inputDirection.normalized
            : (_spriteRenderer.flipX ? Vector2.left : Vector2.right);

        _isDashing = true;
        _dashTimer = dashDuration;
        _dashCooldownTimer = dashCooldown;
    }

    private void HandleDashMovement()
    {
        _dashTimer -= Time.fixedDeltaTime;

        if (_dashTimer <= 0f)
        {
            _isDashing = false;
            _currentVelocity = _dashDirection * moveSpeed; // 衝刺結束接回正常速度
        }
        else
        {
            _rb.linearVelocity = _dashDirection * moveSpeed * dashSpeedMultiplier;
        }
    }

    private void UpdateDashCooldown()
    {
        if (_dashCooldownTimer > 0f)
            _dashCooldownTimer -= Time.deltaTime;
    }

    /// <summary>
    /// 衝刺冷卻剩餘時間（0 ~ 1 的比例，供 UI 使用）
    /// </summary>
    public float DashCooldownRatio =>
        dashCooldown > 0f ? Mathf.Clamp01(_dashCooldownTimer / dashCooldown) : 0f;

    #endregion

    // ────────────────────────────────────────────────────────
    #region 精靈翻轉

    private void UpdateSpriteFlip()
    {
        if (!flipSpriteOnMove) return;

        // 只在水平方向有明顯移動時才翻轉
        if (Mathf.Abs(_currentVelocity.x) > 0.1f)
        {
            _spriteRenderer.flipX = _currentVelocity.x < 0f;
        }
    }

    #endregion

    // ────────────────────────────────────────────────────────
    #region 公開方法（供外部腳本呼叫）

    /// <summary>
    /// 強制設定移動速度（例如：受到 debuff 減速時使用）
    /// </summary>
    public void SetMoveSpeed(float newSpeed)
    {
        moveSpeed = Mathf.Max(0f, newSpeed);
    }

    /// <summary>
    /// 瞬間施加一個衝擊力（例如：被敵人擊退）
    /// </summary>
    public void ApplyKnockback(Vector2 direction, float force)
    {
        _isDashing = false;
        _currentVelocity = direction.normalized * force;
        _rb.linearVelocity = _currentVelocity;
    }

    #endregion
}

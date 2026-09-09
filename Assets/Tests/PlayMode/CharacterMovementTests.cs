using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// CharacterMovement Play Mode 單元測試
/// 使用 UnityTest (Coroutine) 進行需要物理幀的測試
/// 使用反射 (Reflection) 存取私有欄位進行白箱測試
/// </summary>
public class CharacterMovementTests
{
    // ── 測試共用物件 ─────────────────────────────────────────
    private GameObject       _characterGO;
    private CharacterMovement _movement;
    private Rigidbody2D      _rb;
    private SpriteRenderer   _sr;

    // ── 反射 Helper ──────────────────────────────────────────
    private static void SetPrivateField(object target, string fieldName, object value)
    {
        var field = typeof(CharacterMovement)
            .GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(field, $"找不到私有欄位：{fieldName}");
        field.SetValue(target, value);
    }

    private static T GetPrivateField<T>(object target, string fieldName)
    {
        var field = typeof(CharacterMovement)
            .GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(field, $"找不到私有欄位：{fieldName}");
        return (T)field.GetValue(target);
    }

    // ────────────────────────────────────────────────────────
    #region 測試環境 SetUp / TearDown

    [SetUp]
    public void SetUp()
    {
        // 每個測試前建立乾淨的 Character GameObject
        _characterGO = new GameObject("TestCharacter");
        _sr           = _characterGO.AddComponent<SpriteRenderer>();
        _movement     = _characterGO.AddComponent<CharacterMovement>();
        _rb           = _characterGO.GetComponent<Rigidbody2D>(); // RequireComponent 自動加入
    }

    [TearDown]
    public void TearDown()
    {
        // 每個測試後銷毀物件，避免互相干擾
        Object.DestroyImmediate(_characterGO);
    }

    #endregion

    // ────────────────────────────────────────────────────────
    #region 測試 1：Rigidbody2D 初始化設定

    [UnityTest]
    [Description("Awake 後 Rigidbody2D 應設為俯視角模式（無重力、禁止旋轉）")]
    public IEnumerator Test01_Rigidbody2D_IsConfiguredForTopDown()
    {
        yield return null; // 等待 Awake 執行完畢

        Assert.IsNotNull(_rb,                                   "應自動加入 Rigidbody2D");
        Assert.AreEqual(0f,                    _rb.gravityScale, "重力應為 0（俯視角）");
        Assert.AreEqual(RigidbodyConstraints2D.FreezeRotation,
                                               _rb.constraints,  "應凍結旋轉");
        Assert.AreEqual(CollisionDetectionMode2D.Continuous,
                                               _rb.collisionDetectionMode, "應為連續碰撞偵測");
    }

    #endregion

    // ────────────────────────────────────────────────────────
    #region 測試 2：初始狀態

    [UnityTest]
    [Description("剛加入腳本時，角色應靜止、不在衝刺中")]
    public IEnumerator Test02_InitialState_IsIdle()
    {
        yield return null;

        Assert.IsFalse(_movement.IsDashing,                     "初始不應在衝刺");
        Assert.AreEqual(0f, _movement.CurrentSpeed,   0.01f,    "初始速度應為 0");
        Assert.AreEqual(Vector2.zero, _movement.MoveDirection,  "初始輸入方向應為零向量");
        Assert.AreEqual(0f, _movement.DashCooldownRatio, 0.001f,"衝刺冷卻比例初始應為 0");
    }

    #endregion

    // ────────────────────────────────────────────────────────
    #region 測試 3：SetMoveSpeed — 負值應被截斷為 0

    [UnityTest]
    [Description("SetMoveSpeed 傳入負值，速度應被截斷為 0")]
    public IEnumerator Test03_SetMoveSpeed_NegativeValue_ClampsToZero()
    {
        yield return null;

        _movement.SetMoveSpeed(-10f);

        // 設定輸入方向讓移動更新
        SetPrivateField(_movement, "_inputDirection", Vector2.right);

        // 等待數個物理幀
        for (int i = 0; i < 10; i++)
            yield return new WaitForFixedUpdate();

        // 速度應極小（moveSpeed = 0 => 目標速度 = 0）
        Assert.AreEqual(0f, _rb.linearVelocity.magnitude, 0.1f, "速度截斷為 0 後，角色不應移動");
    }

    #endregion

    // ────────────────────────────────────────────────────────
    #region 測試 4：有輸入時角色向右移動

    [UnityTest]
    [Description("輸入向右時，數個物理幀後角色速度應為正 X")]
    public IEnumerator Test04_Movement_InputRight_VelocityPositiveX()
    {
        yield return null;

        SetPrivateField(_movement, "_inputDirection", Vector2.right);

        for (int i = 0; i < 15; i++)
            yield return new WaitForFixedUpdate();

        Assert.Greater(_rb.linearVelocity.x, 0.5f, "向右輸入後 X 速度應為正值");
        Assert.AreEqual(0f, _rb.linearVelocity.y, 0.1f, "向右移動時 Y 速度應接近 0");
    }

    #endregion

    // ────────────────────────────────────────────────────────
    #region 測試 5：無輸入時速度衰減至接近 0

    [UnityTest]
    [Description("移除輸入後，減速應讓速度趨近於 0")]
    public IEnumerator Test05_Movement_NoInput_VelocityDecaysToZero()
    {
        yield return null;

        // 先給予速度
        SetPrivateField(_movement, "_inputDirection",  Vector2.right);
        SetPrivateField(_movement, "_currentVelocity", new Vector2(5f, 0f));
        _rb.linearVelocity = new Vector2(5f, 0f);

        // 移除輸入
        SetPrivateField(_movement, "_inputDirection", Vector2.zero);

        // 等待足夠幀數讓減速生效
        for (int i = 0; i < 40; i++)
            yield return new WaitForFixedUpdate();

        Assert.Less(_rb.linearVelocity.magnitude, 0.2f, "無輸入後速度應衰減至接近 0");
    }

    #endregion

    // ────────────────────────────────────────────────────────
    #region 測試 6：斜向移動速度不超過 moveSpeed

    [UnityTest]
    [Description("斜向輸入（左上）正規化後，最終速度不應超過 moveSpeed")]
    public IEnumerator Test06_Movement_DiagonalInput_SpeedClamped()
    {
        yield return null;

        _movement.SetMoveSpeed(5f);
        SetPrivateField(_movement, "_inputDirection", new Vector2(1f, 1f).normalized);

        for (int i = 0; i < 20; i++)
            yield return new WaitForFixedUpdate();

        Assert.LessOrEqual(_rb.linearVelocity.magnitude, 5f + 0.1f, "斜向速度不應超過 moveSpeed");
    }

    #endregion

    // ────────────────────────────────────────────────────────
    #region 測試 7：ApplyKnockback 正確施加速度並取消衝刺

    [UnityTest]
    [Description("ApplyKnockback 後速度應符合 direction × force，且停止衝刺狀態")]
    public IEnumerator Test07_ApplyKnockback_SetsVelocityAndCancelsDash()
    {
        yield return null;

        // 模擬正在衝刺
        SetPrivateField(_movement, "_isDashing", true);

        _movement.ApplyKnockback(Vector2.right, 8f);

        yield return new WaitForFixedUpdate();

        Assert.IsFalse(_movement.IsDashing,                   "ApplyKnockback 應取消衝刺");
        Assert.AreEqual(8f, _rb.linearVelocity.x,   0.1f,    "X 速度應等於 knockback force");
        Assert.AreEqual(0f, _rb.linearVelocity.y,   0.1f,    "Y 速度應為 0");
    }

    #endregion

    // ────────────────────────────────────────────────────────
    #region 測試 8：ApplyKnockback 零力道不移動

    [UnityTest]
    [Description("ApplyKnockback force = 0 時，角色不應產生速度")]
    public IEnumerator Test08_ApplyKnockback_ZeroForce_NoVelocity()
    {
        yield return null;

        _movement.ApplyKnockback(Vector2.up, 0f);

        yield return new WaitForFixedUpdate();

        Assert.AreEqual(0f, _rb.linearVelocity.magnitude, 0.01f, "零力道擊退後速度應為 0");
    }

    #endregion

    // ────────────────────────────────────────────────────────
    #region 測試 9：向左移動時精靈應翻轉

    [UnityTest]
    [Description("角色向左移動時，SpriteRenderer.flipX 應為 true")]
    public IEnumerator Test09_SpriteFlip_MovingLeft_FlipsX()
    {
        yield return null;

        SetPrivateField(_movement, "_inputDirection",  Vector2.left);
        SetPrivateField(_movement, "_currentVelocity", new Vector2(-5f, 0f));

        yield return new WaitForFixedUpdate();

        Assert.IsTrue(_sr.flipX, "向左移動時 flipX 應為 true");
    }

    #endregion

    // ────────────────────────────────────────────────────────
    #region 測試 10：向右移動時精靈不翻轉

    [UnityTest]
    [Description("角色向右移動時，SpriteRenderer.flipX 應為 false")]
    public IEnumerator Test10_SpriteFlip_MovingRight_DoesNotFlipX()
    {
        yield return null;

        // 先強制翻轉，確認腳本會正確還原
        _sr.flipX = true;

        SetPrivateField(_movement, "_inputDirection",  Vector2.right);
        SetPrivateField(_movement, "_currentVelocity", new Vector2(5f, 0f));

        yield return new WaitForFixedUpdate();

        Assert.IsFalse(_sr.flipX, "向右移動時 flipX 應為 false");
    }

    #endregion
}

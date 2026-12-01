using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 弯腰桌前视角的操作：按住 A/D 转舵；空手时在屏幕左半或右半向下拉，驱动对应一侧火炮的拉环。
/// 只在 FirstPersonController 开启键盘转舵时生效，舵轮和拉环模型与输入同步。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(FirstPersonController))]
public class TabletopLeanControls : MonoBehaviour
{
    [SerializeField] private Camera viewCamera;
    [SerializeField] private ShipHelm helm;
    [SerializeField] private TabletopArtillery artillery;
    [SerializeField] private DragInputSettings dragSettings;
    [Tooltip("按住 A/D 时舵轮每秒转动的角度。松手保持舵角，不自动回正。")]
    [SerializeField, Min(1f)] private float helmDegreesPerSecond = 110f;
    [Tooltip("转舵经过正中时停住的时间。松开再按可立即继续。0 表示不设回正卡位。")]
    [SerializeField, Min(0f)] private float centerDetentSeconds = 0.25f;

    private FirstPersonController playerView;
    private PlayerHelmInput deviceInput;
    private PlayerPickup pickup;
    private CannonPullHandle activePull;
    private Vector2 pullScreenDirection;
    private Vector2 cursorRestPosition;
    private float detentRemaining;

    public bool IsPulling => activePull != null;

    private void Awake()
    {
        playerView = GetComponent<FirstPersonController>();
        deviceInput = GetComponent<PlayerHelmInput>();
        pickup = GetComponent<PlayerPickup>();
        if (viewCamera == null) viewCamera = GetComponentInChildren<Camera>();
    }

    private void Update()
    {
        bool active = Application.isFocused && playerView.TabletopKeyboardSteering && playerView.IsTabletopView;
        if (!active)
        {
            EndPull();
            return;
        }

        Steer(Keyboard.current);
        UpdatePull(Mouse.current);
    }

    private void Steer(Keyboard keyboard)
    {
        if (helm == null || keyboard == null) return;
        float input = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
        if (input == 0f)
        {
            detentRemaining = 0f;
            return;
        }

        // 回正卡位：停住期间继续按住不转，松开再按可以马上越过正中。
        if (detentRemaining > 0f)
        {
            detentRemaining -= Time.deltaTime;
            return;
        }

        float before = helm.WheelAngle;
        float delta = input * helmDegreesPerSecond * Time.deltaTime;
        bool crossesCenter = before != 0f && Mathf.Sign(before + delta) != Mathf.Sign(before);
        if (centerDetentSeconds > 0f && (crossesCenter || before + delta == 0f))
        {
            helm.Turn(-before);
            detentRemaining = centerDetentSeconds;
            return;
        }

        helm.Turn(delta);
    }

    private void UpdatePull(Mouse mouse)
    {
        if (mouse == null || viewCamera == null) return;
        bool handsBusy = pickup != null && pickup.HeldBody != null;

        if (activePull != null)
        {
            if (!mouse.leftButton.isPressed || handsBusy || !activePull.CanOperate)
            {
                EndPull();
                return;
            }

            // 只取向下（朝玩家）的分量，按炮尾方向喂给拉环，阻尼与触发距离沿用拉环自身设置。
            float multiplier = dragSettings != null ? dragSettings.cannonDragMultiplier : 0.5f;
            float pull = Vector2.Dot(mouse.delta.ReadValue() * multiplier, Vector2.down);
            activePull.Drag(pullScreenDirection * pull);
            return;
        }

        if (!mouse.leftButton.wasPressedThisFrame || handsBusy) return;
        // 直接点中舵轮或拉环时交给原有的装置拖拽。
        if (deviceInput != null && deviceInput.IsDragging) return;

        Vector2 pointer = mouse.position.ReadValue();
        Rect screen = viewCamera.pixelRect;
        if (!screen.Contains(pointer)) return;

        CannonPullHandle handle = FindHandle(pointer.x < screen.center.x);
        if (handle == null || !handle.BeginPull(viewCamera)) return;

        activePull = handle;
        pullScreenDirection = ScreenBackward(handle);
        cursorRestPosition = pointer;
        CursorMode.Lock(true);
    }

    /// <summary>按两门炮在屏幕上的实际位置区分左右，不依赖摆放顺序。</summary>
    private CannonPullHandle FindHandle(bool leftSide)
    {
        if (artillery == null) return null;
        CannonPullHandle best = null;
        float bestX = 0f;
        foreach (TabletopArtillery.DisplaySlot slot in artillery.DisplaySlots)
        {
            if (slot == null || slot.model == null || !slot.model.gameObject.activeInHierarchy) continue;
            CannonPullHandle handle = slot.model.GetComponentInChildren<CannonPullHandle>();
            if (handle == null || !handle.CanOperate) continue;

            float x = viewCamera.WorldToScreenPoint(handle.transform.position).x;
            if (best == null || (leftSide ? x < bestX : x > bestX))
            {
                best = handle;
                bestX = x;
            }
        }
        return best;
    }

    /// <summary>与拉环内部相同的投影：炮尾后方在当前视角下的屏幕方向。</summary>
    private Vector2 ScreenBackward(CannonPullHandle handle)
    {
        TabletopCannon model = handle.GetComponentInParent<TabletopCannon>();
        Vector3 backward = model != null ? -model.transform.forward : -handle.transform.forward;
        Transform view = viewCamera.transform;
        Vector2 direction = new Vector2(Vector3.Dot(backward, view.right), Vector3.Dot(backward, view.up));
        return direction.sqrMagnitude < 0.01f ? Vector2.down : direction.normalized;
    }

    private void EndPull()
    {
        if (activePull == null) return;
        activePull.EndPull();
        activePull = null;

        // 已经离开桌前视角时，光标由第一人称控制器接管，这里不再改动。
        if (playerView == null || !playerView.IsTabletopView) return;
        CursorMode.Lock(false);
        Mouse mouse = Mouse.current;
        if (mouse != null) mouse.WarpCursorPosition(cursorRestPosition);
    }

    private void OnDisable()
    {
        EndPull();
    }
}

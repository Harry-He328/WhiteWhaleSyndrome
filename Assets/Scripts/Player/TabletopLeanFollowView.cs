using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 俯身视角（F1 进入和退出）：人俯在桌面上方看桌上的海。
/// 视线默认落在船上并跟着船走；移动鼠标让视线离开船、看向桌上别处，范围不超出桌上的海域；
/// 滚轮缩放：拉远时头抬高、视野变宽，能看到整张桌子；推近时头放低、视野变窄，像眯眼细看，不会把脸贴到桌面。
/// </summary>
internal sealed class TabletopLeanFollowView
{
    private const float Pitch = 62f;
    private const float NearDistance = 1.2f;
    private const float FarDistance = 6f;
    private const float NearFieldOfView = 22f;
    private const float FarFieldOfView = 60f;
    // 拉到接近最远时，视线逐渐移到桌子中央，让整张桌子完整入画。
    private const float CenterOnTableFrom = 0.7f;
    private const float DefaultZoom = 0.45f;
    private const float ZoomStep = 0.08f;
    private const float ZoomSharpness = 10f;
    private const float FollowSharpness = 6f;
    private const float PanSensitivity = 1f;
    private const float BlendSeconds = 0.35f;

    private readonly OceanRoomBridge bridge;
    private readonly CinemachineBrain brain;
    private readonly CinemachineCamera roomCamera;
    private readonly CinemachineCamera tabletopCamera;
    private readonly GameObject crosshair;

    private CinemachineCamera lean;
    private CinemachineBlendDefinition originalBlend;
    private bool blendOverridden;
    private bool crosshairWasVisible;
    private bool cursorWasLocked;
    private float zoomTarget = DefaultZoom;
    private float zoom = DefaultZoom;
    private Vector3 panOffset;
    private Vector3 focus;

    public bool IsActive { get; private set; }

    public TabletopLeanFollowView(OceanRoomBridge bridge, CinemachineBrain brain,
        CinemachineCamera roomCamera, CinemachineCamera tabletopCamera, GameObject crosshair)
    {
        this.bridge = bridge;
        this.brain = brain;
        this.roomCamera = roomCamera;
        this.tabletopCamera = tabletopCamera;
        this.crosshair = crosshair;
    }

    public void Tick(Keyboard keyboard, Mouse mouse, bool canEnter)
    {
        if (keyboard != null && Application.isFocused && keyboard.f1Key.wasPressedThisFrame)
        {
            if (IsActive) Exit();
            else if (canEnter && TryGetShipOnTable(out Vector3 start)) Enter(start);
        }

        // 退出的过渡结束后才恢复原来的混合设置，保证退出也用同样的过渡。
        if (!IsActive && blendOverridden && (lean == null || !brain.IsLiveChild(lean)))
        {
            brain.DefaultBlend = originalBlend;
            blendOverridden = false;
        }

        if (!IsActive) return;
        if (!TryGetShipOnTable(out Vector3 ship))
        {
            Exit();
            return;
        }

        if (mouse != null && Application.isFocused)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll > 0f) zoomTarget -= ZoomStep;
            else if (scroll < 0f) zoomTarget += ZoomStep;
            zoomTarget = Mathf.Clamp01(zoomTarget);
            Pan(mouse.delta.ReadValue());
        }
        zoom = Mathf.Lerp(zoom, zoomTarget, 1f - Mathf.Exp(-ZoomSharpness * Time.deltaTime));

        // 视线 = 船 + 鼠标造成的偏移，限制在桌上的海域内；贴边时把偏移一并收回，避免越推越远。
        OceanTableDisplay display = bridge.Display;
        Vector3 target = display.ClampToWindow(ship + panOffset);
        panOffset = target - ship;
        float overview = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CenterOnTableFrom, 1f, zoom));
        target = Vector3.Lerp(target, display.transform.position, overview);
        focus = Vector3.Lerp(focus, target, 1f - Mathf.Exp(-FollowSharpness * Time.deltaTime));
        Place();
    }

    /// <summary>鼠标移动多少像素，视线就在桌面上移动同样多的画面距离，远近缩放下手感一致。</summary>
    private void Pan(Vector2 delta)
    {
        if (delta == Vector2.zero) return;
        float distance = Mathf.Lerp(NearDistance, FarDistance, zoom);
        float fieldOfView = Mathf.Lerp(NearFieldOfView, FarFieldOfView, zoom);
        float metersPerPixel = 2f * distance * Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
        Vector3 forward = TableForward();
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        panOffset += (right * delta.x + forward * delta.y) * metersPerPixel * PanSensitivity;
    }

    private bool TryGetShipOnTable(out Vector3 point)
    {
        point = default;
        ShipMovement ship = bridge != null ? bridge.Ship : null;
        OceanTableDisplay display = bridge != null ? bridge.Display : null;
        if (ship == null || display == null || display.SourceRoot == null) return false;
        point = display.DisplayMatrix.MultiplyPoint3x4(ship.transform.position);
        return true;
    }

    private void Enter(Vector3 start)
    {
        if (lean == null)
        {
            var cameraObject = new GameObject("Tabletop Lean Follow View") { hideFlags = HideFlags.DontSave };
            lean = cameraObject.AddComponent<CinemachineCamera>();
            lean.OutputChannel = roomCamera.OutputChannel;
        }

        if (!blendOverridden)
        {
            originalBlend = brain.DefaultBlend;
            blendOverridden = true;
        }
        brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, BlendSeconds);

        panOffset = Vector3.zero;
        zoom = zoomTarget;
        focus = start;
        Place();
        lean.Priority = Mathf.Max(roomCamera.Priority.Value, tabletopCamera.Priority.Value) + 1;
        IsActive = true;

        // 锁住光标，鼠标移动只用来移动视野。
        cursorWasLocked = Cursor.lockState == CursorLockMode.Locked;
        CursorMode.Lock(true);
        if (crosshair != null)
        {
            crosshairWasVisible = crosshair.activeSelf;
            crosshair.SetActive(false);
        }
    }

    public void Exit()
    {
        if (!IsActive) return;
        IsActive = false;
        if (lean != null) lean.Priority = int.MinValue;
        if (crosshair != null) crosshair.SetActive(crosshairWasVisible);
        CursorMode.Lock(cursorWasLocked);
    }

    private Vector3 TableForward()
    {
        Vector3 forward = Vector3.ProjectOnPlane(bridge.Display.transform.forward, Vector3.up);
        return forward.sqrMagnitude < 0.01f ? Vector3.forward : forward.normalized;
    }

    /// <summary>朝桌子的方向固定俯视；缩放同时改变头的高度和视野角度。</summary>
    private void Place()
    {
        Quaternion rotation = Quaternion.LookRotation(TableForward(), Vector3.up) * Quaternion.Euler(Pitch, 0f, 0f);
        float distance = Mathf.Lerp(NearDistance, FarDistance, zoom);
        lean.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * distance, rotation);

        LensSettings lens = lean.Lens;
        lens.FieldOfView = Mathf.Lerp(NearFieldOfView, FarFieldOfView, zoom);
        lens.NearClipPlane = 0.05f;
        lean.Lens = lens;
    }

    public void Dispose()
    {
        Exit();
        if (blendOverridden && brain != null) brain.DefaultBlend = originalBlend;
        blendOverridden = false;
        if (lean != null) Object.Destroy(lean.gameObject);
    }
}

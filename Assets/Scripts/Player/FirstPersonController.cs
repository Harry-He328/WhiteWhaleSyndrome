using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

/// <summary>WASD 移动，鼠标控制视角，空格低跳。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : MonoBehaviour
{
    [SerializeField] private Camera viewCamera;
    [SerializeField] private GameObject interactionCrosshair;
    [SerializeField, Min(0f)] private float moveSpeed = 3f;
    [SerializeField, Min(0f)] private float mouseSensitivity = 0.1f;
    [SerializeField, Min(0f)] private float jumpHeight = 0.35f;

    [Header("桌前视角")]
    [SerializeField] private Transform tabletopStation;
    [SerializeField] private CinemachineCamera roomViewCamera;
    [SerializeField] private CinemachineCamera tabletopViewCamera;
    [SerializeField] private Renderer tabletopPlayerBody;
    [SerializeField, Min(0.1f)] private float tabletopEnterRange = 1.4f;
    [SerializeField, Min(0f)] private float tabletopDragLookSensitivity = 0.02f;
    [Tooltip("桌前视角中 A/D 用于转舵，不再离开桌前视角。由 TabletopLeanControls 负责转舵。")]
    [SerializeField] private bool tabletopKeyboardSteering;
    [Tooltip("F1 俯身视角需要的桌面海洋。")]
    [SerializeField, FormerlySerializedAs("oceanObservation")] private OceanRoomBridge oceanBridge;
    private CharacterController controller;
    private PlayerHelmInput helmInput;
    private PlayerPickup pickup;
    private DragCursorView dragCursor;
    private TabletopView tabletop;
    private TabletopLeanFollowView leanView;
    private Transform roomView;
    private float pitch;
    private float verticalSpeed;
    private bool crosshairWasActive;

    public bool IsTabletopView => tabletop != null && tabletop.IsActive;
    /// <summary>俯身跟随期间不走动、不拿放物件、不拖装置。</summary>
    public bool IsLeanView => leanView != null && leanView.IsActive;
    public bool TabletopKeyboardSteering => tabletopKeyboardSteering;
    public Vector3 InteractionOrigin => tabletop != null ? tabletop.InteractionOrigin : transform.position;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        helmInput = GetComponent<PlayerHelmInput>();
        pickup = GetComponent<PlayerPickup>();
        if (viewCamera == null) viewCamera = GetComponentInChildren<Camera>();

        if (viewCamera == null)
        {
            Debug.LogError("第一人称移动需要玩家下的相机。", this);
            enabled = false;
            return;
        }

        CinemachineBrain cameraBrain = viewCamera.GetComponent<CinemachineBrain>();
        roomView = roomViewCamera != null && cameraBrain != null ? roomViewCamera.transform : viewCamera.transform;
        pitch = Mathf.DeltaAngle(0f, roomView.localEulerAngles.x);
        tabletop = new TabletopView(tabletopStation, roomView, roomViewCamera, tabletopViewCamera,
            cameraBrain, tabletopPlayerBody, tabletopEnterRange, tabletopDragLookSensitivity,
            tabletopKeyboardSteering);
        dragCursor = new DragCursorView(interactionCrosshair);
        if (oceanBridge != null && cameraBrain != null && roomViewCamera != null && tabletopViewCamera != null)
            leanView = new TabletopLeanFollowView(oceanBridge, cameraBrain,
                roomViewCamera, tabletopViewCamera, interactionCrosshair);    }

    private void OnEnable()
    {
        if (Application.isPlaying) CursorMode.Lock(true);
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        bool acceptInput = Application.isFocused;
        bool draggingControl = helmInput != null && helmInput.IsDragging;
        bool dragJustEnded = dragCursor.IsHeld && !draggingControl;
        Vector2 pointer = helmInput != null ? helmInput.DragPointerPosition : Vector2.zero;

        leanView?.Tick(keyboard, mouse, !draggingControl && !dragCursor.IsHeld && (pickup == null || pickup.HeldBody == null));
        if (IsLeanView)
        {
            MovePlayer(null);
            return;
        }

        bool leftTabletopView = false;
        if (IsTabletopView)
        {
            if (!acceptInput || tabletop.IsLeaving(keyboard))
            {
                if (dragCursor.IsHeld) dragCursor.Restore();
                ExitTabletopView(acceptInput);
                leftTabletopView = true;
            }
            else
            {
                dragCursor.Tick(draggingControl, pointer, acceptInput, true, mouse);
                if (draggingControl) tabletop.UpdateLook(helmInput.DragLookDelta);
                MovePlayer(null);
                return;
            }
        }
        else if (acceptInput && Cursor.lockState == CursorLockMode.Locked &&
                 keyboard != null && keyboard.tabKey.wasPressedThisFrame && CanEnterTabletopView())
        {
            EnterTabletopView();
            return;
        }

        if (acceptInput && !leftTabletopView && keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            CursorMode.Lock(false);
            acceptInput = false;
        }

        dragCursor.Tick(draggingControl, pointer, acceptInput, false, mouse);

        if (!draggingControl && Cursor.lockState != CursorLockMode.Locked)
        {
            if (acceptInput && mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                CursorMode.Lock(true);
            }

            acceptInput = false;
        }

        // 松手重锁光标时不把回中算作转动视角。
        if (acceptInput && mouse != null && !dragJustEnded && !leftTabletopView)
        {
            Vector2 look = (draggingControl ? helmInput.DragLookDelta : mouse.delta.ReadValue()) * mouseSensitivity;
            transform.Rotate(0f, look.x, 0f);
            pitch = Mathf.Clamp(pitch - look.y, -80f, 80f);
            roomView.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        MovePlayer(acceptInput && !draggingControl ? keyboard : null);
    }

    public bool IsLeavingTabletopView(Keyboard keyboard) => tabletop != null && tabletop.IsLeaving(keyboard);

    private bool CanEnterTabletopView()
    {
        return controller.isGrounded && !dragCursor.IsHeld &&
            (helmInput == null || !helmInput.IsDragging) &&
            (pickup == null || pickup.HeldBody == null) &&
            tabletop.CanEnter(transform.position);
    }

    private void EnterTabletopView()
    {
        tabletop.Enter();
        CursorMode.Lock(false);
        if (interactionCrosshair != null)
        {
            crosshairWasActive = interactionCrosshair.activeSelf;
            interactionCrosshair.SetActive(false);
        }
    }

    private void ExitTabletopView(bool lockCursor)
    {
        tabletop.Exit();
        RestoreCrosshair();
        CursorMode.Lock(lockCursor);
    }

    private void LateUpdate()
    {
        tabletop.LateTick();
    }

    private void RestoreCrosshair()
    {
        if (interactionCrosshair != null) interactionCrosshair.SetActive(crosshairWasActive);
    }

    private void MovePlayer(Keyboard keyboard)
    {
        if (!controller.enabled)
        {
            return;
        }

        Vector2 input = Vector2.zero;
        if (keyboard != null)
        {
            float sideways = (keyboard.dKey.isPressed ? 1f : 0f) -
                             (keyboard.aKey.isPressed ? 1f : 0f);
            float forward = (keyboard.wKey.isPressed ? 1f : 0f) -
                            (keyboard.sKey.isPressed ? 1f : 0f);
            input = Vector2.ClampMagnitude(new Vector2(sideways, forward), 1f);
        }

        if (controller.isGrounded && verticalSpeed < 0f)
        {
            verticalSpeed = -2f;
        }

        float gravity = Physics.gravity.y;
        if (controller.isGrounded && keyboard != null && keyboard.spaceKey.wasPressedThisFrame)
        {
            // 使用当前碰撞体的实际高度限制跳高，之后调整身高也不会超过半身高。
            float playerHeight = controller.height * Mathf.Abs(transform.lossyScale.y);
            float height = Mathf.Clamp(jumpHeight, 0f, playerHeight * 0.45f);
            verticalSpeed = Mathf.Sqrt(-2f * gravity * height);
        }

        verticalSpeed += gravity * Time.deltaTime;
        Vector3 movement = (transform.right * input.x + transform.forward * input.y) * moveSpeed;
        movement.y = verticalSpeed;
        CollisionFlags collisions = controller.Move(movement * Time.deltaTime);

        if ((collisions & CollisionFlags.Above) != 0 && verticalSpeed > 0f)
        {
            verticalSpeed = 0f;
        }
    }

    private void OnDisable()
    {
        leanView?.Exit();
        if (dragCursor != null && dragCursor.IsHeld) dragCursor.Restore();
        if (IsTabletopView) ExitTabletopView(false);
        if (tabletop != null && tabletop.HasHiddenBody) tabletop.RestoreBody();
        verticalSpeed = 0f;
        CursorMode.Lock(false);
    }

    private void OnDestroy() => leanView?.Dispose();
}


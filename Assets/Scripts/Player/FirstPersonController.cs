using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

/// <summary>WASD 移动，鼠标控制视角，空格低跳；站在观察点区域内按对应键切到固定视角。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : MonoBehaviour
{
    [SerializeField] private Camera viewCamera;
    [SerializeField] private GameObject interactionCrosshair;
    [SerializeField, Min(0f)] private float moveSpeed = 3f;
    [SerializeField, Min(0f)] private float mouseSensitivity = 0.1f;
    [SerializeField, Min(0f)] private float jumpHeight = 0.35f;

    [Header("视角")]
    [SerializeField] private CinemachineCamera roomViewCamera;
    [Tooltip("进入观察点时隐藏的身体。")]
    [SerializeField, FormerlySerializedAs("tabletopPlayerBody")] private Renderer playerBody;
    [Tooltip("观察点里拖动装置时的环视灵敏度（度/像素），环视范围由观察相机上的 PanTilt 决定。")]
    [SerializeField, Min(0f), FormerlySerializedAs("tabletopDragLookSensitivity")] private float dragLookSensitivity = 0.02f;

    [Header("桌前视角")]
    [Tooltip("桌前视角的观察点。舵轮和火炮在这个观察点里操作。")]
    [SerializeField] private FocusPoint tabletopFocus;
    [Tooltip("桌前视角中 A/D 用于转舵，不再离开桌前视角。由 TabletopLeanControls 负责转舵。")]
    [SerializeField] private bool tabletopKeyboardSteering;

    [Header("俯身视角")]
    [SerializeField, FormerlySerializedAs("oceanObservation")] private OceanRoomBridge oceanBridge;
    [SerializeField] private CinemachineCamera leanCamera;
    [Tooltip("俯身视角的进出键。与某个观察点同键时，站在该观察点区域内或正在观察时按键归观察点。")]
    [SerializeField] private Key leanKey = Key.F;

    private CharacterController controller;
    private PlayerHelmInput helmInput;
    private PlayerPickup pickup;
    private DragCursorView dragCursor;
    private TabletopLeanFollowView leanView;
    private FocusPointView focusView;
    private Transform roomView;
    private float pitch;
    private float verticalSpeed;

    public bool IsTabletopView => tabletopFocus != null && focusView != null && focusView.Current == tabletopFocus;
    /// <summary>俯身跟随期间不走动、不拿放物件、不拖装置。</summary>
    public bool IsLeanView => leanView != null && leanView.IsActive;
    /// <summary>任一观察点视角期间不走动、不转头，光标解锁。</summary>
    public bool IsFocusView => focusView != null && focusView.IsActive;
    public bool TabletopKeyboardSteering => tabletopKeyboardSteering;
    /// <summary>玩家眼睛的位置，装置可触达范围从这里算，不受观察相机机位影响。</summary>
    public Vector3 InteractionOrigin => roomView.position;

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
        dragCursor = new DragCursorView(interactionCrosshair);
        if (cameraBrain != null)
            focusView = new FocusPointView(cameraBrain, playerBody, interactionCrosshair, tabletopKeyboardSteering);
        if (oceanBridge != null && leanCamera != null)
            leanView = new TabletopLeanFollowView(oceanBridge, leanCamera, interactionCrosshair);
    }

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
        bool handsFree = !draggingControl && !dragCursor.IsHeld && (pickup == null || pickup.HeldBody == null);

        // 俯身视角叠在其他视角之上，退出后回到原来的视角。
        // 同一个键也是某个观察点的进入键时，观察点优先。
        bool focusTakesKey = keyboard != null && (IsFocusView
            ? focusView.Current.EnterKey == leanKey
            : FocusPoint.FindEnterable(keyboard, transform.position, roomView.forward) != null);
        bool leanUsedKey = leanView != null && leanView.Tick(keyboard, mouse, leanKey, handsFree && !focusTakesKey);
        if (IsLeanView || leanUsedKey)
        {
            MovePlayer(null);
            return;
        }

        bool leftFocusView = focusView != null && focusView.Tick(keyboard, transform.position, roomView.forward,
            handsFree && controller.isGrounded && Cursor.lockState == CursorLockMode.Locked);
        if (leftFocusView && dragCursor.IsHeld) dragCursor.Restore();
        if (IsFocusView)
        {
            dragCursor.Tick(draggingControl, pointer, acceptInput, true, mouse);
            if (draggingControl) focusView.Current.Look(helmInput.DragLookDelta * dragLookSensitivity);
            MovePlayer(null);
            return;
        }

        // 刚退出观察点的这一帧，Esc 不再用来解锁光标，鼠标回中也不算转头。
        if (acceptInput && !leftFocusView && keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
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
        if (acceptInput && mouse != null && !dragJustEnded && !leftFocusView)
        {
            Vector2 look = (draggingControl ? helmInput.DragLookDelta : mouse.delta.ReadValue()) * mouseSensitivity;
            transform.Rotate(0f, look.x, 0f);
            pitch = Mathf.Clamp(pitch - look.y, -80f, 80f);
            roomView.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        MovePlayer(acceptInput && !draggingControl ? keyboard : null);
    }

    public bool IsLeavingTabletopView(Keyboard keyboard) => IsTabletopView && focusView.IsLeaving(keyboard);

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
        focusView?.Exit(false);
        focusView?.RestoreBody();
        verticalSpeed = 0f;
        CursorMode.Lock(false);
    }
}

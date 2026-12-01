using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>船舵、帆绳和火炮拉环共用鼠标拖动输入。先于视角和拿取更新。</summary>
[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerPickup))]
public class PlayerHelmInput : MonoBehaviour
{
    [SerializeField] private Camera viewCamera;
    [SerializeField, Min(0.1f)] private float reach = 3f;
    [SerializeField] private LayerMask interactionMask = ~0;

    private PlayerPickup pickup;
    private FirstPersonController playerView;
    private readonly TabletopDragSession session = new TabletopDragSession();

    public bool IsDragging => session.IsDragging;
    public Vector2 DragDelta => session.Delta;
    public Vector2 DragLookDelta => session.LookDelta;
    public Vector2 DragPointerPosition => session.Pointer;

    private void Awake()
    {
        pickup = GetComponent<PlayerPickup>();
        playerView = GetComponent<FirstPersonController>();
        if (viewCamera == null) viewCamera = GetComponentInChildren<Camera>();
    }

    private void Update()
    {
        Mouse mouse = Mouse.current;
        Keyboard keyboard = Keyboard.current;
        bool tabletopView = playerView != null && playerView.IsTabletopView;
        bool clicked = mouse != null && mouse.leftButton.wasPressedThisFrame;
        bool escape = keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
        if (!Application.isFocused || (playerView != null && playerView.IsLeanView) ||
            (!tabletopView && !IsDragging && Cursor.lockState != CursorLockMode.Locked) ||
            mouse == null || viewCamera == null || escape || pickup.HeldBody != null ||
            (tabletopView && playerView.IsLeavingTabletopView(keyboard)))
        {
            session.End();
            return;
        }

        // 桌前相机改变瞄准角度，装置仍需在玩家身体所在位置的可达范围内。
        Vector3 interactionOrigin = tabletopView ? playerView.InteractionOrigin : viewCamera.transform.position;

        if (IsDragging)
        {
            if (!mouse.leftButton.isPressed || !session.CanContinue(interactionOrigin, reach))
            {
                session.End();
                return;
            }

            session.Drag(viewCamera, mouse.delta.ReadValue(), viewCamera.pixelRect);
            return;
        }

        if (!clicked) return;
        Vector2 mousePosition = mouse.position.ReadValue();
        if (tabletopView && !viewCamera.pixelRect.Contains(mousePosition)) return;

        Ray ray = tabletopView
            ? viewCamera.ScreenPointToRay(mousePosition)
            : viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f));
        float rayReach = tabletopView ? reach + Vector3.Distance(ray.origin, interactionOrigin) : reach;
        ITabletopDragDevice device = TabletopDragPicker.Pick(
            ray, rayReach, interactionMask, transform, tabletopView, out Collider target);
        if (device == null) return;
        if (tabletopView && Vector3.Distance(interactionOrigin, target.ClosestPoint(interactionOrigin)) > reach)
            return;

        Vector2 pointer = tabletopView ? mousePosition : viewCamera.pixelRect.center;
        session.Begin(device, target, viewCamera, pointer);
    }

    private void OnDisable()
    {
        session.End();
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) session.End();
    }
}


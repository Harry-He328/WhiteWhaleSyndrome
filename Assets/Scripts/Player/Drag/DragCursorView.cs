using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>拖动装置时，用现有准星显示减速后的屏幕光标。</summary>
public sealed class DragCursorView
{
    private readonly RectTransform pointer;
    private readonly Canvas canvas;
    private Vector3 restLocalPosition;
    private bool restActive;

    public bool IsHeld { get; private set; }

    public DragCursorView(GameObject crosshair)
    {
        if (crosshair == null) return;
        pointer = crosshair.transform as RectTransform;
        canvas = crosshair.GetComponentInParent<Canvas>();
    }

    /// <summary>每帧同步一次：拖动时移动准星，松手时还原并恢复系统光标。</summary>
    public void Tick(bool dragging, Vector2 position, bool acceptInput, bool tabletopView, Mouse mouse)
    {
        if (!dragging)
        {
            if (!IsHeld) return;

            IsHeld = false;
            RestorePointer();
            CursorMode.Lock(acceptInput && !tabletopView);
            if (acceptInput && tabletopView && mouse != null && pointer != null)
                mouse.WarpCursorPosition(position);
            return;
        }

        if (!IsHeld)
        {
            IsHeld = true;
            // 锁定系统光标才能读到连续位移，用准星代替它显示。
            CursorMode.Lock(pointer != null);
            if (pointer != null)
            {
                restLocalPosition = pointer.localPosition;
                restActive = pointer.gameObject.activeSelf;
                pointer.gameObject.SetActive(true);
            }
        }

        if (pointer == null || !(pointer.parent is RectTransform parent)) return;
        Camera canvasCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.worldCamera : null;
        if (RectTransformUtility.ScreenPointToWorldPointInRectangle(parent, position, canvasCamera, out Vector3 world))
            pointer.position = world;
    }

    /// <summary>立即把准星放回原位，不改变光标锁定状态。</summary>
    public void Restore()
    {
        IsHeld = false;
        RestorePointer();
    }

    private void RestorePointer()
    {
        if (pointer == null) return;
        pointer.localPosition = restLocalPosition;
        pointer.gameObject.SetActive(restActive);
    }
}

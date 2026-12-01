using UnityEngine;

/// <summary>一次拖拽的公共状态：当前装置、减速后的位移和屏幕指针位置。</summary>
public sealed class TabletopDragSession
{
    private ITabletopDragDevice device;
    private Collider deviceCollider;

    public bool IsDragging => device != null;
    public Vector2 Delta { get; private set; }
    public Vector2 Pointer { get; private set; }
    public Vector2 LookDelta => IsDragging && device.LocksView ? Vector2.zero : Delta;

    /// <summary>抓住装置并记录指针起点；抓取失败时保持空闲。</summary>
    public bool Begin(ITabletopDragDevice target, Collider targetCollider, Camera viewCamera, Vector2 pointer)
    {
        End();
        if (target == null || !target.BeginDrag(viewCamera)) return false;

        device = target;
        deviceCollider = targetCollider;
        Pointer = pointer;
        Delta = Vector2.zero;
        return true;
    }

    /// <summary>用本帧鼠标位移推进拖拽；装置可以只消耗其中一部分。</summary>
    public void Drag(Camera viewCamera, Vector2 mouseDelta, Rect screenBounds)
    {
        if (device == null) return;

        Vector2 scaled = mouseDelta * Mathf.Clamp(device.DragSpeedMultiplier, 0.01f, 1f);
        if (scaled.sqrMagnitude == 0f)
        {
            Delta = Vector2.zero;
            return;
        }

        Vector2 previous = Pointer;
        Vector2 next = ClampToScreen(previous + scaled, screenBounds);
        Delta = device.Drag(viewCamera, previous, next);
        Pointer = ClampToScreen(previous + Delta, screenBounds);
    }

    /// <summary>装置失效、被移出可达范围或松手时结束拖拽。</summary>
    public bool CanContinue(Vector3 origin, float reach)
    {
        return device != null && device.CanOperate && deviceCollider != null &&
            deviceCollider.enabled && deviceCollider.gameObject.activeInHierarchy &&
            Vector3.Distance(origin, deviceCollider.ClosestPoint(origin)) <= reach;
    }

    public void End()
    {
        if (device != null) device.EndDrag();
        device = null;
        deviceCollider = null;
        Delta = Vector2.zero;
    }

    private static Vector2 ClampToScreen(Vector2 position, Rect bounds)
    {
        return new Vector2(
            Mathf.Clamp(position.x, bounds.xMin, bounds.xMax - 1f),
            Mathf.Clamp(position.y, bounds.yMin, bounds.yMax - 1f));
    }
}

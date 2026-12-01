using UnityEngine;

/// <summary>系统光标的锁定与显示，移动和拖拽两处共用。</summary>
public static class CursorMode
{
    public static void Lock(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}

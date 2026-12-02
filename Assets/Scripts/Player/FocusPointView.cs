using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 观察点视角的进出：站在观察点区域内按它的进入键切过去，再按一次或 Esc 退出。
/// 观察期间光标解锁、准星隐藏、身体隐藏；身体等镜头真正切回房间后才重新显示。
/// </summary>
internal sealed class FocusPointView
{
    private readonly CinemachineBrain brain;
    private readonly Renderer playerBody;
    private readonly GameObject crosshair;
    private readonly bool sideKeysSteer;

    private CinemachineCamera lastCamera;
    private bool bodyHidden;
    private bool bodyWasVisible;
    private bool crosshairWasActive;

    public FocusPoint Current { get; private set; }
    public bool IsActive => Current != null;

    /// <param name="sideKeysSteer">A/D 用于转舵时，不作为退出键。</param>
    public FocusPointView(CinemachineBrain brain, Renderer playerBody, GameObject crosshair, bool sideKeysSteer)
    {
        this.brain = brain;
        this.playerBody = playerBody;
        this.crosshair = crosshair;
        this.sideKeysSteer = sideKeysSteer;
    }

    /// <summary>处理进出。返回本帧是否刚退出，供调用方跳过同一次按键的其他处理。</summary>
    public bool Tick(Keyboard keyboard, Vector3 playerPosition, Vector3 viewForward, bool canEnter)
    {
        if (!IsActive && bodyHidden && (lastCamera == null || !brain.IsLiveChild(lastCamera)))
            RestoreBody();

        if (IsActive)
        {
            // 窗口失去焦点时也退出，回来后不会卡在观察视角里。
            if (!Application.isFocused || !Current.isActiveAndEnabled || IsLeaving(keyboard))
            {
                Exit(Application.isFocused);
                return true;
            }
            return false;
        }

        if (canEnter && keyboard != null && Application.isFocused)
        {
            FocusPoint point = FocusPoint.FindEnterable(keyboard, playerPosition, viewForward);
            if (point != null) Enter(point);
        }
        return false;
    }

    public bool IsLeaving(Keyboard keyboard)
    {
        if (!IsActive || keyboard == null) return false;
        if (keyboard[Current.EnterKey].wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame) return true;
        if (!Current.ExitOnMove) return false;
        return keyboard.wKey.isPressed || keyboard.sKey.isPressed || keyboard.spaceKey.isPressed ||
            (!sideKeysSteer && (keyboard.aKey.isPressed || keyboard.dKey.isPressed));
    }

    private void Enter(FocusPoint point)
    {
        point.Focus();
        Current = point;
        lastCamera = point.FocusCamera;

        if (playerBody != null && !bodyHidden)
        {
            bodyWasVisible = playerBody.enabled;
            playerBody.enabled = false;
            bodyHidden = true;
        }
        if (crosshair != null)
        {
            crosshairWasActive = crosshair.activeSelf;
            crosshair.SetActive(false);
        }
        CursorMode.Lock(false);
    }

    public void Exit(bool lockCursor)
    {
        if (Current == null) return;
        Current.Release();
        Current = null;
        if (crosshair != null) crosshair.SetActive(crosshairWasActive);
        CursorMode.Lock(lockCursor);
    }

    public void RestoreBody()
    {
        if (playerBody != null && bodyHidden) playerBody.enabled = bodyWasVisible;
        bodyHidden = false;
    }
}

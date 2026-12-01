using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>桌前固定视角：进出条件、相机切换、身体显隐和拖动时的环视。</summary>
public sealed class TabletopView
{
    private readonly Transform station;
    private readonly Transform roomView;
    private readonly CinemachineCamera roomCamera;
    private readonly CinemachineCamera tabletopCamera;
    private readonly CinemachineBrain brain;
    private readonly Renderer playerBody;
    private readonly float enterRange;
    private readonly float lookSensitivity;
    private readonly bool steerKeysStayInView;

    private readonly PrioritySettings idlePriority;
    private readonly Quaternion baseRotation;
    private bool bodyHidden;
    private bool bodyWasVisible;
    private Vector2 lookOffset;

    public bool IsActive { get; private set; }
    public bool HasHiddenBody => bodyHidden;
    public Vector3 InteractionOrigin => roomView.position;

    public TabletopView(Transform station, Transform roomView, CinemachineCamera roomCamera,
        CinemachineCamera tabletopCamera, CinemachineBrain brain, Renderer playerBody,
        float enterRange, float lookSensitivity, bool steerKeysStayInView = false)
    {
        this.steerKeysStayInView = steerKeysStayInView;
        this.station = station;
        this.roomView = roomView;
        this.roomCamera = roomCamera;
        this.tabletopCamera = tabletopCamera;
        this.brain = brain;
        this.playerBody = playerBody;
        this.enterRange = enterRange;
        this.lookSensitivity = lookSensitivity;

        if (tabletopCamera != null)
        {
            idlePriority = tabletopCamera.Priority;
            baseRotation = tabletopCamera.transform.rotation;
        }
    }

    /// <summary>站在桌前并面朝桌子时才允许进入。</summary>
    public bool CanEnter(Vector3 playerPosition)
    {
        if (station == null || roomCamera == null || tabletopCamera == null || brain == null) return false;

        Vector3 offset = playerPosition - station.position;
        offset.y = 0f;
        return offset.sqrMagnitude <= enterRange * enterRange &&
            Vector3.Dot(offset, station.forward) <= 0f;
    }

    public void Enter()
    {
        if (!brain.IsLiveChild(tabletopCamera))
        {
            lookOffset = Vector2.zero;
            tabletopCamera.transform.rotation = baseRotation;
        }

        tabletopCamera.Priority = roomCamera.Priority.Value + 1;
        if (playerBody != null && !bodyHidden)
        {
            bodyWasVisible = playerBody.enabled;
            playerBody.enabled = false;
            bodyHidden = true;
        }
        IsActive = true;
    }

    public void Exit()
    {
        IsActive = false;
        if (tabletopCamera != null) tabletopCamera.Priority = idlePriority;
    }

    /// <summary>拖动装置时，用同一份减速位移做小幅环视。</summary>
    public void UpdateLook(Vector2 delta)
    {
        lookOffset += delta * lookSensitivity;
        lookOffset.x = Mathf.Clamp(lookOffset.x, -6f, 6f);
        lookOffset.y = Mathf.Clamp(lookOffset.y, -4f, 4f);
        tabletopCamera.transform.rotation = baseRotation *
            Quaternion.Euler(-lookOffset.y, lookOffset.x, 0f);
    }

    /// <summary>开启键盘转舵时，A/D 留给船舵，不再作为离开键。</summary>
    public bool IsLeaving(Keyboard keyboard)
    {
        if (!IsActive) return false;
        if (station == null || tabletopCamera == null) return true;
        if (keyboard == null) return false;
        bool sideKeys = !steerKeysStayInView && (keyboard.aKey.isPressed || keyboard.dKey.isPressed);
        return keyboard.tabKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame ||
            keyboard.spaceKey.isPressed || keyboard.wKey.isPressed || keyboard.sKey.isPressed || sideKeys;
    }

    /// <summary>相机真正切回房间之后，再把玩家身体显示出来。</summary>
    public void LateTick()
    {
        if (!IsActive && bodyHidden &&
            (brain == null || tabletopCamera == null || !brain.IsLiveChild(tabletopCamera)))
            RestoreBody();
    }

    public void RestoreBody()
    {
        if (playerBody != null) playerBody.enabled = bodyWasVisible;
        bodyHidden = false;
    }
}

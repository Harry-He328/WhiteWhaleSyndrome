using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 固定观察点：玩家站在进入区域（触发碰撞体）里、大致朝向蓝轴方向时，按进入键切到这里的观察相机。
/// 机位、镜头、过渡、进入区域和环视范围都在场景与 Cinemachine 设置里配置，这里只负责进入判断和切换。
/// </summary>
[DisallowMultipleComponent]
public sealed class FocusPoint : MonoBehaviour
{
    private const int FocusedPriority = 1000;
    private static readonly List<FocusPoint> registered = new();

    [SerializeField] private CinemachineCamera focusCamera;
    [Tooltip("玩家站在这个触发碰撞体里才能进入。")]
    [SerializeField] private Collider enterZone;
    [Tooltip("进入键；观察时再按一次退出，Esc 也可退出。")]
    [SerializeField] private Key enterKey = Key.F;
    [Tooltip("玩家视线与本物体蓝轴的最大水平夹角（度）。180 表示不限朝向。")]
    [SerializeField, Range(0f, 180f)] private float enterAngle = 60f;
    [Tooltip("按移动或跳跃键时直接退出。")]
    [SerializeField] private bool exitOnMove;

    private CinemachinePanTilt panTilt;
    private int idlePriority;

    public CinemachineCamera FocusCamera => focusCamera;
    public Key EnterKey => enterKey;
    public bool ExitOnMove => exitOnMove;

    private void OnEnable()
    {
        registered.Add(this);
        if (focusCamera == null) return;
        idlePriority = focusCamera.Priority.Value;
        panTilt = focusCamera.GetComponent<CinemachinePanTilt>();
    }

    private void OnDisable() => registered.Remove(this);

    /// <summary>本帧按下了进入键、玩家站在区域内且朝向符合的观察点。</summary>
    public static FocusPoint FindEnterable(Keyboard keyboard, Vector3 playerPosition, Vector3 viewForward)
    {
        Vector3 look = Vector3.ProjectOnPlane(viewForward, Vector3.up);
        foreach (FocusPoint point in registered)
        {
            if (point.focusCamera == null || point.enterZone == null || !point.enterZone.enabled ||
                !keyboard[point.enterKey].wasPressedThisFrame) continue;
            bool inside = (point.enterZone.ClosestPoint(playerPosition) - playerPosition).sqrMagnitude < 1e-6f;
            Vector3 forward = Vector3.ProjectOnPlane(point.transform.forward, Vector3.up);
            if (inside && Vector3.Angle(look, forward) <= point.enterAngle) return point;
        }
        return null;
    }

    /// <summary>切到观察相机；相机上有 PanTilt 时先回到中心朝向。</summary>
    public void Focus()
    {
        if (panTilt != null)
        {
            panTilt.PanAxis.Value = panTilt.PanAxis.Center;
            panTilt.TiltAxis.Value = panTilt.TiltAxis.Center;
        }
        focusCamera.Priority = FocusedPriority;
    }

    public void Release()
    {
        if (focusCamera != null) focusCamera.Priority = idlePriority;
    }

    /// <summary>小幅环视（度），范围由相机上 PanTilt 的轴范围决定；没有 PanTilt 则不转。</summary>
    public void Look(Vector2 degrees)
    {
        if (panTilt == null) return;
        panTilt.PanAxis.Value = panTilt.PanAxis.ClampValue(panTilt.PanAxis.Value + degrees.x);
        panTilt.TiltAxis.Value = panTilt.TiltAxis.ClampValue(panTilt.TiltAxis.Value - degrees.y);
    }
}

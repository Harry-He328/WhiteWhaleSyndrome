using UnityEngine;

/// <summary>船舵绕本地 Z 轴转动，保留松手时的舵角。</summary>
[DisallowMultipleComponent]
public class ShipHelm : MonoBehaviour, ITabletopDragDevice
{
    [SerializeField] private ShipMovement ship;
    [SerializeField] private OceanRoomBridge oceanBridge;
    [SerializeField] private DragInputSettings dragSettings;
    [SerializeField] private Transform wheelVisual;
    [SerializeField, Min(1f)] private float maxWheelAngle = 135f;
    [Tooltip("舵轮外缘的世界半径，0 表示启动时按模型自动测量。")]
    [SerializeField, Min(0f)] private float wheelRadius;
    [SerializeField] private float wheelAngle;
    private Quaternion neutralRotation;

    public float WheelAngle => wheelAngle;
    public float MaxWheelAngle => maxWheelAngle;

    public bool CanOperate => isActiveAndEnabled;
    public float DragSpeedMultiplier => dragSettings != null ? dragSettings.helmDragMultiplier : 0.5f;
    public bool LocksView => true;

    private void Awake()
    {
        if (wheelVisual == null) wheelVisual = transform;
        neutralRotation = wheelVisual.localRotation;
        if (wheelRadius <= 0f) wheelRadius = MeasureWheelRadius();
        ApplySteering();
    }

    // 抓起舵轮不需要额外状态，抓到就能转。
    public bool BeginDrag(Camera viewCamera) => true;

    public void EndDrag() { }

    /// <summary>把准星投到轮面，按轮缘在屏幕上的半径换算转角，使轮缘与准星同速。</summary>
    public Vector2 Drag(Camera viewCamera, Vector2 previousPointer, Vector2 pointer)
    {
        Vector2 pointerDelta = pointer - previousPointer;
        Vector3 center = wheelVisual.position;
        Vector3 axis = wheelVisual.forward;
        var wheelPlane = new Plane(axis, center);
        Ray ray = viewCamera.ScreenPointToRay(previousPointer);
        if (!wheelPlane.Raycast(ray, out float distance)) return Vector2.zero;

        Vector3 radial = ray.GetPoint(distance) - center;
        radial -= Vector3.Dot(radial, axis) * axis;
        // 准星压在轮心时切向不稳定，改用屏幕上方在轮面上的投影定方向。
        if (radial.sqrMagnitude < 0.0025f) radial = Vector3.ProjectOnPlane(viewCamera.transform.up, axis);
        if (radial.sqrMagnitude < 0.0001f) return Vector2.zero;
        radial.Normalize();

        Vector3 tangent = Vector3.Cross(radial, axis);
        Vector3 rimPoint = center + radial * wheelRadius;
        Vector3 nextRimPoint = center + (radial + tangent * 0.05f).normalized * wheelRadius;
        Vector3 centerScreen = viewCamera.WorldToScreenPoint(center);
        Vector3 rimScreen = viewCamera.WorldToScreenPoint(rimPoint);
        Vector2 tangentScreen = (Vector2)viewCamera.WorldToScreenPoint(nextRimPoint) - (Vector2)rimScreen;
        if (tangentScreen.sqrMagnitude < 0.0001f) return Vector2.zero;

        float travel = Vector2.Dot(pointerDelta, tangentScreen.normalized);
        if (Mathf.Abs(travel) <= 0.0001f) return pointerDelta;

        float rimRadiusPixels = Vector2.Distance(rimScreen, centerScreen);
        float degreesPerPixel = dragSettings != null ? dragSettings.helmDegreesPerPixel : 0.4f;
        float rimFollowGain = dragSettings != null ? dragSettings.helmRimFollowGain : 1f;
        float degrees = rimRadiusPixels > 1f
            ? travel / rimRadiusPixels * Mathf.Rad2Deg * rimFollowGain
            : travel * degreesPerPixel;
        Turn(degrees);
        return pointerDelta;
    }

    public void Turn(float degrees)
    {
        wheelAngle = Mathf.Clamp(wheelAngle + degrees, -maxWheelAngle, maxWheelAngle);
        ApplySteering();
    }

    private float MeasureWheelRadius()
    {
        Vector3 center = wheelVisual.position;
        Vector3 axis = wheelVisual.forward;
        float radius = 0f;
        foreach (Renderer wheelRenderer in wheelVisual.GetComponentsInChildren<Renderer>())
        {
            Bounds bounds = wheelRenderer.bounds;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 offset = bounds.center + Vector3.Scale(bounds.extents, new Vector3(
                    (corner & 1) == 0 ? -1f : 1f,
                    (corner & 2) == 0 ? -1f : 1f,
                    (corner & 4) == 0 ? -1f : 1f)) - center;
                offset -= Vector3.Dot(offset, axis) * axis;
                radius = Mathf.Max(radius, offset.magnitude);
            }
        }
        return radius;
    }

    private void ApplySteering()
    {
        wheelAngle = Mathf.Clamp(wheelAngle, -maxWheelAngle, maxWheelAngle);
        // 从操作者一侧看，顺时针对应船只向右转。
        wheelVisual.localRotation = neutralRotation * Quaternion.AngleAxis(-wheelAngle, Vector3.forward);
        if (oceanBridge != null) oceanBridge.SetSteering(wheelAngle / Mathf.Max(1f, maxWheelAngle));
        else if (ship != null) ship.SetSteering(wheelAngle / Mathf.Max(1f, maxWheelAngle));
    }
}



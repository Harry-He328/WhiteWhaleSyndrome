using UnityEngine;

/// <summary>下拉绳子使帆上移收起；反向拖动放帆。帆和船速均按放帆比例线性变化。</summary>
[DisallowMultipleComponent]
public class ShipSail : MonoBehaviour, ITabletopDragDevice
{
    [SerializeField] private ShipMovement ship;
    [SerializeField] private OceanRoomBridge oceanBridge;
    [SerializeField] private Transform sailVisual;
    [SerializeField] private Transform lowerSpar;
    [SerializeField] private Transform haulingRope;
    [SerializeField] private Transform sailLiftRope;
    [SerializeField] private Transform pulley;
    [SerializeField, Range(0f, 1f)] private float sailAmount = 1f;
    [SerializeField] private DragInputSettings dragSettings;
    [SerializeField, Min(0f)] private float sailTravel = 2.62f;
    [SerializeField, Min(0f)] private float handleTravel = 0.45f;

    private Vector3 loweredSailPosition;
    private Vector3 loweredSparPosition;
    private Vector3 releasedHandlePosition;
    private Vector3 liftAttachment;
    private Vector3 haulingAttachment;
    private Vector3 liftPulleyPoint;
    private Vector3 haulingPulleyPoint;

    public float SailAmount => sailAmount;

    public bool CanOperate => isActiveAndEnabled;
    public float DragSpeedMultiplier => dragSettings != null ? dragSettings.sailDragMultiplier : 0.5f;
    public bool LocksView => false;

    private void Awake()
    {
        if ((ship == null && oceanBridge == null) || sailVisual == null || lowerSpar == null ||
            haulingRope == null || sailLiftRope == null || pulley == null)
        {
            Debug.LogError("帆绳需要绑定船、帆面、底杆、两段绳子及滑轮。", this);
            enabled = false;
            return;
        }

        loweredSailPosition = sailVisual.localPosition;
        loweredSparPosition = lowerSpar.localPosition;
        releasedHandlePosition = transform.localPosition;
        // 原型绳段为本地 Y 轴长度为 2 的圆柱，允许两段绳子的模型朝向相反。
        GetRopeEndpoints(sailLiftRope, out Vector3 liftBottom, out Vector3 liftTop);
        GetRopeEndpoints(haulingRope, out Vector3 haulingBottom, out Vector3 haulingTop);
        liftAttachment = lowerSpar.InverseTransformPoint(liftBottom);
        haulingAttachment = transform.InverseTransformPoint(haulingBottom);
        liftPulleyPoint = pulley.InverseTransformPoint(liftTop);
        haulingPulleyPoint = pulley.InverseTransformPoint(haulingTop);
        SetSailAmount(sailAmount);
    }

    // 抓起帆绳不需要额外状态，抓到就能收放。
    public bool BeginDrag(Camera viewCamera) => true;

    public void EndDrag() { }

    /// <summary>按纵移换算放帆量；绳把手在屏幕上走多远，准星就走多远。</summary>
    public Vector2 Drag(Camera viewCamera, Vector2 previousPointer, Vector2 pointer)
    {
        Vector2 pointerDelta = pointer - previousPointer;
        float sensitivity = dragSettings != null ? dragSettings.sailAmountPerPixel : 0.00175f;
        float followGain = dragSettings != null ? dragSettings.sailFollowGain : 1f;
        float screenTravel = HandleScreenTravel(viewCamera);
        float amountPerPixel = screenTravel > 1f ? followGain / screenTravel : sensitivity;
        SetSailAmount(sailAmount + pointerDelta.y * amountPerPixel);
        return pointerDelta;
    }

    private float HandleScreenTravel(Camera viewCamera)
    {
        if (viewCamera == null) return 0f;
        Transform handleParent = transform.parent;
        Vector3 loweredHandle = handleParent != null
            ? handleParent.TransformPoint(releasedHandlePosition)
            : releasedHandlePosition;
        Vector3 raisedHandle = handleParent != null
            ? handleParent.TransformPoint(releasedHandlePosition - Vector3.up * handleTravel)
            : releasedHandlePosition - Vector3.up * handleTravel;
        return Vector2.Distance(viewCamera.WorldToScreenPoint(loweredHandle), viewCamera.WorldToScreenPoint(raisedHandle));
    }

    public void SetSailAmount(float amount)
    {
        sailAmount = Mathf.Clamp01(amount);
        if (!isActiveAndEnabled || sailVisual == null || lowerSpar == null ||
            haulingRope == null || sailLiftRope == null || pulley == null) return;

        float raised = 1f - sailAmount;
        sailVisual.localPosition = loweredSailPosition + Vector3.up * (raised * sailTravel);
        lowerSpar.localPosition = loweredSparPosition + Vector3.up * (raised * sailTravel);
        transform.localPosition = releasedHandlePosition - Vector3.up * (raised * handleTravel);
        RopeStretch.Apply(haulingRope, transform.TransformPoint(haulingAttachment), pulley.TransformPoint(haulingPulleyPoint));
        RopeStretch.Apply(sailLiftRope, lowerSpar.TransformPoint(liftAttachment), pulley.TransformPoint(liftPulleyPoint));
        if (oceanBridge != null) oceanBridge.SetSailAmount(sailAmount);
        else if (ship != null) ship.SetSailAmount(sailAmount);
    }

    private void GetRopeEndpoints(Transform rope, out Vector3 bottom, out Vector3 top)
    {
        Vector3 a = rope.TransformPoint(Vector3.down);
        Vector3 b = rope.TransformPoint(Vector3.up);
        bool aIsTop = (a - pulley.position).sqrMagnitude < (b - pulley.position).sqrMagnitude;
        bottom = aIsTop ? b : a;
        top = aIsTop ? a : b;
    }

}



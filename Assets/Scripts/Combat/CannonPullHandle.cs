using UnityEngine;

/// <summary>宽松地向炮尾后方拖动，达到距离后尝试击发一次；松手才能再次击发。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public class CannonPullHandle : MonoBehaviour, ITabletopDragDevice
{
    [SerializeField] private DragInputSettings dragSettings;
    [Header("拉环反馈")]
    [SerializeField, Min(0f)] private float visiblePullTravel = 0.24f;
    [SerializeField, Min(0.01f)] private float returnDuration = 0.12f;
    [SerializeField] private Transform ropeAttachment;
    [SerializeField] private Transform hangingRope;
    [SerializeField] private Transform ringKnot;

    private TabletopCannon model;
    private Cannon cannon;
    private CannonPullVisual visual;
    private AnimationCurve response;
    private float threshold = 1f;
    private Vector2 screenPullDirection;
    private float pullEffort;
    private float pullProgress;
    private bool pulling;
    private bool attemptedShot;

    public float PullProgress => visual != null ? visual.Progress : 0f;

    public bool CanOperate => model != null && model.BoundCannon != null &&
        model.BoundCannon.IsInstalled && model.BoundCannon.isActiveAndEnabled;
    public float DragSpeedMultiplier => dragSettings != null ? dragSettings.cannonDragMultiplier : 0.5f;
    public bool LocksView => false;

    public bool BeginDrag(Camera viewCamera) => BeginPull(viewCamera);
    public void EndDrag() => EndPull();
    public Vector2 Drag(Camera viewCamera, Vector2 previousPointer, Vector2 pointer) => Drag(pointer - previousPointer);

    private void Awake()
    {
        model = GetComponentInParent<TabletopCannon>();
        threshold = Mathf.Max(1f, dragSettings != null ? dragSettings.cannonPullDistancePixels : 60f);
        response = dragSettings != null ? dragSettings.cannonPullResponse : null;
        visual = new CannonPullVisual(transform, visiblePullTravel, returnDuration,
            ropeAttachment, hangingRope, ringKnot);
    }

    public bool BeginPull(Camera viewCamera)
    {
        EndPull();
        if (viewCamera == null || !CanOperate) return false;

        visual.CancelReturn();
        visual.SetProgress(0f);

        cannon = model.BoundCannon;
        Vector3 backward = -model.transform.forward;
        // 将炮尾后方投影到当前视角，允许从不同站位操作，也允许斜着拉。
        screenPullDirection = new Vector2(Vector3.Dot(backward, viewCamera.transform.right),
            Vector3.Dot(backward, viewCamera.transform.up));
        screenPullDirection = screenPullDirection.sqrMagnitude < 0.01f
            ? Vector2.down : screenPullDirection.normalized;
        pulling = true;
        return true;
    }

    /// <summary>沿炮尾方向累计拉力，返回被拉环消耗的位移，其余交给光标。</summary>
    public Vector2 Drag(Vector2 mouseDelta)
    {
        if (!pulling || attemptedShot || cannon == null || !CanOperate) return mouseDelta;

        float axisDelta = Vector2.Dot(mouseDelta, screenPullDirection) / threshold;
        float nextEffort = pullEffort + axisDelta;
        float nextProgress = PullResponse.Evaluate(response, nextEffort);
        // 曲线越平阻力越大；拉过头松回去的部分交还光标。
        float slackReturn = Mathf.Min(0f, nextEffort);
        float consumedShare;
        if (Mathf.Abs(axisDelta) > 0.0001f)
        {
            consumedShare = (nextProgress - pullProgress + slackReturn) / axisDelta;
        }
        else
        {
            const float sample = 0.001f;
            consumedShare = (PullResponse.Evaluate(response, pullEffort + sample) - pullProgress) / sample;
        }

        pullEffort = Mathf.Max(0f, nextEffort);
        pullProgress = nextProgress;
        visual.SetProgress(pullProgress);

        if (pullProgress >= 1f)
        {
            attemptedShot = true;
            if (cannon.TryFire()) visual.StartReturn();
        }

        // 同一份有效位移用于光标、视角和拉环，大位移会跨过曲线的各段。
        return mouseDelta * Mathf.Max(0f, consumedShare);
    }

    public void EndPull()
    {
        pulling = false;
        attemptedShot = false;
        pullEffort = 0f;
        pullProgress = 0f;
        cannon = null;
        visual.StartReturn();
    }

    private void Update()
    {
        visual.Tick(Time.unscaledDeltaTime);
    }

    private void OnDisable()
    {
        EndPull();
        visual.Reset();
    }
}



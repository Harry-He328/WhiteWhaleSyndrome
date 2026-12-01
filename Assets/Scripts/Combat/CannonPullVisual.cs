using UnityEngine;

/// <summary>火炮拉环的可见反馈：拉环位移、两段绳子拉伸、松手回弹。</summary>
public sealed class CannonPullVisual
{
    private readonly Transform ring;
    private readonly Transform ropeAttachment;
    private readonly Transform hangingRope;
    private readonly Transform ringKnot;
    private readonly Transform ropeParent;
    private readonly float visiblePullTravel;
    private readonly float returnDuration;
    private readonly bool hasRope;
    private readonly Vector3 restRingPosition;
    private readonly Vector3 ropeAnchor;
    private readonly Vector3 restElbow;
    private readonly float elbowFraction;
    private readonly RopeRestPose attachmentAtRest;
    private readonly RopeRestPose hangingAtRest;

    /// <summary>0 是松绳，1 是拉到位。</summary>
    public float Progress { get; private set; }
    public bool IsReturning { get; private set; }

    public CannonPullVisual(Transform ring, float visiblePullTravel, float returnDuration,
        Transform ropeAttachment, Transform hangingRope, Transform ringKnot)
    {
        this.ring = ring;
        this.visiblePullTravel = visiblePullTravel;
        this.returnDuration = returnDuration;
        this.ropeAttachment = ropeAttachment;
        this.hangingRope = hangingRope;
        this.ringKnot = ringKnot;

        ropeParent = ring.parent;
        restRingPosition = ring.localPosition;
        hasRope = ropeAttachment != null && hangingRope != null && ringKnot != null && ropeParent != null;
        if (!hasRope) return;

        attachmentAtRest = new RopeRestPose(ropeAttachment);
        hangingAtRest = new RopeRestPose(hangingRope);
        Vector3 knot = ropeParent.InverseTransformPoint(ringKnot.position);
        Vector3 span = attachmentAtRest.Rotation * (Vector3.up * attachmentAtRest.Scale.y);
        Vector3 a = attachmentAtRest.Position - span;
        Vector3 b = attachmentAtRest.Position + span;
        bool aIsAnchor = (a - knot).sqrMagnitude >= (b - knot).sqrMagnitude;
        ropeAnchor = aIsAnchor ? a : b;
        restElbow = aIsAnchor ? b : a;
        float total = attachmentAtRest.Scale.y + hangingAtRest.Scale.y;
        elbowFraction = total > 0f ? attachmentAtRest.Scale.y / total : 0.5f;
    }

    public void SetProgress(float progress)
    {
        Progress = progress;
        // 拉环向炮尾移动并稍微抬起。
        ring.localPosition = restRingPosition + (Vector3.back + Vector3.up * 0.28f) * (visiblePullTravel * progress);
        if (!hasRope) return;

        if (progress <= 0f)
        {
            attachmentAtRest.Restore(ropeAttachment);
            hangingAtRest.Restore(hangingRope);
            return;
        }

        Vector3 knot = ropeParent.InverseTransformPoint(ringKnot.position);
        Vector3 tautElbow = Vector3.Lerp(ropeAnchor, knot, elbowFraction);
        Vector3 elbow = Vector3.Lerp(restElbow, tautElbow, progress);
        RopeStretch.Apply(ropeAttachment, ropeParent.TransformPoint(ropeAnchor), ropeParent.TransformPoint(elbow));
        RopeStretch.Apply(hangingRope, ropeParent.TransformPoint(elbow), ropeParent.TransformPoint(knot));
    }

    public void StartReturn() => IsReturning = Progress > 0f;

    public void CancelReturn() => IsReturning = false;

    /// <summary>松手后把拉环和绳子收回去。</summary>
    public void Tick(float deltaTime)
    {
        if (!IsReturning) return;
        float step = deltaTime / Mathf.Max(0.01f, returnDuration);
        SetProgress(Mathf.MoveTowards(Progress, 0f, step));
        IsReturning = Progress > 0f;
    }

    public void Reset()
    {
        SetProgress(0f);
        IsReturning = false;
    }
}

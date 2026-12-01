using UnityEngine;

/// <summary>把原型圆柱绳段拉伸到两点之间。圆柱本地 Y 轴长度为 2。</summary>
public static class RopeStretch
{
    public static void Apply(Transform rope, Vector3 from, Vector3 to)
    {
        Vector3 localFrom = rope.parent.InverseTransformPoint(from);
        Vector3 localTo = rope.parent.InverseTransformPoint(to);
        Vector3 direction = localTo - localFrom;
        rope.localPosition = (localFrom + localTo) * 0.5f;
        if (direction.sqrMagnitude > 0.000001f)
            rope.localRotation = Quaternion.FromToRotation(Vector3.up, direction);
        Vector3 scale = rope.localScale;
        scale.y = direction.magnitude * 0.5f;
        rope.localScale = scale;
    }
}

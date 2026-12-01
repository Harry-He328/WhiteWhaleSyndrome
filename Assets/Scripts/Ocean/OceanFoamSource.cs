using UnityEngine;

/// <summary>Optional waterline and emission settings for an object detected by the water.</summary>
[DisallowMultipleComponent]
public sealed class OceanFoamSource : MonoBehaviour
{
    [SerializeField] private bool emitOnMotion = true;
    [SerializeField, Range(0f, 2f)] private float strength = 1f;
    [SerializeField] private bool overrideBounds;
    [SerializeField] private Bounds waterlineBounds = new Bounds(Vector3.zero, Vector3.one);
    private float pendingBurst;

    internal bool EmitOnMotion => emitOnMotion;
    internal float Strength => strength;
    internal bool OverrideBounds => overrideBounds;
    internal Bounds WaterlineBounds => waterlineBounds;

    /// <summary>Adds a burst when the object next contacts the surface.</summary>
    public void Burst(float amount = 1f) => pendingBurst = Mathf.Max(pendingBurst, Mathf.Clamp01(amount));

    internal float TakeBurst()
    {
        float burst = pendingBurst;
        pendingBurst = 0f;
        return burst;
    }

    private void OnDisable() => pendingBurst = 0f;
}

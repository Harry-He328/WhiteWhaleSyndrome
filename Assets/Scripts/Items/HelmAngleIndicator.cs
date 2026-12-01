using UnityEngine;

/// <summary>桌沿上的舵角表：指针跟随船舵当前角度，正中刻度表示回正。只读取舵角，不参与操作。</summary>
[DisallowMultipleComponent]
public class HelmAngleIndicator : MonoBehaviour
{
    [SerializeField] private ShipHelm helm;
    [SerializeField] private Transform needle;
    [Tooltip("满舵时指针偏离正中的角度。")]
    [SerializeField, Range(10f, 90f)] private float needleSweep = 70f;

    private Quaternion needleRest;

    private void Awake()
    {
        if (needle != null) needleRest = needle.localRotation;
    }

    private void LateUpdate()
    {
        if (helm == null || needle == null) return;
        float ratio = helm.WheelAngle / Mathf.Max(1f, helm.MaxWheelAngle);
        // 从操作者一侧看，舵向右打，指针向右偏。
        needle.localRotation = needleRest * Quaternion.AngleAxis(ratio * needleSweep, Vector3.up);
    }
}

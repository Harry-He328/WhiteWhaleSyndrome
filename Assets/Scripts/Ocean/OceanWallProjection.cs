using UnityEngine;

/// <summary>把远处海面的画面投影到墙上。相机与投影面都在 prefab 上，这里只负责摆位与开关。</summary>
[DisallowMultipleComponent]
public sealed class OceanWallProjection : MonoBehaviour
{
    [SerializeField] private OceanRoomBridge ocean;
    [Tooltip("相机与投影面都在这个 prefab 上。")]
    [SerializeField] private GameObject projectionPrefab;
    [SerializeField, Range(20f, 70f)] private float oceanFieldOfView = 40f;
    [SerializeField, Min(1f)] private float oceanCameraDistance = 29f;
    [SerializeField, Range(25f, 80f)] private float oceanLookDownAngle = 48f;
    [SerializeField, Min(0f)] private float oceanLookAhead = 3f;

    private GameObject instance;
    private Camera oceanCamera;
    private MeshRenderer wallImage;
    private OceanShipReflection shipReflection;

    private void OnEnable()
    {
        if (ocean == null || projectionPrefab == null) return;

        instance = Instantiate(projectionPrefab, transform);
        oceanCamera = instance.GetComponentInChildren<Camera>(true);
        wallImage = instance.GetComponentInChildren<MeshRenderer>(true);
        if (oceanCamera != null) oceanCamera.enabled = false;
        if (wallImage != null) wallImage.enabled = false;
    }

    private void LateUpdate()
    {
        if (oceanCamera == null) return;

        Transform ship = ocean != null && ocean.Ship != null ? ocean.Ship.transform : null;
        if (ship != null)
        {
            if (shipReflection == null && ocean.Display != null && ocean.Display.SourceRoot != null)
            {
                shipReflection = ocean.Display.SourceRoot.GetComponentInChildren<OceanShipReflection>();
                if (shipReflection != null) shipReflection.SetProjectionCamera(oceanCamera);
            }

            oceanCamera.fieldOfView = oceanFieldOfView;
            float heading = ship.eulerAngles.y;
            Vector3 course = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
            Vector3 focus = ship.position + course * oceanLookAhead;
            Quaternion angle = Quaternion.Euler(oceanLookDownAngle, heading, 0f);
            oceanCamera.transform.SetPositionAndRotation(
                focus - (angle * Vector3.forward) * oceanCameraDistance,
                angle);
        }

        oceanCamera.enabled = ship != null;
        if (wallImage != null) wallImage.enabled = ship != null;
    }

    private void OnDisable()
    {
        if (shipReflection != null) shipReflection.SetProjectionCamera(null);
        shipReflection = null;

        if (instance != null) Destroy(instance);
        instance = null;
        oceanCamera = null;
        wallImage = null;
    }
}


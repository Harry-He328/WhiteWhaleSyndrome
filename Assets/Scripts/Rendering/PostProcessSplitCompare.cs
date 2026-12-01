using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WhiteWhale.Rendering
{
    /// <summary>
    /// 左右分屏对比两套后处理。左边是主摄像机原有的后处理，右边是 compareProfile。
    /// 运行时复制一台对比摄像机，与主摄像机同位置、同视角，只渲染屏幕右侧那一部分视野，
    /// 两边拼起来是同一个画面。两台摄像机用 Volume 图层区分各自看到哪套后处理。
    /// 对比摄像机和对比 Volume 都在运行时创建，关闭对比或停止播放时清理，不改动场景里的设置。
    /// </summary>
    public sealed class PostProcessSplitCompare : MonoBehaviour
    {
        [Tooltip("左半边使用的摄像机，留空时用 Camera.main。")]
        [SerializeField] private Camera sourceCamera;
        [Tooltip("右半边使用的后处理配置。")]
        [SerializeField] private VolumeProfile compareProfile;
        [Tooltip("对比 Volume 所在的图层。主摄像机看不到这个图层上的 Volume，对比摄像机只看这个图层。")]
        [SerializeField] private string compareLayerName = "PostProcessCompare";
        [SerializeField] private bool compareEnabled = true;
        [Tooltip("分割线位置，占屏幕宽度的比例。")]
        [SerializeField, Range(0.1f, 0.9f)] private float split = 0.5f;
        [SerializeField] private bool showDivider = true;
        [SerializeField] private string leftLabel = "原后处理";
        [SerializeField] private string rightLabel = "胶片";

        private Camera compareCamera;
        private GameObject compareVolumeObject;
        private UniversalAdditionalCameraData sourceData;
        private LayerMask sourceOriginalMask;
        private int compareLayer = -1;
        private bool applied;

        private void OnEnable()
        {
            if (!Application.isPlaying)
                return;
            compareLayer = LayerMask.NameToLayer(compareLayerName);
            if (compareLayer < 0)
            {
                Debug.LogWarning($"[PostProcessSplitCompare] 找不到图层 {compareLayerName}，分屏对比未启用。");
                return;
            }
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            if (compareEnabled)
                Apply();
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            Remove();
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.f8Key.wasPressedThisFrame || compareLayer < 0)
                return;
            compareEnabled = !compareEnabled;
            if (compareEnabled) Apply(); else Remove();
        }

        private void Apply()
        {
            if (applied)
                return;
            if (sourceCamera == null)
                sourceCamera = Camera.main;
            if (sourceCamera == null || compareProfile == null)
            {
                Debug.LogWarning("[PostProcessSplitCompare] 缺少主摄像机或对比用的后处理配置，分屏对比未启用。");
                return;
            }

            // 主摄像机不再看对比图层上的 Volume。
            sourceData = sourceCamera.GetUniversalAdditionalCameraData();
            sourceOriginalMask = sourceData.volumeLayerMask;
            sourceData.volumeLayerMask = sourceOriginalMask & ~(1 << compareLayer);

            // 对比 Volume：全局，只放在对比图层上。
            compareVolumeObject = new GameObject("Post Process Compare Volume") { hideFlags = HideFlags.DontSave };
            compareVolumeObject.layer = compareLayer;
            Volume volume = compareVolumeObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100f;
            volume.sharedProfile = compareProfile;

            // 对比摄像机：复制主摄像机的设置，排在主摄像机之后渲染，只看对比图层上的 Volume。
            var cameraObject = new GameObject("Post Process Compare Camera") { hideFlags = HideFlags.DontSave };
            compareCamera = cameraObject.AddComponent<Camera>();
            compareCamera.CopyFrom(sourceCamera);
            compareCamera.depth = sourceCamera.depth + 1f;
            compareCamera.targetTexture = null;
            UniversalAdditionalCameraData compareData = compareCamera.GetUniversalAdditionalCameraData();
            compareData.renderPostProcessing = true;
            compareData.antialiasing = sourceData.antialiasing;
            compareData.antialiasingQuality = sourceData.antialiasingQuality;
            compareData.renderShadows = sourceData.renderShadows;
            compareData.volumeLayerMask = 1 << compareLayer;

            applied = true;
        }

        private void Remove()
        {
            if (!applied)
                return;
            if (sourceData != null)
                sourceData.volumeLayerMask = sourceOriginalMask;
            if (compareCamera != null)
                Destroy(compareCamera.gameObject);
            if (compareVolumeObject != null)
                Destroy(compareVolumeObject);
            compareCamera = null;
            compareVolumeObject = null;
            applied = false;
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (!applied || camera != compareCamera || sourceCamera == null)
                return;

            // 在渲染前同步，确保拿到 Cinemachine 本帧算好的主摄像机位置。
            Transform from = sourceCamera.transform;
            compareCamera.transform.SetPositionAndRotation(from.position, from.rotation);
            compareCamera.fieldOfView = sourceCamera.fieldOfView;
            compareCamera.nearClipPlane = sourceCamera.nearClipPlane;
            compareCamera.farClipPlane = sourceCamera.farClipPlane;
            compareCamera.cullingMask = sourceCamera.cullingMask;

            // 只渲染屏幕 split 到右边缘那一段，投影裁成主摄像机视野的对应部分，两边拼起来是同一个画面。
            compareCamera.rect = new Rect(split, 0f, 1f - split, 1f);
            float near = sourceCamera.nearClipPlane;
            float top = near * Mathf.Tan(sourceCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float halfWidth = top * sourceCamera.aspect;
            float left = -halfWidth + 2f * halfWidth * split;
            compareCamera.projectionMatrix = Matrix4x4.Frustum(left, halfWidth, -top, top, near, sourceCamera.farClipPlane);
        }

        private void OnGUI()
        {
            if (!applied || !showDivider)
                return;
            float x = Screen.width * split;
            Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.85f);
            GUI.DrawTexture(new Rect(x - 1f, 0f, 2f, Screen.height), Texture2D.whiteTexture);
            GUI.color = previous;

            var style = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold };
            style.normal.textColor = Color.white;
            GUI.Label(new Rect(16f, 12f, 300f, 30f), leftLabel, style);
            style.alignment = TextAnchor.UpperRight;
            GUI.Label(new Rect(Screen.width - 316f, 12f, 300f, 30f), rightLabel + "    （F8 开关对比）", style);
        }
    }
}

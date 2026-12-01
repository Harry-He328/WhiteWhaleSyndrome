using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>One display window: draws shared ocean meshes at tabletop scale, without cloning simulation objects.</summary>
[ExecuteAlways, DisallowMultipleComponent]
public sealed class OceanTableDisplay : MonoBehaviour
{
    [SerializeField] private string oceanScene = "Ocean";
    [SerializeField] private Transform sourceRoot;
    [SerializeField] private Vector2 windowSize = new Vector2(2f, 2f);
    [SerializeField, Min(0.0001f)] private float displayScale = 0.05f;
    [SerializeField] private Vector2 oceanCenter;
    [Tooltip("开启：海跟着船滚动，船始终在桌子正中。关闭：桌面是一块固定海域，以船的出发位置为中心，船在上面移动。")]
    [SerializeField] private bool followPlayerShip;
    [Tooltip("把细节水面之外的远海也画到桌上。海域比细节水面大时（通常是关闭滚动、比例较小时）需要开启，否则桌面边缘没有水。")]
    [SerializeField] private bool drawFarSurface;
    [SerializeField] private bool drawOnTable = true;
    [Tooltip("海面朝玩家倾斜的角度：远端抬起。0 为水平桌面。绕窗口中心旋转，摆放时自行抬高位置。")]
    [SerializeField, Range(0f, 30f)] private float tiltDegrees;
    [Tooltip("桌面上的海（水面、船、物件）所属的渲染层。房间里的灯不包含这一层，就照不到海；给海单独打的主光只开这一层。")]
    [SerializeField] private RenderingLayerMask tableRenderingLayers = RenderingLayerMask.defaultRenderingLayerMask;
    private Transform trackedShip;
    private OceanSurface oceanSurface;
    private readonly List<MeshFilter> filters = new List<MeshFilter>();
    private readonly Dictionary<Material, Material> materials = new Dictionary<Material, Material>();
    private readonly List<Material> sourceMaterials = new List<Material>();
    private float nextRefresh;
    public int SubmittedMeshes { get; private set; }
    public int CulledMeshes { get; private set; }
    public Transform SourceRoot => sourceRoot;
    public float WindowArea => windowSize.x * windowSize.y;

    /// <summary>把桌面上的一点限制在海域窗口内，margin 是离窗口边缘至少保留的距离。</summary>
    public Vector3 ClampToWindow(Vector3 point, float margin = 0f)
    {
        Quaternion rotation = WindowRotation;
        Vector3 local = Quaternion.Inverse(rotation) * (point - transform.position);
        float halfX = Mathf.Max(0f, windowSize.x * 0.5f - margin);
        float halfZ = Mathf.Max(0f, windowSize.y * 0.5f - margin);
        local.x = Mathf.Clamp(local.x, -halfX, halfX);
        local.z = Mathf.Clamp(local.z, -halfZ, halfZ);
        return transform.position + rotation * local;
    }
    private Item highlightedItem;
    [SerializeField, Tooltip("高亮它时用的材质，做成资产在 Inspector 指定。")]
    private Material highlightMaterial;
    private MaterialPropertyBlock waterProperties;

    /// <summary>窗口朝向：只取水平朝向，再按倾斜角把远端抬起。</summary>
    private Quaternion WindowRotation =>
        Quaternion.Euler(0f, transform.eulerAngles.y, 0f) * Quaternion.Euler(-tiltDegrees, 0f, 0f);

    public Matrix4x4 DisplayMatrix
    {
        get
        {
            Vector2 center = oceanCenter;
            if (followPlayerShip && trackedShip != null && sourceRoot != null)
            { Vector3 p = sourceRoot.InverseTransformPoint(trackedShip.position); center = new Vector2(p.x, p.z); }
            return Matrix4x4.TRS(transform.position, WindowRotation, Vector3.one)
                * Matrix4x4.Scale(Vector3.one * Mathf.Max(0.0001f, displayScale))
                * Matrix4x4.Translate(new Vector3(-center.x, 0f, -center.y))
                * (sourceRoot != null ? sourceRoot.worldToLocalMatrix : Matrix4x4.identity);
        }
    }

    public bool ContainsDisplayPoint(Vector3 point)
    {
        Vector3 local = Quaternion.Inverse(WindowRotation) * (point - transform.position);
        return Mathf.Abs(local.x) <= windowSize.x * 0.5f && Mathf.Abs(local.z) <= windowSize.y * 0.5f;
    }

    public void HighlightItem(Item item) => highlightedItem = item;

    private void OnEnable() => OceanVisualEvents.Changed += OnVisualsChanged;

    private void OnVisualsChanged(Scene scene)
    {
        if (sourceRoot != null && sourceRoot.gameObject.scene == scene) RefreshSources();
    }

    public void Bind(Transform root)
    {
        sourceRoot = root;
        oceanSurface = root != null ? root.GetComponentInChildren<OceanSurface>(true) : null;
        var ship = root != null ? root.GetComponentInChildren<ShipMovement>() : null;
        trackedShip = ship != null ? ship.transform : null;

        // 不滚动时，固定海域以船的出发位置为中心。
        if (!followPlayerShip && trackedShip != null && Application.isPlaying)
        {
            Vector3 start = root.InverseTransformPoint(trackedShip.position);
            oceanCenter = new Vector2(start.x, start.z);
        }
        if (drawFarSurface && oceanSurface != null && Application.isPlaying)
            oceanSurface.SetFarSurfaceVisible(true);
        RefreshSources();
    }

    private IEnumerator Start()
    {
        if (!Application.isPlaying) yield break;
        Scene scene = SceneManager.GetSceneByName(oceanScene);
        if (!scene.isLoaded)
        {
            if (!Application.CanStreamedLevelBeLoaded(oceanScene))
            {
                Debug.LogError("Ocean scene must be enabled in Build Settings.", this);
                yield break;
            }
            yield return SceneManager.LoadSceneAsync(oceanScene, LoadSceneMode.Additive);
            scene = SceneManager.GetSceneByName(oceanScene);
        }
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.GetComponentInChildren<OceanSurface>(true) != null)
                Bind(root.transform);
            if (root.name == "Preview") root.SetActive(false);
        }
    }

    private void RefreshSources()
    {
        filters.Clear();
        if (sourceRoot != null) sourceRoot.GetComponentsInChildren(false, filters);
        nextRefresh = Time.realtimeSinceStartup + 1f;
    }

    private Material DisplayMaterial(Material original)
    {
        if (original == null) return null;
        if (materials.TryGetValue(original, out Material result)) return result;
        if (original.shader.name == "WhiteWhale/Ocean Water")
        {
            result = new Material(original) { name = original.name + " (Table Display)", hideFlags = HideFlags.HideAndDontSave };
            result.SetFloat("_TableClip", 1f);
            materials.Add(original, result);
            return result;
        }
        Shader shader = Shader.Find("WhiteWhale/Clipped Lit");
        if (shader == null) return null;
        result = new Material(shader) { name = original.name + " (Table Display)", hideFlags = HideFlags.HideAndDontSave };
        // Prototype supports opaque static mesh materials. Special shaders require explicit adapters.
        string[] colors = { "_BaseColor", "_SpecColor", "_EmissionColor" };
        foreach (string key in colors) if (original.HasProperty(key)) result.SetColor(key, original.GetColor(key));
        if (original.HasProperty("_Smoothness")) result.SetFloat("_Smoothness", original.GetFloat("_Smoothness"));
        if (original.HasProperty("_BaseMap"))
        {
            result.SetTexture("_BaseMap", original.GetTexture("_BaseMap"));
            result.SetTextureScale("_BaseMap", original.GetTextureScale("_BaseMap"));
            result.SetTextureOffset("_BaseMap", original.GetTextureOffset("_BaseMap"));
        }
        materials.Add(original, result);
        return result;
    }

    private void LateUpdate()
    {
        SubmittedMeshes = CulledMeshes = 0;
        if (sourceRoot == null || !drawOnTable) return;
        if (followPlayerShip && trackedShip != null)
        {
            Vector3 center = sourceRoot.InverseTransformPoint(trackedShip.position);
            oceanCenter = new Vector2(center.x, center.z);
        }
        if (Time.realtimeSinceStartup >= nextRefresh) RefreshSources();
        float scale = Mathf.Max(0.0001f, displayScale);
        Vector2 half = new Vector2(Mathf.Max(0.001f, windowSize.x), Mathf.Max(0.001f, windowSize.y)) * 0.5f;
        // Window stays unscaled; its Transform supplies center and yaw, tiltDegrees supplies the slope.
        Quaternion yaw = WindowRotation;
        Matrix4x4 table = Matrix4x4.TRS(transform.position, yaw, Vector3.one);
        Matrix4x4 mapping = DisplayMatrix;
        Shader.SetGlobalVector("_OceanRegionCenter", transform.position);
        Shader.SetGlobalVector("_OceanRegionAxisX", yaw * Vector3.right * half.x);
        Shader.SetGlobalVector("_OceanRegionAxisZ", yaw * Vector3.forward * half.y);
        Shader.SetGlobalFloat("_OceanRegionClip", 1f);
        foreach (MeshFilter filter in filters)
        {
            if (filter == null || !filter.gameObject.activeInHierarchy || filter.sharedMesh == null) continue;
            if (!drawFarSurface && oceanSurface != null && oceanSurface.IsFarSurface(filter.transform)) continue;
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null || !renderer.enabled) continue;
            Matrix4x4 matrix = mapping * filter.transform.localToWorldMatrix;
            Matrix4x4 local = table.inverse * matrix;
            Bounds b = filter.sharedMesh.bounds;
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = local.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                min = Vector2.Min(min, new Vector2(p.x, p.z));
                max = Vector2.Max(max, new Vector2(p.x, p.z));
            }
            if (min.x > half.x || max.x < -half.x || min.y > half.y || max.y < -half.y)
            { CulledMeshes++; continue; }
            renderer.GetSharedMaterials(sourceMaterials);
            for (int sub = 0; sub < Mathf.Min(filter.sharedMesh.subMeshCount, sourceMaterials.Count); sub++)
            {
                Material material = DisplayMaterial(sourceMaterials[sub]);
                if (material == null) continue;
                if (highlightedItem != null && filter.transform.IsChildOf(highlightedItem.transform))
                {
                    // 高亮材质由 Inspector 指定，不再运行时创建。
                    material = highlightMaterial;
                }
                var parameters = new RenderParams(material) { layer = gameObject.layer,
                    renderingLayerMask = tableRenderingLayers.value,
                    shadowCastingMode = ShadowCastingMode.On, receiveShadows = true };
                if (material.shader.name == "WhiteWhale/Ocean Water")
                {
                    waterProperties ??= new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(waterProperties);
                    parameters.matProps = waterProperties;
                    parameters.shadowCastingMode = ShadowCastingMode.Off;
                }
                Graphics.RenderMesh(parameters, filter.sharedMesh, sub, matrix);
                SubmittedMeshes++;
            }
        }
    }

    private void OnDisable()
    {
        OceanVisualEvents.Changed -= OnVisualsChanged;
        Shader.SetGlobalFloat("_OceanRegionClip", 0f);
        foreach (Material material in materials.Values)
            if (Application.isPlaying) Destroy(material); else DestroyImmediate(material);
        materials.Clear();
        // 高亮材质是资产，不能在这里销毁。
        highlightedItem = null;
        filters.Clear();
    }
}

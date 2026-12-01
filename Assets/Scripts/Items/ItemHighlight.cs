using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 只负责轮廓显示，不决定物件能否交互。支持一个 SpriteRenderer 或 MeshRenderer 外观。
/// 轮廓材质与描边 prefab 都是资产，这里只负责切换。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Item))]
public class ItemHighlight : MonoBehaviour
{
    [SerializeField] private Material spriteOutlineMaterial;
    [SerializeField] private Material meshOutlineMaterial;
    [SerializeField] private GameObject meshOutlinePrefab;

    private SpriteRenderer spriteRenderer;
    private Material originalSpriteMaterial;
    private MaterialPropertyBlock spriteProperties;
    private GameObject meshOutline;

    public void SetHighlighted(bool highlighted)
    {
        if (highlighted && !isActiveAndEnabled)
        {
            return;
        }

        if (highlighted && spriteRenderer == null && meshOutline == null)
        {
            CreateOutline();
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.sharedMaterial = highlighted ? spriteOutlineMaterial : originalSpriteMaterial;
            spriteRenderer.SetPropertyBlock(highlighted ? spriteProperties : null);
        }

        if (meshOutline != null)
        {
            meshOutline.SetActive(highlighted);
        }
    }

    private void CreateOutline()
    {
        Item item = GetComponent<Item>();
        Renderer appearance = item.appearance != null ? item.appearance : GetComponentInChildren<Renderer>();
        if (appearance == null || !appearance.enabled)
        {
            return;
        }

        if (appearance is SpriteRenderer sprite && spriteOutlineMaterial != null)
        {
            if (sprite.sprite == null)
            {
                return;
            }

            spriteRenderer = sprite;
            originalSpriteMaterial = sprite.sharedMaterial;
            spriteProperties = new MaterialPropertyBlock();
            spriteProperties.SetVector("_SpriteUVRect", SpriteUvRect(sprite));
            return;
        }

        MeshFilter source = appearance.GetComponent<MeshFilter>();
        if (!(appearance is MeshRenderer) || source == null || source.sharedMesh == null ||
            meshOutlineMaterial == null || meshOutlinePrefab == null)
        {
            return;
        }

        // 显示用子物体没有碰撞体，不参与射线或物件交互。
        meshOutline = Instantiate(meshOutlinePrefab, appearance.transform);
        meshOutline.name = "Interaction Outline";
        meshOutline.layer = appearance.gameObject.layer;
        meshOutline.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

        MeshFilter filter = meshOutline.GetComponent<MeshFilter>();
        if (filter != null) filter.sharedMesh = source.sharedMesh;

        MeshRenderer outlineRenderer = meshOutline.GetComponent<MeshRenderer>();
        if (outlineRenderer != null)
        {
            var materials = new Material[source.sharedMesh.subMeshCount];
            for (int i = 0; i < materials.Length; i++)
            {
                materials[i] = meshOutlineMaterial;
            }

            outlineRenderer.sharedMaterials = materials;
            outlineRenderer.shadowCastingMode = ShadowCastingMode.Off;
            outlineRenderer.receiveShadows = false;

            var properties = new MaterialPropertyBlock();
            properties.SetVector("_MeshCenter", source.sharedMesh.bounds.center);
            outlineRenderer.SetPropertyBlock(properties);
        }

        meshOutline.SetActive(false);
    }

    // 只采样 sprite 自己在图集里的范围，避免相邻图片影响轮廓。
    private static Vector4 SpriteUvRect(SpriteRenderer sprite)
    {
        Vector2 min = new Vector2(1f, 1f);
        Vector2 max = Vector2.zero;
        foreach (Vector2 uv in sprite.sprite.uv)
        {
            min = Vector2.Min(min, uv);
            max = Vector2.Max(max, uv);
        }

        return new Vector4(min.x, min.y, max.x, max.y);
    }

    private void OnDisable()
    {
        SetHighlighted(false);
    }

    private void OnDestroy()
    {
        if (meshOutline != null)
        {
            Destroy(meshOutline);
        }
    }
}


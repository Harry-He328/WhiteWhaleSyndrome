using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 炮弹在桌面上的可见外观：复制真实炮弹的网格与材质，跟随它在桌子上的映射位置。
/// 拖尾和光在 prefab 上配置，这里只负责摆位。
/// </summary>
public sealed class ProjectileTableView : MonoBehaviour
{
    private readonly List<Renderer> copies = new List<Renderer>();
    private readonly List<Transform> sources = new List<Transform>();
    private CannonProjectile target;
    private OceanTableDisplay display;
    private float sizeBoost = 1f;

    public void Initialize(CannonProjectile projectile, OceanTableDisplay tableDisplay, float boost)
    {
        target = projectile;
        display = tableDisplay;
        sizeBoost = Mathf.Max(0.01f, boost);

        foreach (MeshRenderer source in projectile.GetComponentsInChildren<MeshRenderer>(false))
        {
            MeshFilter filter = source.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) continue;

            var copy = new GameObject(source.name);
            copy.transform.SetParent(transform, false);
            copy.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;

            MeshRenderer renderer = copy.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = source.sharedMaterials;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            sources.Add(source.transform);
            copies.Add(renderer);

            // 桌面显示系统会把真实炮弹重绘一次，会和代理重复，这里只保留代理。
            source.enabled = false;
        }
    }

    private void LateUpdate()
    {
        if (target == null)
        {
            Destroy(gameObject);
            return;
        }

        if (display == null || display.SourceRoot == null) return;

        Matrix4x4 table = display.DisplayMatrix;
        transform.position = table.MultiplyPoint3x4(target.transform.position);

        for (int i = 0; i < copies.Count; i++)
        {
            Transform source = sources[i];
            if (source == null) continue;

            Matrix4x4 world = table * source.localToWorldMatrix;
            Transform copy = copies[i].transform;
            copy.SetPositionAndRotation(world.GetColumn(3), world.rotation);
            copy.localScale = world.lossyScale * sizeBoost;
        }
    }
}



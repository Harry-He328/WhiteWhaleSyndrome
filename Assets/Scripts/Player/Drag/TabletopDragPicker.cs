using UnityEngine;

/// <summary>从视线里挑出最近的可拖拽装置。</summary>
public static class TabletopDragPicker
{
    public static ITabletopDragDevice Pick(
        Ray ray, float reach, LayerMask mask, Transform player, bool skipPlayer, out Collider collider)
    {
        collider = null;
        ITabletopDragDevice picked = null;
        float nearestDistance = float.PositiveInfinity;

        foreach (RaycastHit hit in Physics.RaycastAll(ray, reach, mask, QueryTriggerInteraction.Collide))
        {
            if (skipPlayer && hit.collider.transform.IsChildOf(player)) continue;
            ITabletopDragDevice device = hit.collider.GetComponentInParent<ITabletopDragDevice>();
            if (device == null || !device.CanOperate) continue;
            if (hit.distance >= nearestDistance) continue;

            nearestDistance = hit.distance;
            picked = device;
            collider = hit.collider;
        }

        return picked;
    }
}

/// <summary>
/// 物件交互的统一入口。各条规则的具体效果写在各自的脚本里。
/// </summary>
public static class ItemInteraction
{
    public static event System.Action<PlayerPickup, UnityEngine.GameObject, UnityEngine.GameObject, UnityEngine.Vector3> Succeeded;
    public static bool CanInteract(PlayerPickup pickup, Item heldItem, ItemUseTarget target)
    {
        if (heldItem == null || heldItem == target.Item) return false;
        foreach (var component in heldItem.GetComponents<UnityEngine.MonoBehaviour>())
            if (component.isActiveAndEnabled && component is IItemUseRule rule && rule.CanUse(pickup, target)) return true;
        return target.Item != null && CaptureAnimalInteraction.CanInteract(pickup, heldItem, target.Item);
    }

    public static bool TryInteract(PlayerPickup pickup, Item heldItem, ItemUseTarget target)
    {
        if (heldItem == null || heldItem == target.Item) return false;
        var used = heldItem.gameObject;
        var receiver = target.Item != null ? target.Item.gameObject : target.Surface != null ? target.Surface.gameObject : null;
        bool success = Apply(pickup, heldItem, target);
        if (success) Succeeded?.Invoke(pickup, used, receiver, target.Point);
        return success;
    }

    private static bool Apply(PlayerPickup pickup, Item heldItem, ItemUseTarget target)
    {
        foreach (var component in heldItem.GetComponents<UnityEngine.MonoBehaviour>())
            if (component.isActiveAndEnabled && component is IItemUseRule rule && rule.CanUse(pickup, target))
                return rule.TryUse(pickup, target);
        return target.Item != null && CaptureAnimalInteraction.TryInteract(pickup, heldItem, target.Item);
    }

    public static bool TryInteract(PlayerPickup pickup, Item heldItem, Item target)
    {
        return target != null && TryInteract(pickup, heldItem,
            new ItemUseTarget(target, target.transform.position, UnityEngine.Vector3.up));
    }
}

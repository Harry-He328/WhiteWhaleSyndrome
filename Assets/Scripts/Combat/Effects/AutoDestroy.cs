using UnityEngine;

/// <summary>寿命到了就销毁，给一次性的粒子 prefab 用。</summary>
public sealed class AutoDestroy : MonoBehaviour
{
    [SerializeField, Min(0.05f)] private float lifetime = 2.5f;

    private void Start() => Destroy(gameObject, lifetime);
}

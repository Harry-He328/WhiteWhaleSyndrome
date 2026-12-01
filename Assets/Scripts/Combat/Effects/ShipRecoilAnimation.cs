using UnityEngine;

/// <summary>按开火舷侧播放本船的后坐动画，同一帧的齐射只触发一次。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Animator), typeof(Rigidbody))]
public sealed class ShipRecoilAnimation : MonoBehaviour
{
    private static readonly int PortFire = Animator.StringToHash("Base Layer.PortFire");
    private static readonly int StarboardFire = Animator.StringToHash("Base Layer.StarboardFire");

    private Animator animator;
    private Rigidbody ship;
    private int broadside;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        ship = GetComponent<Rigidbody>();
    }

    private void OnEnable() => CannonFireEvents.Fired += OnFired;

    private void OnDisable()
    {
        CannonFireEvents.Fired -= OnFired;
        broadside = 0;
    }

    private void OnFired(Cannon cannon, CannonProjectile projectile)
    {
        if (projectile.Owner != ship) return;

        float side = Vector3.Dot(cannon.transform.forward, transform.right);
        if (side > 0.5f) broadside++;
        if (side < -0.5f) broadside--;
    }

    private void LateUpdate()
    {
        if (broadside == 0) return;

        animator.Play(broadside > 0 ? StarboardFire : PortFire, 0, 0f);
        broadside = 0;
    }
}

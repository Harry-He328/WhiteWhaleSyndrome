using System;

/// <summary>开炮与命中的广播点。武器逻辑只管发出，表现层自己订阅。</summary>
public static class CannonFireEvents
{
    public static event Action<Cannon, CannonProjectile> Fired;
    public static event Action<ProjectileImpact> Impacted;

    public static void RaiseFired(Cannon cannon, CannonProjectile projectile) => Fired?.Invoke(cannon, projectile);

    public static void RaiseImpacted(ProjectileImpact impact) => Impacted?.Invoke(impact);
}

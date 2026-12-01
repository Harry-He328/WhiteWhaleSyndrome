using UnityEngine;

namespace WhiteWhale.Encounters
{
    /// <summary>
    /// 巨人寻羊：一只巨羊。所有逐帧玩法都在这里，流程只需要「允许捕获」并等待计数。
    /// 委托前：船靠近就潜走换位。委托后：揭晓性情。温顺的碰船即捕获；暴走的持续掀浪，
    /// 撑过暴走后有一段温顺窗口可捕获，错过则再次暴走。同一只羊命中船达到次数会掀翻船。
    /// </summary>
    [AddComponentMenu("遭遇/巨人寻羊/巨羊")]
    public sealed class GiantSheepPiece : FlowPiece
    {
        private enum Mood { Drifting, Hidden, Tame, Raging, Calm, Caught }

        [Header("委托前")]
        [SerializeField, Min(0), Tooltip("船靠近到这个距离，羊潜走换位。")] private float fleeDistance = 12f;
        [SerializeField, Min(1), Tooltip("换位范围：以遭遇中心为圆心的半径。")] private float roamRadius = 60f;
        [SerializeField, Min(0), Tooltip("换位后与其他羊至少相隔的距离。")] private float spacing = 10f;

        [Header("揭晓")]
        [SerializeField, Tooltip("暂代金箍：允许捕获后，船进入揭晓距离就揭晓。接入金箍后关闭，由金箍调用「揭晓」。")]
        private bool revealOnApproach = true;
        [SerializeField, Min(0)] private float revealDistance = 25f;
        [SerializeField, Range(0, 1)] private float tameChance = .55f;

        [Header("捕获与暴走")]
        [SerializeField, Min(0), Tooltip("温顺时，船碰到羊的距离。")] private float contactDistance = 4f;
        [SerializeField, Min(0.1f)] private float rageSeconds = 20f;
        [SerializeField, Min(0.1f)] private float calmSeconds = 5f;
        [SerializeField, Min(0.1f)] private float waveInterval = 4f;
        [SerializeField, Min(0.1f), Tooltip("海浪从发动到抵达的时间。")] private float waveTravelSeconds = 2f;
        [SerializeField, Min(0.1f), Tooltip("海浪抵达时，船在这个半径内就被击中。")] private float waveRadius = 5f;
        [SerializeField, Min(1)] private int hitsToCapsize = 3;
        [SerializeField, Tooltip("可选。海浪的外观，生成后从羊移动到落点。")] private GameObject wavePrefab;

        private Mood mood = Mood.Drifting;
        private float timer, nextWave;
        private int hits;
        private bool waveIncoming, blocked;
        private Vector3 waveTarget;
        private float waveArrives;
        private GameObject wave;

        public override string KindLabel => "巨羊";

        protected override void Define(PieceDefinition piece)
        {
            piece.Command("允许捕获", () => { if (mood == Mood.Drifting) mood = Mood.Hidden; });
            piece.Command("揭晓", Reveal);
            piece.Command("格挡海浪", () => { if (waveIncoming) blocked = true; });
            piece.Event("揭晓为温顺");
            piece.Event("开始暴走");
            piece.Event("船被击中");
            piece.Event("掀翻了船");
            piece.Event("被捕获");
        }

        private float ShipDistance(out Transform ship)
        {
            ship = Ship;
            if (ship == null) return float.PositiveInfinity;
            Vector3 offset = ship.position - transform.position;
            offset.y = 0;
            return offset.magnitude;
        }

        private void Update()
        {
            float distance = ShipDistance(out var ship);
            if (ship == null) return;
            switch (mood)
            {
                case Mood.Drifting:
                    if (distance <= fleeDistance) Relocate();
                    break;
                case Mood.Hidden:
                    if (revealOnApproach && distance <= revealDistance) Reveal();
                    break;
                case Mood.Tame:
                case Mood.Calm:
                    if (distance <= contactDistance) { Catch(); break; }
                    if (mood == Mood.Calm && (timer -= Time.deltaTime) <= 0) StartRage();
                    break;
                case Mood.Raging:
                    UpdateRage(ship);
                    break;
            }
        }

        private void Reveal()
        {
            if (mood != Mood.Hidden) return;
            if (Random.value < tameChance)
            {
                mood = Mood.Tame;
                Emit("揭晓为温顺");
            }
            else StartRage();
        }

        private void StartRage()
        {
            mood = Mood.Raging;
            timer = rageSeconds;
            nextWave = 0;
            Emit("开始暴走");
        }

        private void UpdateRage(Transform ship)
        {
            if (waveIncoming && Time.time >= waveArrives) LandWave(ship);
            if (mood != Mood.Raging) return;
            if (wave != null)
                wave.transform.position = Vector3.Lerp(transform.position, waveTarget,
                    1 - Mathf.Clamp01((waveArrives - Time.time) / waveTravelSeconds));
            timer -= Time.deltaTime;
            if (timer <= 0 && !waveIncoming)
            {
                mood = Mood.Calm;
                timer = calmSeconds;
                return;
            }
            if (timer > 0 && !waveIncoming && (nextWave -= Time.deltaTime) <= 0)
            {
                nextWave = waveInterval;
                waveIncoming = true;
                blocked = false;
                waveTarget = ship.position;
                waveArrives = Time.time + waveTravelSeconds;
                if (wavePrefab != null) wave = Instantiate(wavePrefab, transform.position, Quaternion.identity, transform.parent);
            }
        }

        private void LandWave(Transform ship)
        {
            waveIncoming = false;
            if (wave != null) Destroy(wave);
            Vector3 offset = ship.position - waveTarget;
            offset.y = 0;
            if (blocked || offset.magnitude > waveRadius) return;
            hits++;
            Emit("船被击中");
            if (hits < hitsToCapsize) return;
            hits = 0;
            mood = Mood.Hidden;
            Emit("掀翻了船");
        }

        private void Catch()
        {
            mood = Mood.Caught;
            Emit("被捕获");
            gameObject.SetActive(false);
        }

        private void Relocate()
        {
            var owner = Owner;
            Vector3 center = owner != null ? owner.transform.position : transform.position;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                Vector2 offset = Random.insideUnitCircle * roamRadius;
                var candidate = new Vector3(center.x + offset.x, transform.position.y, center.z + offset.y);
                if (ShipDistance(out var ship) < float.PositiveInfinity)
                {
                    Vector3 fromShip = candidate - ship.position;
                    fromShip.y = 0;
                    if (fromShip.magnitude <= fleeDistance * 2) continue;
                }
                bool crowded = false;
                foreach (var other in FlowPiece.In(owner != null ? owner.gameObject : null))
                    if (other != this && other is GiantSheepPiece && Vector3.Distance(other.transform.position, candidate) < spacing)
                    { crowded = true; break; }
                if (crowded) continue;
                transform.position = candidate;
                return;
            }
        }

        private void OnDisable()
        {
            if (wave != null) Destroy(wave);
            waveIncoming = false;
        }
    }
}

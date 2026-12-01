using UnityEngine;

namespace WhiteWhale.Encounters
{
    /// <summary>Reports the player ship entering or leaving. A ship already inside on appearance counts as entering.</summary>
    [AddComponentMenu("遭遇/逻辑/船触发区")]
    public sealed class ShipZonePiece : FlowPiece
    {
        [SerializeField, Min(0.1f)] private float radius = 10f;
        private bool inside;
        public bool ShipInside => inside;
        public override string KindLabel => "船触发区";

        protected override void Define(PieceDefinition piece)
        {
            piece.Event("船驶入");
            piece.Event("船离开");
            piece.Condition("船在区内", () => inside);
        }

        private void Update()
        {
            var ship = Ship;
            if (ship == null) return;
            Vector3 offset = ship.position - transform.position;
            offset.y = 0;
            bool now = offset.sqrMagnitude <= radius * radius;
            if (now == inside) return;
            inside = now;
            Emit(now ? "船驶入" : "船离开");
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Vector3 previous = transform.position + Vector3.right * radius;
            for (int i = 1; i <= 48; i++)
            {
                float angle = i * Mathf.PI * 2f / 48;
                var next = transform.position + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }
    }
}

using UnityEngine;

namespace WhiteWhale.Encounters
{
    [AddComponentMenu("遭遇/逻辑/计数器")]
    public sealed class CounterPiece : FlowPiece
    {
        [SerializeField, Min(1), Tooltip("计到这个数时发生「到数」。")] private int target = 1;
        public int Count { get; private set; }
        public int Target => target;
        public override string KindLabel => "计数器";

        protected override void Define(PieceDefinition piece)
        {
            piece.Command("加一", () => Change(1));
            piece.Command("减一", () => Change(-1));
            piece.Command("清零", () => Count = 0);
            piece.Event("到数");
            piece.Condition("已到数", () => Count >= target);
        }

        private void Change(int delta)
        {
            bool reached = Count >= target;
            Count = Mathf.Max(0, Count + delta);
            if (!reached && Count >= target) Emit("到数");
        }
    }
}

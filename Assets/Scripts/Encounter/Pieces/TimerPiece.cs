using UnityEngine;

namespace WhiteWhale.Encounters
{
    [AddComponentMenu("遭遇/逻辑/计时器")]
    public sealed class TimerPiece : FlowPiece
    {
        [SerializeField, Min(0.01f)] private float seconds = 5f;
        [SerializeField, Tooltip("遭遇出现时就开始计时。")] private bool startOnAppear;
        private float remaining = -1;
        public float Remaining => Mathf.Max(0, remaining);
        public override string KindLabel => "计时器";

        protected override void Define(PieceDefinition piece)
        {
            piece.Command("开始", () => remaining = seconds);
            piece.Command("停止", () => remaining = -1);
            piece.Event("到时");
        }

        private void Start()
        {
            if (startOnAppear) remaining = seconds;
        }

        private void Update()
        {
            if (remaining < 0) return;
            remaining -= Time.deltaTime;
            if (remaining > 0) return;
            remaining = -1;
            Emit("到时");
        }
    }
}

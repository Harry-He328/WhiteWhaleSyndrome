using System;
using UnityEngine;

namespace WhiteWhale.Encounters
{
    /// <summary>Named looks: each state shows and hides objects and may fire an animator trigger. Each state is a command.</summary>
    [AddComponentMenu("遭遇/外观状态")]
    public sealed class StatePiece : FlowPiece
    {
        [Serializable]
        public sealed class State
        {
            [Tooltip("指令名称，例如「转身」「变回岛」。")] public string name;
            public GameObject[] show = Array.Empty<GameObject>();
            public GameObject[] hide = Array.Empty<GameObject>();
            public Animator animator;
            [Tooltip("可选。切换时触发的动画参数。")] public string trigger;
        }

        [SerializeField] private State[] states = Array.Empty<State>();
        public override string KindLabel => "外观状态";

        protected override void Define(PieceDefinition piece)
        {
            foreach (var state in states)
                if (state != null && !string.IsNullOrWhiteSpace(state.name))
                    piece.Command(state.name.Trim(), () => Apply(state));
            piece.Event("切换完成");
        }

        private void Apply(State state)
        {
            foreach (var item in state.hide ?? Array.Empty<GameObject>()) if (item != null) item.SetActive(false);
            foreach (var item in state.show ?? Array.Empty<GameObject>()) if (item != null) item.SetActive(true);
            if (state.animator != null && !string.IsNullOrWhiteSpace(state.trigger)) state.animator.SetTrigger(state.trigger);
            Emit("切换完成");
        }
    }
}

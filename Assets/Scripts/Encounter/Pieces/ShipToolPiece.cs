using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WhiteWhale.Encounters
{
    /// <summary>
    /// 船载工具：事件期间给船换上一件工具（例如金箍），并暂停炮击；收回后恢复。
    /// 工具自身的瞄准、投放由工具预制体上的组件负责。
    /// </summary>
    [AddComponentMenu("遭遇/船载工具")]
    public sealed class ShipToolPiece : FlowPiece
    {
        [SerializeField, Tooltip("装上船时生成在船上的工具外观或操作物。")] private GameObject toolPrefab;
        [SerializeField, Tooltip("装上期间停用船上的炮。")] private bool replaceCannons = true;

        private GameObject tool;
        private readonly List<Cannon> paused = new List<Cannon>();
        public override string KindLabel => "船载工具";

        protected override void Define(PieceDefinition piece)
        {
            piece.Command("装上船", Equip);
            piece.Command("收回", Unequip);
            piece.Event("已装上");
            piece.Event("已收回");
            piece.Condition("在船上", () => tool != null || paused.Count != 0);
        }

        private void Equip()
        {
            var ship = Ship;
            if (ship == null || tool != null) return;
            if (toolPrefab != null) tool = Instantiate(toolPrefab, ship);
            if (replaceCannons)
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    var scene = SceneManager.GetSceneAt(i);
                    if (!scene.isLoaded) continue;
                    foreach (var root in scene.GetRootGameObjects())
                        foreach (var cannon in root.GetComponentsInChildren<Cannon>())
                            if (cannon.enabled) { cannon.enabled = false; paused.Add(cannon); }
                }
            Emit("已装上");
        }

        private void Unequip()
        {
            if (tool != null) Destroy(tool);
            tool = null;
            foreach (var cannon in paused) if (cannon != null) cannon.enabled = true;
            paused.Clear();
            Emit("已收回");
        }

        // Never leave the player without cannons when the encounter is removed.
        private void OnDestroy()
        {
            foreach (var cannon in paused) if (cannon != null) cannon.enabled = true;
            if (tool != null) Destroy(tool);
        }
    }
}

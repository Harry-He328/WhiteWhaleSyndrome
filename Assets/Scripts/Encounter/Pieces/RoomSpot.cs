using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using WhiteWhale.FlowStudio;

namespace WhiteWhale.Encounters
{
    /// <summary>A named place inside the ship's room. Encounter pieces refer to it by name because prefabs cannot reference scene objects.</summary>
    [AddComponentMenu("遭遇/房间位置")]
    public sealed class RoomSpot : MonoBehaviour
    {
        [SerializeField, Tooltip("积木用这个名字找到位置，例如「房间入口」。")] private string spotName;
        public string SpotName => string.IsNullOrWhiteSpace(spotName) ? gameObject.name : spotName.Trim();

        public static Transform Find(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                {
                    var spot = root.GetComponentsInChildren<RoomSpot>(true).FirstOrDefault(candidate => candidate.SpotName == name);
                    if (spot != null) return spot.transform;
                    // Older scenes name their places through flow scene bindings.
                    foreach (var bindings in root.GetComponentsInChildren<FlowSceneBindings>(true))
                        foreach (var binding in bindings.Objects)
                            if (binding?.target != null && binding.DisplayName == name) return binding.target.transform;
                }
            }
            return null;
        }
    }
}

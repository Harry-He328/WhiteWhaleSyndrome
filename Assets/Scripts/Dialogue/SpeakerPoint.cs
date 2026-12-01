using System.Linq;
using UnityEngine;

namespace WhiteWhale.Dialogue
{
    /// <summary>
    /// 说话点：放在角色头顶，对话气泡从这里冒出来。也决定这个角色"嗓音"：蹦字的快慢、音高和音效。
    /// 放在遭遇预制体里时，Flow Studio 的「放出遭遇」节点会为每个说话点提供一个可拉线的出口。
    /// </summary>
    [DisallowMultipleComponent, AddComponentMenu("对话/说话点")]
    public sealed class SpeakerPoint : MonoBehaviour
    {
        [SerializeField, Tooltip("流程里显示的名字，例如「巨人」。留空时用物体名。")]
        private string speakerName;

        [Header("蹦字")]
        [SerializeField, Min(1f), Tooltip("每秒蹦出几个字。")]
        private float charactersPerSecond = 28f;

        [Header("嗓音")]
        [SerializeField, Tooltip("蹦字音效。留空时使用对话界面的默认音效。")]
        private AudioClip voice;
        [SerializeField, Range(0.3f, 3f), Tooltip("基础音高。体型大的角色调低，小动物调高。")]
        private float pitch = 1f;
        [SerializeField, Range(0f, 0.5f), Tooltip("每个字的音高随机浮动范围。")]
        private float pitchJitter = 0.08f;
        [SerializeField, Range(0f, 1f)]
        private float volume = 0.6f;
        [SerializeField, Min(1), Tooltip("每蹦几个字响一声。字快时调大，避免声音糊在一起。")]
        private int charactersPerBlip = 2;

        public string SpeakerName => string.IsNullOrWhiteSpace(speakerName) ? gameObject.name : speakerName.Trim();
        public float CharactersPerSecond => charactersPerSecond;
        public AudioClip Voice => voice;
        public float Pitch => pitch;
        public float PitchJitter => pitchJitter;
        public float Volume => volume;
        public int CharactersPerBlip => Mathf.Max(1, charactersPerBlip);

        public static SpeakerPoint[] In(GameObject root) =>
            root != null ? root.GetComponentsInChildren<SpeakerPoint>(true) : new SpeakerPoint[0];

        public static SpeakerPoint Find(GameObject root, string name) =>
            In(root).FirstOrDefault(point => point.SpeakerName == name);

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.95f, 0.65f, 0.8f, 0.9f);
            Gizmos.DrawWireSphere(transform.position, 0.12f);
        }
    }
}

using UnityEngine;

/// <summary>一种声音的完整定义：素材、音量、音高浮动、空间参数。所有播放器都读它。</summary>
[CreateAssetMenu(menuName = "White Whale/Audio Definition")]
public sealed class AudioDefinition : ScriptableObject
{
    [Header("素材")]
    public AudioClip[] clips;

    [Header("播放")]
    [Range(0f, 1f)] public float volume = 1f;
    [Range(0f, 1f)] public float pitchJitter = 0.05f;
    public bool loop;

    [Header("空间")]
    [Range(0f, 1f)] public float spatialBlend = 1f;
    public AudioRolloffMode rolloffMode = AudioRolloffMode.Linear;
    [Min(0f)] public float minDistance = 1f;
    [Min(0f)] public float maxDistance = 20f;

    public bool HasClip => clips != null && clips.Length > 0;

    /// <summary>随机取一条素材，尽量不和上一次重复。</summary>
    public AudioClip PickClip(int avoidIndex = -1)
    {
        if (!HasClip) return null;
        if (clips.Length == 1) return clips[0];

        bool avoidPrevious = avoidIndex >= 0 && avoidIndex < clips.Length;
        int index = Random.Range(0, avoidPrevious ? clips.Length - 1 : clips.Length);
        if (avoidPrevious && index >= avoidIndex) index++;
        return clips[index];
    }

    /// <summary>把定义上的参数套到音源上。</summary>
    public void Apply(AudioSource source)
    {
        if (source == null) return;
        source.loop = loop;
        source.spatialBlend = spatialBlend;
        source.rolloffMode = rolloffMode;
        source.minDistance = minDistance;
        source.maxDistance = maxDistance;
    }
}
